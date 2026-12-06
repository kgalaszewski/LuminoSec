namespace LuminoSec.Api.Features.ArchitectureReview;

internal sealed record ArchitectureReviewRequest(string ArchitectureDescription);

internal sealed record ArchitectureReviewResult(
    int SecurityScore,
    string SecurityRating,
    string AiSummary,
    IReadOnlyList<string> Findings,
    IReadOnlyList<ReviewSource> Sources);

// Knowledge-base excerpt that was given to the LLM for this review.
// RequirementId is null for non-requirement excerpts (glossary, prose).
internal sealed record ReviewSource(string? RequirementId, string Section, double Distance);
