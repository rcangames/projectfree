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

/// <summary>One installed depot listed in the InstalledDepots block of an appmanifest file.</summary>
public sealed record InstalledDepot(uint DepotId, ulong ManifestId);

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

    /// <summary>Installed depots and their manifest IDs read from the appmanifest file.</summary>
    public IReadOnlyList<InstalledDepot> InstalledDepots { get; init; } = [];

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

/// <summary>Why one depot could not be checked against its local manifest file.</summary>
public enum DepotVerificationProblem
{
    ManifestMissing,
    ManifestUnreadable,
    ManifestInvalid,
    ManifestUnsupported,
    ManifestEncrypted
}

/// <summary>A depot that was listed in the appmanifest file but could not be verified.</summary>
public sealed record UnverifiedDepot(uint DepotId, ulong ManifestId, DepotVerificationProblem Problem);

/// <summary>Kind of mismatch found for one file listed in a depot manifest.</summary>
public enum GameFileIssueKind
{
    Missing,
    SizeMismatch,
    ContentMismatch,
    Unreadable
}

/// <summary>One missing or damaged file found during file verification.</summary>
public sealed record GameFileIssue(
    uint DepotId,
    string RelativePath,
    GameFileIssueKind Kind,
    long ExpectedSizeBytes,
    long? ActualSizeBytes);

/// <summary>Overall outcome of verifying one game against its local depot manifests.</summary>
public enum GameFileVerificationStatus
{
    Verified,
    IssuesFound,
    PartiallyVerified,
    NotVerifiable
}

/// <summary>Main reason why no file could be verified for a game.</summary>
public enum GameFileVerificationReason
{
    None,
    FolderMissing,
    NoInstalledDepots,
    NoManifestAvailable,
    NoFilesInManifests
}

/// <summary>
/// Result of comparing files on disk with the file list in local Steam depot manifests.
/// The result is read-only information; no file is changed or repaired.
/// </summary>
public sealed record GameFileVerificationResult(
    GameFileVerificationStatus Status,
    GameFileVerificationReason Reason,
    int VerifiedFiles,
    int MissingFiles,
    int DamagedFiles,
    int SkippedEntries,
    int DepotsChecked,
    IReadOnlyList<UnverifiedDepot> UnverifiedDepots,
    IReadOnlyList<GameFileIssue> Issues,
    int TotalIssues)
{
    public static GameFileVerificationResult NotVerifiable(
        GameFileVerificationReason reason,
        IReadOnlyList<UnverifiedDepot>? unverifiedDepots = null)
    {
        return new GameFileVerificationResult(
            GameFileVerificationStatus.NotVerifiable,
            reason,
            0,
            0,
            0,
            0,
            0,
            unverifiedDepots ?? [],
            [],
            0);
    }
}
