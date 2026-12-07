using LuminoSec.Api.Rag;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;

namespace LuminoSec.Api.Tests.Integration;

// One throwaway PostgreSQL + pgvector container shared by all integration tests,
// with the REAL EF Core migrations applied — the tests run against exactly the
// schema the API uses (vector column + HNSW, generated tsvector column + GIN).
// Needs a running Docker engine (Docker Desktop locally, preinstalled on GitHub
// runners). No AWS, no cost: embeddings come from HashingEmbeddingClient.
// Skip locally without Docker: dotnet test --filter "Category!=Integration"
public sealed class PostgresFixture : IAsyncLifetime
{
    // Same image as docker-compose.yml — keep them in sync.
    private const string Image = "pgvector/pgvector:0.8.7-pg17";

    private readonly PostgreSqlContainer container = new PostgreSqlBuilder(Image).Build();

    public async Task InitializeAsync()
    {
        await container.StartAsync();

        await using var dbContext = CreateDbContext();
        await dbContext.Database.MigrateAsync();
    }

    public Task DisposeAsync() => container.DisposeAsync().AsTask();

    // Same provider setup as AddRagFeature (Npgsql + pgvector type mapping).
    internal LuminoSecDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<LuminoSecDbContext>()
            .UseNpgsql(container.GetConnectionString(), npgsql => npgsql.UseVector())
            .Options);

    // Tests share the container, so each test class starts from an empty table.
    internal async Task ResetAsync()
    {
        await using var dbContext = CreateDbContext();
        await dbContext.Database.ExecuteSqlRawAsync("TRUNCATE document_chunks");
    }
}

// Tests in one collection run sequentially — they share one database.
[CollectionDefinition(Name)]
public sealed class PostgresCollection : ICollectionFixture<PostgresFixture>
{
    public const string Name = "Postgres";
}
