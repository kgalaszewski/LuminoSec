namespace LuminoSec.Api.Features.ArchitectureReview;

internal sealed record ArchitectureReviewRequest(string ArchitectureDescription);

internal sealed record ArchitectureReviewResult(
    int SecurityScore,
    string SecurityRating,
    string AiSummary,
    IReadOnlyList<string> Findings);

// Retrieved knowledge-base excerpts are deliberately NOT part of the response:
// they are only part of the model's context, not the provenance of the answer
// (the model also uses its own knowledge), so listing them as "sources" would
// mislead. Retrieval is observable in the logs and measured with eval-rag.
