using System.Globalization;
using LuminoSec.Api.Ai;
using LuminoSec.Api.Rag;
using LuminoSec.Api.Rag.Evaluation;
using LuminoSec.Api.Rag.Ingestion;
using LuminoSec.Api.Rag.Retrieval;

namespace LuminoSec.Api.Cli;

// Developer commands run through the same host (DI, configuration, AWS
// credentials) as the API, instead of extra HTTP endpoints — no additional
// attack surface on the deployed API. Usage (from the repository root):
//   dotnet run --project src/LuminoSec.Api -- embed "some text"
//   dotnet run --project src/LuminoSec.Api -- seed-rag [directory]
//   dotnet run --project src/LuminoSec.Api -- eval-rag [golden-set.json]
internal static class CliCommands
{
    private const string DefaultRagDirectory = "data/rag/asvs";
    private const string DefaultGoldenSet = "data/rag/eval/asvs-golden.json";
    private const string AsvsSourceName = "OWASP ASVS 5.0";
    private const string RepositoryMarkerFile = "LuminoSec.slnx";

    // Returns true when a command was handled (the API must then not start).
    internal static async Task<bool> TryRunAsync(WebApplication app, string[] args)
    {
        if (args.Length == 0)
        {
            return false;
        }

        switch (args[0])
        {
            case "embed":
                await EmbedAsync(app, args);
                return true;
            case "seed-rag":
                await SeedRagAsync(app, args);
                return true;
            case "eval-rag":
                await EvalRagAsync(app, args);
                return true;
            default:
                return false;
        }
    }

    private static async Task SeedRagAsync(WebApplication app, string[] args)
    {
        // `dotnet run` starts the app in the project directory, not where the command
        // was typed — so the default is resolved against the repository root.
        var directory = args.Length > 1 ? args[1] : Path.Combine(FindRepositoryRoot(), DefaultRagDirectory);

        // RagSeeder depends on the (scoped) DbContext, so it needs its own scope.
        await using var scope = app.Services.CreateAsyncScope();
        var seeder = scope.ServiceProvider.GetRequiredService<RagSeeder>();
        var result = await seeder.SeedAsync(directory, AsvsSourceName);

        Console.WriteLine($"Chunks: {result.TotalChunks}, inserted: {result.Inserted}, skipped (already stored): {result.Skipped}");
    }

    // Retrieval quality on the golden set: the real retriever with the real Titan
    // embeddings and the current "Rag" settings — run it after changing documents,
    // chunking, thresholds or the embedding model. Retrieval only: Claude is
    // never called, so one run costs ~20 Titan requests (fractions of a cent).
    private static async Task EvalRagAsync(WebApplication app, string[] args)
    {
        var path = args.Length > 1 ? args[1] : Path.Combine(FindRepositoryRoot(), DefaultGoldenSet);
        var cases = GoldenSet.Load(path);

        await using var scope = app.Services.CreateAsyncScope();
        var retriever = scope.ServiceProvider.GetRequiredService<IDocumentRetriever>();
        var options = scope.ServiceProvider.GetRequiredService<RagOptions>();

        var results = new List<CaseResult>();
        foreach (var goldenCase in cases)
        {
            results.Add(RagEvaluator.Evaluate(goldenCase, await retriever.SearchAsync(goldenCase.Query)));
        }

        Console.WriteLine();
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"eval-rag: {Path.GetFileName(path)} | TopK={options.TopK} MaxCosineDistance={options.MaxCosineDistance} MaxCosineDistanceWhenKeywordMatched={options.MaxCosineDistanceWhenKeywordMatched} CandidatesPerMethod={options.CandidatesPerMethod}"));
        Console.WriteLine();

        foreach (var result in results)
        {
            Console.WriteLine(Describe(result));
        }

        var summary = RagEvaluator.Summarize(results);
        Console.WriteLine();
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Hit rate:     {summary.HitRate:P0}  (on-topic cases with at least one expected id)"));
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Recall@{options.TopK}:     {summary.MeanRecall:P0}  (share of expected ids retrieved)"));
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"MRR:          {summary.MeanReciprocalRank:F2}  (1.00 = first expected id always at position 1)"));
        Console.WriteLine($"Noisy cases:  {summary.NoisyCases}/{summary.OnTopicCases}  (a forbidden id was retrieved)");
        Console.WriteLine($"Off-topic OK: {summary.OffTopicOk}/{summary.OffTopicCases}  (no sources for unrelated text)");
    }

    private static string Describe(CaseResult result)
    {
        var retrieved = result.RetrievedIds.Count == 0 ? "(none)" : string.Join(", ", result.RetrievedIds.Select(id => id ?? "-"));

        if (result.Case.OffTopic)
        {
            return $"[{(result.OffTopicOk ? "OK  " : "FAIL")}] {result.Case.Id,-26} off-topic | got: {retrieved}";
        }

        var status = result.Found.Count == result.Case.Expected.Count ? "OK  " : result.Hit ? "PART" : "MISS";
        var first = result.FirstHitRank is { } rank ? $"#{rank}" : "-";
        var missed = result.Missed.Count == 0 ? "" : $" | missed: {string.Join(", ", result.Missed)}";
        var noise = result.Noisy ? $" | NOISE: {string.Join(", ", result.ForbiddenFound)}" : "";

        return $"[{status}] {result.Case.Id,-26} found {result.Found.Count}/{result.Case.Expected.Count}, first {first}{missed}{noise} | got: {retrieved}";
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, RepositoryMarkerFile)))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new InvalidOperationException(
                $"Repository root ({RepositoryMarkerFile}) not found above {Directory.GetCurrentDirectory()}; pass the directory explicitly: seed-rag <directory>");
    }

    private static async Task EmbedAsync(WebApplication app, string[] args)
    {
        if (args.Length < 2 || string.IsNullOrWhiteSpace(args[1]))
        {
            Console.Error.WriteLine("Usage: embed \"text to embed\"");
            Environment.ExitCode = 1;
            return;
        }

        var embeddingClient = app.Services.GetRequiredService<IEmbeddingClient>();
        var embedding = await embeddingClient.EmbedAsync(args[1]);

        // With normalize=true the vector length (L2 norm) should be ~1.0.
        var norm = Math.Sqrt(embedding.Sum(x => (double)x * x));

        Console.WriteLine($"Dimensions: {embedding.Length}");
        Console.WriteLine($"L2 norm:    {norm.ToString("F4", CultureInfo.InvariantCulture)}");
        Console.WriteLine($"First 5:    [{string.Join(", ", embedding.Take(5).Select(x => x.ToString("F5", CultureInfo.InvariantCulture)))}]");
    }
}
