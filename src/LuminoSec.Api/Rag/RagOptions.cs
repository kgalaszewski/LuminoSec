namespace LuminoSec.Api.Rag;

// Bound from the "Rag" section of appsettings.json — retrieval can be tuned
// (e.g. after re-running the calibration queries) without code changes.
internal sealed class RagOptions
{
    public const string SectionName = "Rag";

    // How many of the nearest chunks may be passed to the LLM.
    public int TopK { get; init; } = 8;

    // Cosine distance (0 = same meaning, 1 = unrelated, 2 = opposite) above which
    // a chunk is dropped even if it is among the TopK nearest: "nearest" is not
    // the same as "relevant". Calibrated 2026-12-06 on the ASVS corpus: relevant
    // matches ~0.55-0.75, unrelated text ~0.9.
    public double MaxCosineDistance { get; init; } = 0.8;

    internal void Validate()
    {
        if (TopK is < 1 or > 20)
        {
            throw new InvalidOperationException($"{SectionName}:{nameof(TopK)} must be between 1 and 20 (was {TopK}).");
        }

        if (MaxCosineDistance is <= 0 or > 2)
        {
            throw new InvalidOperationException($"{SectionName}:{nameof(MaxCosineDistance)} must be in (0, 2] (was {MaxCosineDistance}).");
        }
    }
}
