namespace LuminoSec.Api.Tests;

// Tests that read committed files (appsettings.json, data/rag/asvs, snapshots)
// locate the repository root by walking up from the test binaries — works the
// same locally and on the CI runner.
internal static class RepositoryRoot
{
    internal static string Find()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "LuminoSec.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Repository root (LuminoSec.slnx) not found.");
    }
}
