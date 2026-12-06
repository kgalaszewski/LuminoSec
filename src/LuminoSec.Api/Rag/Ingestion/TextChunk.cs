namespace LuminoSec.Api.Rag.Ingestion;

// One retrievable piece of a source document, before it gets an embedding.
// Content already includes the contextual header (document > chapter > section),
// so it is self-explanatory both for the embedding model and for the LLM.
internal sealed record TextChunk(string Source, string Section, string Content);
