namespace LuminoSec.Api.Configuration;

// Options classes that validate themselves at startup.
internal interface IValidatableOptions
{
    // Throws InvalidOperationException with a message naming the bad setting.
    void Validate();
}

internal static class RequiredOptionsExtensions
{
    // Single source of truth: values live ONLY in configuration (appsettings.json,
    // environment variables, ...), never as silent defaults in code. A missing
    // section or value stops the application at startup (fail-fast) instead of
    // surfacing later as e.g. a call to a retired model.
    internal static T GetRequiredOptions<T>(this IConfiguration configuration, string sectionName)
        where T : class, IValidatableOptions
    {
        var section = configuration.GetSection(sectionName);
        if (!section.Exists())
        {
            throw new InvalidOperationException($"Configuration section '{sectionName}' is missing (expected in appsettings.json).");
        }

        var options = section.Get<T>()
            ?? throw new InvalidOperationException($"Configuration section '{sectionName}' could not be bound to {typeof(T).Name}.");

        options.Validate();
        return options;
    }

    internal static void RequireValue(string? value, string sectionName, string key)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"Configuration value '{sectionName}:{key}' is required.");
        }
    }
}
