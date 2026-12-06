using LuminoSec.Api.Rag.Ingestion;
using LuminoSec.Api.Rag.Retrieval;
using Microsoft.EntityFrameworkCore;

namespace LuminoSec.Api.Rag;

internal static class RagServiceCollectionExtensions
{
    private const string ConnectionStringName = "LuminoSec";

    internal static IServiceCollection AddRagFeature(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(ConnectionStringName)
            ?? throw new InvalidOperationException(
                $"Connection string '{ConnectionStringName}' is not configured (use `dotnet user-secrets` locally).");

        services.AddDbContext<LuminoSecDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql => npgsql.UseVector()));

        var ragOptions = configuration.GetSection(RagOptions.SectionName).Get<RagOptions>() ?? new RagOptions();
        ragOptions.Validate();
        services.AddSingleton(ragOptions);

        services.AddScoped<RagSeeder>();
        services.AddScoped<IDocumentRetriever, DocumentRetriever>();

        return services;
    }
}
