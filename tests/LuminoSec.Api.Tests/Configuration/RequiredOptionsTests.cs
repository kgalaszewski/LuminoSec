using LuminoSec.Api.Ai;
using LuminoSec.Api.Configuration;
using LuminoSec.Api.Rag;
using Microsoft.Extensions.Configuration;

namespace LuminoSec.Api.Tests.Configuration;

public class RequiredOptionsTests
{
    private static IConfiguration Config(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    [Fact]
    public void GetRequiredOptions_ThrowsWhenSectionIsMissing()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            Config([]).GetRequiredOptions<BedrockOptions>(BedrockOptions.SectionName));

        Assert.Contains("'Bedrock' is missing", ex.Message);
    }

    [Fact]
    public void GetRequiredOptions_ThrowsWhenRequiredValueIsEmpty()
    {
        var config = Config(new()
        {
            ["Bedrock:ModelId"] = " ",
            ["Bedrock:AnthropicVersion"] = "bedrock-2023-05-31",
            ["Bedrock:MaxTokens"] = "1024"
        });

        var ex = Assert.Throws<InvalidOperationException>(() =>
            config.GetRequiredOptions<BedrockOptions>(BedrockOptions.SectionName));

        Assert.Contains("'Bedrock:ModelId' is required", ex.Message);
    }

    [Fact]
    public void GetRequiredOptions_ThrowsWhenValueIsMissingFromSection()
    {
        // TopK omitted -> binds to 0 -> rejected by validation (no silent default).
        var config = Config(new()
        {
            ["Rag:MaxCosineDistance"] = "0.8",
            ["Rag:MaxCosineDistanceWhenKeywordMatched"] = "0.85",
            ["Rag:CandidatesPerMethod"] = "20"
        });

        var ex = Assert.Throws<InvalidOperationException>(() =>
            config.GetRequiredOptions<RagOptions>(RagOptions.SectionName));

        Assert.Contains("Rag:TopK", ex.Message);
    }

    [Fact]
    public void RagOptions_RejectsKeywordThresholdStricterThanVectorThreshold()
    {
        var config = Config(new()
        {
            ["Rag:TopK"] = "8",
            ["Rag:MaxCosineDistance"] = "0.8",
            ["Rag:MaxCosineDistanceWhenKeywordMatched"] = "0.7",
            ["Rag:CandidatesPerMethod"] = "20"
        });

        var ex = Assert.Throws<InvalidOperationException>(() =>
            config.GetRequiredOptions<RagOptions>(RagOptions.SectionName));

        Assert.Contains("MaxCosineDistanceWhenKeywordMatched", ex.Message);
    }

    [Fact]
    public void GetRequiredOptions_BindsValidSection()
    {
        var config = Config(new() { ["Embeddings:ModelId"] = "amazon.titan-embed-text-v2:0" });

        var options = config.GetRequiredOptions<EmbeddingOptions>(EmbeddingOptions.SectionName);

        Assert.Equal("amazon.titan-embed-text-v2:0", options.ModelId);
    }

    // Guards the real appsettings.json: the API must start with what is committed.
    [Fact]
    public void RealAppSettings_ContainValidOptionsForEverySection()
    {
        var config = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(FindRepositoryRoot(), "src", "LuminoSec.Api", "appsettings.json"))
            .Build();

        var bedrock = config.GetRequiredOptions<BedrockOptions>(BedrockOptions.SectionName);
        config.GetRequiredOptions<EmbeddingOptions>(EmbeddingOptions.SectionName);
        config.GetRequiredOptions<RagOptions>(RagOptions.SectionName);

        Assert.StartsWith("eu.", bedrock.ModelId); // EU inference profile — data residency decision 2026-12-06
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "LuminoSec.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Repository root (LuminoSec.slnx) not found.");
    }
}
