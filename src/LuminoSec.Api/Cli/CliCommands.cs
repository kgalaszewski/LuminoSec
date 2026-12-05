using System.Globalization;
using LuminoSec.Api.Ai;

namespace LuminoSec.Api.Cli;

// Developer commands run through the same host (DI, configuration, AWS
// credentials) as the API, instead of extra HTTP endpoints — no additional
// attack surface on the deployed API. Usage:
//   dotnet run --project src/LuminoSec.Api -- embed "some text"
internal static class CliCommands
{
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
            default:
                return false;
        }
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
