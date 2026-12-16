using ProjectFree.Core.Abstractions.Settings;

namespace ProjectFree.Infrastructure.Paths;

/// <summary>
/// Resolves all writable Project Free locations. The default is
/// %LOCALAPPDATA%\ProjectFree, so the app runs without administrator rights.
/// PROJECTFREE_DATA_DIR can point to another absolute folder for portable use or tests.
/// No secrets are written under these paths.
/// </summary>
public sealed class AppPaths : IAppDataLocation
{
    public const string DataDirectoryEnvironmentVariable = "PROJECTFREE_DATA_DIR";
    public const string DatabaseFileName = "projectfree.db";

    private AppPaths(string rootDirectory)
    {
        RootDirectory = rootDirectory;
    }

    public string RootDirectory { get; }

    public string DatabasePath => Path.Combine(RootDirectory, DatabaseFileName);

    public string LogsDirectory => Path.Combine(RootDirectory, "logs");

    public string BackupsDirectory => Path.Combine(RootDirectory, "backups");

    public static AppPaths CreateDefault()
    {
        var overrideDirectory = Environment.GetEnvironmentVariable(DataDirectoryEnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(overrideDirectory))
        {
            return Create(overrideDirectory);
        }

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localAppData) || !Path.IsPathFullyQualified(localAppData))
        {
            throw new InvalidOperationException("The local application data folder could not be resolved.");
        }

        return new AppPaths(Path.Combine(localAppData, "ProjectFree"));
    }

    public static AppPaths Create(string rootDirectory)
    {
        if (string.IsNullOrWhiteSpace(rootDirectory) || !Path.IsPathFullyQualified(rootDirectory))
        {
            throw new ArgumentException("The data directory must be an absolute path.", nameof(rootDirectory));
        }

        var fullPath = Path.GetFullPath(rootDirectory);
        return new AppPaths(Path.TrimEndingDirectorySeparator(fullPath));
    }

    public void EnsureCreated()
    {
        Directory.CreateDirectory(RootDirectory);
        Directory.CreateDirectory(LogsDirectory);
    }
}
