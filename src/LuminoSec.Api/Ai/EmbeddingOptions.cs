namespace LuminoSec.Api.Ai;

// Bound from the "Embeddings" section of appsettings.json.
// The vector size is deliberately NOT configurable here: it is fixed by the
// database schema (DocumentChunk.EmbeddingDimensions / vector(1024) column),
// so changing it means a new migration + re-embedding, not a config tweak.
internal sealed class EmbeddingOptions
{
    public const string SectionName = "Embeddings";

    // Amazon Titan Text Embeddings V2 — available in-region in eu-central-1.
    public string ModelId { get; init; } = "amazon.titan-embed-text-v2:0";
}
