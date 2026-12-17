using ProjectFree.Domain.Library;
using ProjectFree.Domain.Steam;

namespace ProjectFree.Core.Abstractions.Library;

/// <summary>Reads installed games from the steamapps folders of accessible Steam libraries.</summary>
public interface IGameLibraryService
{
    Task<GameLibraryScanResult> ScanAsync(
        IReadOnlyList<SteamLibrary> libraries,
        CancellationToken cancellationToken = default);
}

/// <summary>Opens a game through Steam or shows its validated install folder in the shell.</summary>
public interface IGameLauncher
{
    void LaunchGame(uint appId);

    void OpenFolder(InstalledGame game);
}

/// <summary>
/// Compares the files on disk with the file list in the local Steam depot manifests.
/// The implementation is read-only; it never changes or repairs game files.
/// </summary>
public interface IGameFileVerifier
{
    Task<GameFileVerificationResult> VerifyAsync(
        InstalledGame game,
        CancellationToken cancellationToken = default);
}
