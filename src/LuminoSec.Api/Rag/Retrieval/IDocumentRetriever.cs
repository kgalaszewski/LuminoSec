namespace LuminoSec.Api.Rag.Retrieval;

// Finds knowledge-base chunks relevant to a free-text query. Callers don't know
// HOW (vector search today, hybrid vector + full-text search next) — only this
// implementation changes when the search strategy does.
internal interface IDocumentRetriever
{
    Task<IReadOnlyList<RetrievedChunk>> SearchAsync(string query, CancellationToken cancellationToken = default);
}
