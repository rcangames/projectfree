namespace ProjectFree.Domain.Library;

/// <summary>Installation state derived from the StateFlags value of an appmanifest file.</summary>
public enum GameInstallState
{
    Installed,
    NeedsUpdate,
    Incomplete
}

/// <summary>Known bits of the Steam appmanifest StateFlags field.</summary>
public static class GameStateFlags
{
    public const uint Uninstalled = 1;
    public const uint UpdateRequired = 2;
    public const uint FullyInstalled = 4;
    public const uint FilesMissing = 32;
}

/// <summary>
/// One installed Steam application read from an appmanifest_*.acf file.
/// All values come from local files; no ownership or license data is inferred.
/// </summary>
public sealed record InstalledGame(
    uint AppId,
    string Name,
    string LibraryPath,
    string InstallDirectory,
    long SizeOnDiskBytes,
    uint StateFlags,
    DateTimeOffset? LastUpdatedUtc)
{
    /// <summary>True when the install folder is missing on disk or contains no files or folders.</summary>
    public bool IsFolderMissing { get; init; }

    public bool IsFullyInstalled =>
        (StateFlags & GameStateFlags.FullyInstalled) != 0
        && (StateFlags & (GameStateFlags.UpdateRequired | GameStateFlags.FilesMissing | GameStateFlags.Uninstalled)) == 0;

    public bool NeedsUpdate =>
        !IsFullyInstalled && (StateFlags & GameStateFlags.UpdateRequired) != 0;

    public GameInstallState InstallState => IsFolderMissing
        ? GameInstallState.Incomplete
        : IsFullyInstalled
            ? GameInstallState.Installed
            : NeedsUpdate
                ? GameInstallState.NeedsUpdate
                : GameInstallState.Incomplete;
}

/// <summary>Outcome of one library scan. Skipped manifests are unreadable, invalid or duplicate files.</summary>
public sealed record GameLibraryScanResult(
    IReadOnlyList<InstalledGame> Games,
    int ScannedLibraries,
    int UnreadableLibraries,
    int SkippedManifests);
