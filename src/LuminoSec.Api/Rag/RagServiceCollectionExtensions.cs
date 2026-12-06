using LuminoSec.Api.Rag.Ingestion;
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

        services.AddScoped<RagSeeder>();

        return services;
    }
}
