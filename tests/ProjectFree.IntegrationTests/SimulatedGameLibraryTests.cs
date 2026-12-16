using Microsoft.Extensions.Logging.Abstractions;
using ProjectFree.Library;
using ProjectFree.Steam.Libraries;

namespace ProjectFree.IntegrationTests;

/// <summary>
/// Uses real temporary folders, libraryfolders.vdf and appmanifest files with the real
/// Steam library reader and game library service. It does not use a real Steam client.
/// </summary>
public sealed class SimulatedGameLibraryTests
{
    [Fact]
    public async Task ScanAsync_SimulatedSteamLibraries_ReadsManifestsFromBothLibraries()
    {
        using var temp = new TestDirectory();
        var install = temp.CreateDirectory("Steam");
        var secondLibrary = temp.CreateDirectory("SteamLibrary2");
        var installSteamApps = Path.Combine(install, "steamapps");
        var secondSteamApps = Path.Combine(secondLibrary, "steamapps");
        Directory.CreateDirectory(installSteamApps);
        Directory.CreateDirectory(secondSteamApps);
        Directory.CreateDirectory(Path.Combine(installSteamApps, "common", "Team Fortress 2"));
        await File.WriteAllTextAsync(
            Path.Combine(installSteamApps, "common", "Team Fortress 2", "readme.txt"),
            "game files");

        var vdf = $$"""
            "libraryfolders"
            {
                "0"
                {
                    "path" "{{Escape(install)}}"
                    "apps" { "440" "Team Fortress 2" }
                }
                "1"
                {
                    "path" "{{Escape(secondLibrary)}}"
                    "apps" { "620" "Portal 2" }
                }
            }
            """;
        await File.WriteAllTextAsync(Path.Combine(installSteamApps, "libraryfolders.vdf"), vdf);
        await File.WriteAllTextAsync(
            Path.Combine(installSteamApps, "appmanifest_440.acf"),
            Manifest("440", "Team Fortress 2", "Team Fortress 2", "4"));
        await File.WriteAllTextAsync(
            Path.Combine(secondSteamApps, "appmanifest_620.acf"),
            Manifest("620", "Portal 2", "Portal 2", "6"));

        var libraryReader = new SteamLibraryReader(NullLogger<SteamLibraryReader>.Instance);
        var libraries = await libraryReader.ReadLibrariesAsync(install);
        var service = new GameLibraryService(NullLogger<GameLibraryService>.Instance);

        var result = await service.ScanAsync(libraries);

        Assert.Equal(2, result.ScannedLibraries);
        Assert.Equal(0, result.UnreadableLibraries);
        Assert.Equal(0, result.SkippedManifests);
        var games = result.Games.OrderBy(game => game.AppId).ToArray();
        Assert.Equal([440u, 620u], games.Select(game => game.AppId));
        Assert.Equal(Path.Combine(Path.GetFullPath(install), "steamapps", "common", "Team Fortress 2"), games[0].InstallDirectory);
        Assert.Equal(Path.Combine(Path.GetFullPath(secondLibrary), "steamapps", "common", "Portal 2"), games[1].InstallDirectory);
        Assert.False(games[0].IsFolderMissing);
        Assert.Equal(ProjectFree.Domain.Library.GameInstallState.Installed, games[0].InstallState);
        Assert.True(games[1].IsFolderMissing);
        Assert.Equal(ProjectFree.Domain.Library.GameInstallState.Incomplete, games[1].InstallState);
    }

    private static string Escape(string path)
    {
        return path.Replace("\\", "/", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);
    }

    private static string Manifest(string appId, string name, string installDir, string flags)
    {
        return $$"""
            "AppState"
            {
                "appid"       "{{appId}}"
                "name"        "{{name}}"
                "installdir"  "{{installDir}}"
                "SizeOnDisk"  "1048576"
                "StateFlags"  "{{flags}}"
                "LastUpdated" "1700000000"
            }
            """;
    }
}
