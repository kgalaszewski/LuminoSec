using NpgsqlTypes;
using Pgvector;

namespace LuminoSec.Api.Rag;

internal sealed class DocumentChunk
{
    public const int EmbeddingDimensions = 1024;

    public Guid Id { get; init; } = Guid.CreateVersion7();

    public required string Source { get; init; }

    public required string Section { get; init; }

    public required string Content { get; init; }

    // SHA-256 of Content (hex) — lets the seeder skip chunks that are already stored.
    public required string ContentHash { get; init; }

    public required Vector Embedding { get; init; }

    // Full-text search index data (stemmed English lexemes of Content). A STORED
    // generated column: PostgreSQL computes it on INSERT/UPDATE (and for existing
    // rows when the column is added), so the seeder never sets it.
    public NpgsqlTsVector SearchVector { get; private set; } = null!;
}
