using LuminoSec.Api.Configuration;

namespace LuminoSec.Api.Ai;

// Bound from the "Embeddings" section of appsettings.json (no defaults in code,
// validated at startup).
// The vector size is deliberately NOT configurable here: it is fixed by the
// database schema (DocumentChunk.EmbeddingDimensions / vector(1024) column),
// so changing it means a new migration + re-embedding, not a config tweak.
internal sealed class EmbeddingOptions : IValidatableOptions
{
    public const string SectionName = "Embeddings";

    // e.g. "amazon.titan-embed-text-v2:0" (in-region in eu-central-1). Changing the
    // model requires re-embedding all chunks — vectors of different models are
    // not comparable.
    public required string ModelId { get; init; }

    public void Validate() =>
        RequiredOptionsExtensions.RequireValue(ModelId, SectionName, nameof(ModelId));
}
