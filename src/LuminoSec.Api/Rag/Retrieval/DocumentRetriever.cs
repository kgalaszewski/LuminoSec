using System.Globalization;
using LuminoSec.Api.Ai;
using Microsoft.EntityFrameworkCore;
using Pgvector;
using Pgvector.EntityFrameworkCore;

namespace LuminoSec.Api.Rag.Retrieval;

// Semantic (vector) search over document_chunks:
//   query text -> Titan embedding (same model as at seeding time, otherwise the
//   vectors are not comparable) -> ORDER BY cosine distance (`<=>`, HNSW index)
//   LIMIT TopK -> drop chunks farther than MaxCosineDistance.
internal sealed class DocumentRetriever(
    LuminoSecDbContext dbContext,
    IEmbeddingClient embeddingClient,
    RagOptions options,
    ILogger<DocumentRetriever> logger) : IDocumentRetriever
{
    public async Task<IReadOnlyList<RetrievedChunk>> SearchAsync(string query, CancellationToken cancellationToken = default)
    {
        var queryVector = new Vector(await embeddingClient.EmbedAsync(query, cancellationToken));

        // Kept in the exact "ORDER BY distance LIMIT k" shape so PostgreSQL can use
        // the HNSW index; the distance threshold is applied afterwards, in memory —
        // a WHERE on the distance would prevent the index from being used.
        var nearest = await dbContext.DocumentChunks
            .Select(c => new { c.Section, c.Content, Distance = c.Embedding.CosineDistance(queryVector) }) // To jest konfuiguruwalne (Rag:MaxCosineDistance), zmieniac w appsettings.json
            .OrderBy(c => c.Distance)
            .Take(options.TopK)
            .ToListAsync(cancellationToken);

        var relevant = nearest
            .Where(c => c.Distance <= options.MaxCosineDistance)
            .Select(c => new RetrievedChunk(c.Section, c.Content, c.Distance))
            .ToList();

        // Sections and distances only — never the user's query text.
        logger.LogInformation(
            "Retrieved {Relevant}/{Nearest} chunks within distance {MaxDistance}: {Matches}",
            relevant.Count,
            nearest.Count,
            options.MaxCosineDistance,
            string.Join("; ", nearest.Select(c => $"{c.Distance.ToString("F3", CultureInfo.InvariantCulture)} {c.Section}")));

        return relevant;
    }
}
