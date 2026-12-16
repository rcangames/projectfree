using System.Diagnostics;
using System.Globalization;
using ProjectFree.Core.Abstractions.Library;
using ProjectFree.Domain.Library;

namespace ProjectFree.Library.Runtime;

/// <summary>
/// Starts games through the official steam://rungameid URI and opens only validated install
/// folders. It does not start game executables directly.
/// </summary>
public sealed class SteamGameLauncher : IGameLauncher
{
    public void LaunchGame(uint appId)
    {
        if (appId == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(appId), "The AppID must be greater than zero.");
        }

        var uri = $"steam://rungameid/{appId.ToString(CultureInfo.InvariantCulture)}";
        Process.Start(new ProcessStartInfo
        {
            FileName = uri,
            UseShellExecute = true
        });
    }

    public void OpenFolder(InstalledGame game)
    {
        ArgumentNullException.ThrowIfNull(game);

        var commonDirectory = Path.GetFullPath(Path.Combine(game.LibraryPath, "steamapps", "common"));
        var targetDirectory = Path.GetFullPath(game.InstallDirectory);
        var prefix = Path.EndsInDirectorySeparator(commonDirectory)
            ? commonDirectory
            : commonDirectory + Path.DirectorySeparatorChar;
        var comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

        if (!targetDirectory.StartsWith(prefix, comparison))
        {
            throw new InvalidOperationException("The install folder is outside the library common folder.");
        }

        if (!Directory.Exists(targetDirectory))
        {
            throw new DirectoryNotFoundException("The install folder does not exist.");
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = targetDirectory,
            UseShellExecute = true
        });
    }
}
