using System.Globalization;
using LuminoSec.Api.Ai;
using Microsoft.EntityFrameworkCore;
using Pgvector;

namespace LuminoSec.Api.Rag.Retrieval;

// HYBRID search over document_chunks — two rankings fused in one SQL query:
//   1. semantic: query text -> Titan embedding (same model as at seeding time) ->
//      ORDER BY cosine distance (`<=>`, HNSW index)          — finds meaning
//   2. keyword:  query words OR-ed -> to_tsquery('english') -> "SearchVector" @@
//      query, ORDER BY ts_rank_cd (GIN index)                  — finds exact terms
//   3. Reciprocal Rank Fusion: score = 1/(60 + vector rank) + 1/(60 + keyword rank)
//      — uses positions only, because distances and ts_rank are not comparable.
//      FULL OUTER JOIN: a chunk found by only one method still competes.
// Then relevance thresholds and TopK are applied in memory. All of them are
// configurable — tune them in appsettings.json (section "Rag"), not here.
internal sealed class DocumentRetriever(
    LuminoSecDbContext dbContext,
    IEmbeddingClient embeddingClient,
    RagOptions options,
    ILogger<DocumentRetriever> logger) : IDocumentRetriever
{
    // Standard RRF constant (Cormack et al., 2009): flattens differences between
    // top positions so neither ranking dominates the other.
    private const int RrfK = 60;

    public async Task<IReadOnlyList<RetrievedChunk>> SearchAsync(string query, CancellationToken cancellationToken = default)
    {
        var queryVector = new Vector(await embeddingClient.EmbedAsync(query, cancellationToken));
        var keywordQuery = KeywordQueryBuilder.Build(query);
        var candidates = options.CandidatesPerMethod;

        // Interpolated values become SQL parameters (no string concatenation).
        // Each CTE keeps the "ORDER BY ... LIMIT n" shape its index needs; distance
        // thresholds are NOT in SQL — a WHERE on the distance would bypass HNSW.
        var fused = await dbContext.Database.SqlQuery<HybridRow>($"""
            WITH semantic AS (
                SELECT "Id", ROW_NUMBER() OVER (ORDER BY "Embedding" <=> {queryVector}) AS rank
                FROM document_chunks
                ORDER BY "Embedding" <=> {queryVector}
                LIMIT {candidates}
            ),
            keyword AS (
                SELECT d."Id", ROW_NUMBER() OVER (ORDER BY ts_rank_cd(d."SearchVector", q) DESC) AS rank
                FROM document_chunks d, to_tsquery('english', {keywordQuery}) q
                WHERE d."SearchVector" @@ q
                ORDER BY ts_rank_cd(d."SearchVector", q) DESC
                LIMIT {candidates}
            )
            SELECT c."Section",
                   c."Content",
                   (c."Embedding" <=> {queryVector})::float8 AS "Distance",
                   s.rank AS "VectorRank",
                   k.rank AS "KeywordRank",
                   (COALESCE(1.0 / ({RrfK} + s.rank), 0) + COALESCE(1.0 / ({RrfK} + k.rank), 0))::float8 AS "Score"
            FROM semantic s
            FULL OUTER JOIN keyword k ON s."Id" = k."Id"
            JOIN document_chunks c ON c."Id" = COALESCE(s."Id", k."Id")
            ORDER BY "Score" DESC
            """).ToListAsync(cancellationToken);

        // "Nearest" is not "relevant": keep a chunk if it is close in meaning, or if
        // the keyword search also found it and it is still reasonably close.
        var relevant = fused
            .Where(IsRelevant)
            .Take(options.TopK)
            .Select(r => new RetrievedChunk(r.Section, r.Content, r.Distance, r.VectorRank, r.KeywordRank))
            .ToList();

        // Sections, distances and ranks only — never the user's query text.
        logger.LogInformation(
            "Hybrid retrieval: {Relevant} relevant of {Fused} fused candidates ({KeywordTerms} keyword terms). Top: {Matches}",
            relevant.Count,
            fused.Count,
            keywordQuery.Length == 0 ? 0 : keywordQuery.Split(" | ").Length,
            string.Join("; ", fused.Take(options.TopK).Select(Describe)));

        return relevant;
    }

    private bool IsRelevant(HybridRow row) =>
        row.Distance <= options.MaxCosineDistance
        || (row.KeywordRank is not null && row.Distance <= options.MaxCosineDistanceWhenKeywordMatched);

    private string Describe(HybridRow row) => string.Create(
        CultureInfo.InvariantCulture,
        $"{(IsRelevant(row) ? "+" : "-")} d={row.Distance:F3} v#{row.VectorRank?.ToString(CultureInfo.InvariantCulture) ?? "-"} k#{row.KeywordRank?.ToString(CultureInfo.InvariantCulture) ?? "-"} {row.Section}");

    // Shape of one row returned by the hybrid SQL query (column names must match).
    private sealed record HybridRow(
        string Section,
        string Content,
        double Distance,
        long? VectorRank,
        long? KeywordRank,
        double Score);
}
