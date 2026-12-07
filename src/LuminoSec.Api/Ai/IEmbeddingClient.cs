namespace LuminoSec.Api.Ai;

// Turns text into a vector embedding used for semantic search (RAG).
// Kept provider-agnostic, like ILlmClient, so callers (ingestion, retrieval)
// don't know whether vectors come from Bedrock Titan or e.g. a local model.
// NOTE: vectors from different models are NOT comparable — switching the
// implementation requires re-embedding every stored chunk.
internal interface IEmbeddingClient
{
    Task<float[]> EmbedAsync(string text, CancellationToken cancellationToken = default);
}
