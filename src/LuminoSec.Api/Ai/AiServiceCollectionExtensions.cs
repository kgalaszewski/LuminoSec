using Amazon;
using Amazon.BedrockRuntime;
using Amazon.Runtime.Credentials;

namespace LuminoSec.Api.Ai;

internal static class AiServiceCollectionExtensions
{
    // Single place where AI providers are wired up. If a second provider
    // (e.g. a local model) is ever added, the choice belongs here — driven by
    // configuration, never by `if` statements in business code.
    internal static IServiceCollection AddAiServices(this IServiceCollection services, IConfiguration configuration)
    {
        // Bedrock's default identity resolver tries bearer-token auth (Bedrock
        // API keys) before falling back to SigV4 — explicitly resolving
        // AWSCredentials here forces the SigV4/IAM role path we actually use.
        services.AddSingleton<IAmazonBedrockRuntime>(
            _ => new AmazonBedrockRuntimeClient(
                DefaultAWSCredentialsIdentityResolver.GetCredentials(),
                RegionEndpoint.EUCentral1));

        services.AddSingleton(configuration.GetSection(BedrockOptions.SectionName).Get<BedrockOptions>() ?? new BedrockOptions());
        services.AddSingleton<ILlmClient, LlmClient>();

        services.AddSingleton(configuration.GetSection(EmbeddingOptions.SectionName).Get<EmbeddingOptions>() ?? new EmbeddingOptions());
        services.AddSingleton<IEmbeddingClient, TitanEmbeddingClient>();

        return services;
    }
}
