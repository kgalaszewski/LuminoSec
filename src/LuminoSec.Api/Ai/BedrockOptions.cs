namespace LuminoSec.Api.Ai;

// Bound from the "Bedrock" section of appsettings.json (defaults below are
// the fallback). Not secrets — model IDs and limits — so plain configuration
// is fine; credentials come from IAM (profile locally, task role on ECS).
internal sealed class BedrockOptions
{
    public const string SectionName = "Bedrock";

    public string ModelId { get; init; } = "global.anthropic.claude-sonnet-4-5-20250929-v1:0";

    public string AnthropicVersion { get; init; } = "bedrock-2023-05-31";

    public int MaxTokens { get; init; } = 1024;
}
