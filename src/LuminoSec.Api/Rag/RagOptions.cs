using LuminoSec.Api.Configuration;

namespace LuminoSec.Api.Rag;

// Bound from the "Rag" section of appsettings.json (no defaults in code,
// validated at startup) — retrieval can be tuned, e.g. after re-running the
// calibration queries, without code changes.
internal sealed class RagOptions : IValidatableOptions
{
    public const string SectionName = "Rag";

    // How many chunks may be passed to the LLM.
    public required int TopK { get; init; }

    // Cosine distance (0 = same meaning, 1 = unrelated, 2 = opposite) above which
    // a chunk is dropped even if it is among the nearest: "nearest" is not the
    // same as "relevant". Calibrated 2026-12-06 on the ASVS corpus: relevant
    // matches ~0.55-0.75, unrelated text ~0.9.
    public required double MaxCosineDistance { get; init; }

    // Hybrid search: a chunk that the keyword (full-text) search also found may
    // pass with a looser vector distance — exact terms (JWT, MD5, HttpOnly) are
    // strong evidence. Still bounded, so common words alone cannot pull in
    // unrelated chunks. Must be >= MaxCosineDistance.
    public required double MaxCosineDistanceWhenKeywordMatched { get; init; }

    // How many candidates each method (vector, keyword) contributes before the
    // rankings are fused with Reciprocal Rank Fusion. Must be >= TopK.
    public required int CandidatesPerMethod { get; init; }

    public void Validate()
    {
        if (TopK is < 1 or > 20)
        {
            throw new InvalidOperationException($"{SectionName}:{nameof(TopK)} must be between 1 and 20 (was {TopK}).");
        }

        if (MaxCosineDistance is <= 0 or > 2)
        {
            throw new InvalidOperationException($"{SectionName}:{nameof(MaxCosineDistance)} must be in (0, 2] (was {MaxCosineDistance}).");
        }

        if (MaxCosineDistanceWhenKeywordMatched < MaxCosineDistance || MaxCosineDistanceWhenKeywordMatched > 2)
        {
            throw new InvalidOperationException(
                $"{SectionName}:{nameof(MaxCosineDistanceWhenKeywordMatched)} must be in [{nameof(MaxCosineDistance)}, 2] (was {MaxCosineDistanceWhenKeywordMatched}).");
        }

        if (CandidatesPerMethod < TopK || CandidatesPerMethod > 100)
        {
            throw new InvalidOperationException(
                $"{SectionName}:{nameof(CandidatesPerMethod)} must be between {nameof(TopK)} ({TopK}) and 100 (was {CandidatesPerMethod}).");
        }
    }
}
