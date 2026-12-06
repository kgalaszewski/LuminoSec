using System.Globalization;
using LuminoSec.Api.Ai;
using LuminoSec.Api.Rag.Ingestion;

namespace LuminoSec.Api.Cli;

// Developer commands run through the same host (DI, configuration, AWS
// credentials) as the API, instead of extra HTTP endpoints — no additional
// attack surface on the deployed API. Usage (from the repository root):
//   dotnet run --project src/LuminoSec.Api -- embed "some text"
//   dotnet run --project src/LuminoSec.Api -- seed-rag [directory]
internal static class CliCommands
{
    private const string DefaultRagDirectory = "data/rag/asvs";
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
