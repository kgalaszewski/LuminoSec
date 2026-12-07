using LuminoSec.Api.Rag;
using LuminoSec.Api.Rag.Ingestion;
using LuminoSec.Api.Rag.Retrieval;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Pgvector;

namespace LuminoSec.Api.Tests.Integration;

// Runs the real hybrid SQL (pgvector <=> + to_tsquery/ts_rank_cd + RRF) on a real
// PostgreSQL. Vectors come from HashingEmbeddingClient: shared words => small
// distance, no shared words => distance 1, so every expectation below is exact.
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class DocumentRetrieverIntegrationTests(PostgresFixture fixture) : IAsyncLifetime
{
    private const string Jwt = "V9 > 9.1.1";
    private const string Passwords = "V11 > 11.4.2";
    private const string Idor = "V8 > 8.2.2";
    private const string Cookies = "V3 > 3.3.1";

    private static readonly (string Section, string Content)[] Chunks =
    [
        (Jwt, "Verify that JWT tokens are validated with an allow-list of signing algorithms."),
        (Passwords, "Verify that passwords are stored with an approved key derivation function such as Argon2 or bcrypt."),
        (Idor, "Verify that access to each object is checked against the permissions of the user to prevent IDOR."),
        (Cookies, "Verify that session cookies have the HttpOnly and Secure attributes set.")
    ];

    private readonly HashingEmbeddingClient embeddings = new();

    public async Task InitializeAsync()
    {
        await fixture.ResetAsync();

        await using var dbContext = fixture.CreateDbContext();
        foreach (var (section, content) in Chunks)
        {
            dbContext.DocumentChunks.Add(new DocumentChunk
            {
                Source = "test",
                Section = section,
                Content = content,
                ContentHash = RagSeeder.ComputeHash(content),
                Embedding = new Vector(await embeddings.EmbedAsync(content))
            });
        }

        await dbContext.SaveChangesAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Search_ChunkFoundByBothMethodsIsReturnedWithBothRanks()
    {
        var results = await SearchAsync("JWT signing algorithms");

        var chunk = Assert.Single(results); // the other 3 share no word -> distance 1 -> dropped
        Assert.Equal(Jwt, chunk.Section);
        Assert.Equal(1, chunk.VectorRank);
        Assert.Equal(1, chunk.KeywordRank);
        Assert.True(chunk.Distance < 0.8);
    }

    [Fact]
    public async Task Search_ReturnsNothingForUnrelatedQuery()
    {
        // Vector search ALWAYS returns the nearest rows; the threshold must drop them.
        var results = await SearchAsync("pizza recipe with mozzarella");

        Assert.Empty(results);
    }

    [Fact]
    public async Task Search_KeywordMatchUsesLooserThresholdOnlyWhenKeywordsMatched()
    {
        // Distance of the JWT chunk is ~0.5: too far for 0.3, close enough for 0.8.
        var keywordAllowsMore = Options(maxDistance: 0.3, maxDistanceWhenKeywordMatched: 0.8);
        var keywordAllowsNothingMore = Options(maxDistance: 0.3, maxDistanceWhenKeywordMatched: 0.3);

        Assert.Equal(Jwt, Assert.Single(await SearchAsync("JWT signing algorithms", keywordAllowsMore)).Section);
        Assert.Empty(await SearchAsync("JWT signing algorithms", keywordAllowsNothingMore));
    }

    [Fact]
    public async Task Search_KeywordSideMatchesWordFormsThroughStemming()
    {
        // "cookie" != "cookies" for the hashing embedder (distance 1 to everything),
        // but PostgreSQL stems both to 'cooki' — only the keyword side finds it.
        var results = await SearchAsync("cookie", Options(maxDistance: 0.8, maxDistanceWhenKeywordMatched: 2.0));

        var chunk = Assert.Single(results);
        Assert.Equal(Cookies, chunk.Section);
        Assert.Equal(1, chunk.KeywordRank);
        Assert.Equal(1.0, chunk.Distance, precision: 3);
    }

    [Fact]
    public async Task Search_ReturnsAtMostTopKOrderedByFusedScore()
    {
        // "verify" is in every chunk, "jwt" only in one: that one ranks first in
        // both rankings, so it must be first after fusion.
        var results = await SearchAsync("verify JWT", Options(maxDistance: 0.95, topK: 2));

        Assert.Equal(2, results.Count);
        Assert.Equal(Jwt, results[0].Section);
    }

    [Theory]
    [InlineData("!!! ??? ...")]                          // no words -> empty tsquery
    [InlineData("the and of with")]                      // stop words only -> empty after stemming
    [InlineData("'); DROP TABLE document_chunks; --")]   // SQL injection attempt
    [InlineData("a' & b | !c:* (d) <-> e")]              // tsquery syntax injection attempt
    public async Task Search_HandlesHostileOrEmptyQueriesWithoutErrors(string query)
    {
        var results = await SearchAsync(query);

        Assert.All(results, r => Assert.Contains(r.Section, Chunks.Select(c => c.Section)));
        await using var dbContext = fixture.CreateDbContext();
        Assert.Equal(Chunks.Length, await dbContext.DocumentChunks.CountAsync()); // table intact
    }

    private async Task<IReadOnlyList<RetrievedChunk>> SearchAsync(string query, RagOptions? options = null)
    {
        await using var dbContext = fixture.CreateDbContext();
        var retriever = new DocumentRetriever(
            dbContext, embeddings, options ?? Options(), NullLogger<DocumentRetriever>.Instance);

        return await retriever.SearchAsync(query);
    }

    private static RagOptions Options(
        double maxDistance = 0.8,
        double? maxDistanceWhenKeywordMatched = null,
        int topK = 8)
    {
        var options = new RagOptions
        {
            TopK = topK,
            MaxCosineDistance = maxDistance,
            MaxCosineDistanceWhenKeywordMatched = maxDistanceWhenKeywordMatched ?? maxDistance,
            CandidatesPerMethod = 20
        };
        options.Validate(); // tests must not use a configuration the API would reject

        return options;
    }
}
