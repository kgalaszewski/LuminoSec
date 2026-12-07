using LuminoSec.Api.Rag.Ingestion;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace LuminoSec.Api.Tests.Integration;

[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class RagSeederIntegrationTests(PostgresFixture fixture) : IAsyncLifetime, IDisposable
{
    private const string SourceName = "OWASP ASVS 5.0";

    // Temp copy of one real ASVS chapter + SOURCE.md (which must be skipped).
    private readonly string directory = CreateSourceDirectory();

    public Task InitializeAsync() => fixture.ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    public void Dispose() => Directory.Delete(directory, recursive: true);

    [Fact]
    public async Task SeedAsync_SecondRunInsertsNothingAndEmbedsNothing()
    {
        var embeddings = new HashingEmbeddingClient();

        var first = await SeedAsync(embeddings);
        var callsAfterFirstRun = embeddings.Calls;
        var second = await SeedAsync(embeddings);

        Assert.True(first.Inserted > 0);
        Assert.Equal(first.TotalChunks, first.Inserted);
        Assert.Equal(callsAfterFirstRun, embeddings.Calls); // second run costs nothing
        Assert.Equal(new SeedResult(first.TotalChunks, Inserted: 0, Skipped: first.TotalChunks), second);

        await using var dbContext = fixture.CreateDbContext();
        Assert.Equal(first.TotalChunks, await dbContext.DocumentChunks.CountAsync());
    }

    [Fact]
    public async Task SeedAsync_StoresChunksWithSectionsAndSkipsSourceManifest()
    {
        await SeedAsync(new HashingEmbeddingClient());

        await using var dbContext = fixture.CreateDbContext();
        var sections = await dbContext.DocumentChunks.Select(c => c.Section).ToListAsync();

        Assert.Contains("V8 Authorization > V8.2 General Authorization Design > 8.2.2", sections);
        Assert.All(sections, s => Assert.StartsWith("V8 Authorization", s)); // nothing from SOURCE.md
    }

    [Fact]
    public async Task SeedAsync_DatabaseFillsGeneratedSearchVectorColumn()
    {
        await SeedAsync(new HashingEmbeddingClient());

        await using var dbContext = fixture.CreateDbContext();

        // The seeder never sets SearchVector — PostgreSQL computes it on INSERT.
        // 'authorization' is stemmed to 'author' on both sides, so it must match.
        var matching = await dbContext.Database
            .SqlQuery<int>($"""
                SELECT count(*)::int AS "Value"
                FROM document_chunks
                WHERE "SearchVector" @@ to_tsquery('english', 'authorization')
                """)
            .SingleAsync();

        Assert.True(matching > 0);
    }

    private async Task<SeedResult> SeedAsync(HashingEmbeddingClient embeddings)
    {
        await using var dbContext = fixture.CreateDbContext();
        var seeder = new RagSeeder(dbContext, embeddings, NullLogger<RagSeeder>.Instance);
        return await seeder.SeedAsync(directory, SourceName);
    }

    private static string CreateSourceDirectory()
    {
        var asvs = Path.Combine(RepositoryRoot.Find(), "data", "rag", "asvs");
        var directory = Directory.CreateTempSubdirectory("luminosec-seed-").FullName;

        File.Copy(Path.Combine(asvs, "0x17-V8-Authorization.md"), Path.Combine(directory, "0x17-V8-Authorization.md"));
        File.Copy(Path.Combine(asvs, "SOURCE.md"), Path.Combine(directory, "SOURCE.md"));

        return directory;
    }
}
