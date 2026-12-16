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
