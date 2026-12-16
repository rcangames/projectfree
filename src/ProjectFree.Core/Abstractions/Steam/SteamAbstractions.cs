using ProjectFree.Domain.Steam;

namespace ProjectFree.Core.Abstractions.Steam;

/// <summary>A validated Steam installation path and the source that reported it.</summary>
public sealed record SteamInstallCandidate(string InstallPath, string Source);

/// <summary>Supplies possible Steam installation paths from one source (registry, defaults, environment).</summary>
public interface ISteamInstallPathProvider
{
    /// <summary>Stable source key. The UI localizes this through a "Steam_Source_*" resource.</summary>
    string Source { get; }

    IReadOnlyList<string> GetCandidatePaths();
}

/// <summary>Finds the active Steam installation from preferred and automatic candidates.</summary>
public interface ISteamInstallationLocator
{
    Task<SteamInstallCandidate?> LocateAsync(string? preferredPath, CancellationToken cancellationToken = default);
}

/// <summary>Reads Steam library folders for an installation.</summary>
public interface ISteamLibraryReader
{
    Task<IReadOnlyList<SteamLibrary>> ReadLibrariesAsync(string installPath, CancellationToken cancellationToken = default);
}

/// <summary>Checks whether the Steam client process is running.</summary>
public interface ISteamProcessProbe
{
    bool IsSteamRunning();
}

/// <summary>Runs a complete detection pass and writes the outcome to logs and operations.</summary>
public interface ISteamDetectionService
{
    Task<SteamDetectionResult> DetectAsync(string? preferredPath = null, CancellationToken cancellationToken = default);
}
