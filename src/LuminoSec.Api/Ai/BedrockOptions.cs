using LuminoSec.Api.Configuration;

namespace LuminoSec.Api.Ai;

// Bound from the "Bedrock" section of appsettings.json — the ONLY place these
// values live (no defaults in code, validated at startup). Not secrets — model
// IDs and limits — so plain configuration is fine; credentials come from IAM
// (profile locally, task role on ECS).
internal sealed class BedrockOptions : IValidatableOptions
{
    public const string SectionName = "Bedrock";

    // Inference profile ID, e.g. "eu.anthropic.claude-sonnet-4-6". Bedrock retires
    // models ("Legacy"), so this is expected to change over time.
    public required string ModelId { get; init; }

    public required string AnthropicVersion { get; init; }

    public required int MaxTokens { get; init; }

    public void Validate()
    {
        RequiredOptionsExtensions.RequireValue(ModelId, SectionName, nameof(ModelId));
        RequiredOptionsExtensions.RequireValue(AnthropicVersion, SectionName, nameof(AnthropicVersion));
        if (MaxTokens is < 1 or > 8192)
        {
            throw new InvalidOperationException($"{SectionName}:{nameof(MaxTokens)} must be between 1 and 8192 (was {MaxTokens}).");
        }
    }
}
