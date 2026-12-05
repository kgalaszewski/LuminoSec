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
}
