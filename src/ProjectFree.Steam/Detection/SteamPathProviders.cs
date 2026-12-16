using ProjectFree.Core.Abstractions.Steam;

namespace ProjectFree.Steam.Detection;

/// <summary>Explicit override for portable Steam installations and automated tests.</summary>
public sealed class EnvironmentSteamPathProvider : ISteamInstallPathProvider
{
    public const string EnvironmentVariableName = "PROJECTFREE_STEAM_PATH";

    public string Source => "environment";

    public IReadOnlyList<string> GetCandidatePaths()
    {
        var value = Environment.GetEnvironmentVariable(EnvironmentVariableName);
        return string.IsNullOrWhiteSpace(value) ? [] : [value.Trim()];
    }
}

/// <summary>Standard 64-bit Windows install locations: Program Files (x86), Program Files and %SystemDrive%\Steam.</summary>
public sealed class DefaultPathSteamPathProvider : ISteamInstallPathProvider
{
    public string Source => "default_path";

    public IReadOnlyList<string> GetCandidatePaths()
    {
        if (!OperatingSystem.IsWindows())
        {
            return [];
        }

        var candidates = new List<string>(3);
        Add(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));

        var systemDrive = Environment.GetEnvironmentVariable("SystemDrive");
        if (!string.IsNullOrWhiteSpace(systemDrive))
        {
            candidates.Add(Path.Combine(systemDrive + Path.DirectorySeparatorChar, "Steam"));
        }

        return candidates;

        void Add(string programFiles)
        {
            if (!string.IsNullOrWhiteSpace(programFiles) && Path.IsPathFullyQualified(programFiles))
            {
                candidates.Add(Path.Combine(programFiles, "Steam"));
            }
        }
    }
}
