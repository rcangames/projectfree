using Microsoft.Extensions.Logging.Abstractions;
using ProjectFree.Core.Abstractions.Steam;
using ProjectFree.Domain.Operations;
using ProjectFree.Domain.Steam;
using ProjectFree.Infrastructure.Paths;
using ProjectFree.Infrastructure.Persistence;
using ProjectFree.Steam;
using ProjectFree.Steam.Detection;
using ProjectFree.Steam.Libraries;

namespace ProjectFree.IntegrationTests;

/// <summary>
/// Simulation tests: they use real files, SQLite, VDF parsing and the composite locator with
/// a temporary fake Steam folder. They do NOT use a real Steam client or network access.
/// </summary>
public sealed class SimulatedSteamDetectionTests
{
    [Fact]
    public async Task DetectAsync_SimulatedSteamInstallation_FindsLibrariesAndRecordsHistory()
    {
        using var temp = new TestDirectory();
        var fixture = await DatabaseFixture.CreateAsync(temp);
        var install = temp.CreateDirectory("Steam");
        var secondLibrary = temp.CreateDirectory("SteamLibrary2");
        var missingLibrary = Path.Combine(temp.Path, "MovedLibrary");
        File.WriteAllText(Path.Combine(install, "steam.exe"), string.Empty);
        Directory.CreateDirectory(Path.Combine(install, "steamapps"));
        Directory.CreateDirectory(Path.Combine(secondLibrary, "steamapps"));

        var vdf = $$"""
            "libraryfolders"
            {
                "0"
                {
                    "path" "{{Escape(install)}}"
                    "apps" { "228980" "Steamworks Common Redistributables" }
                }
                "1"
                {
                    "path" "{{Escape(secondLibrary)}}"
                    "apps" { "440" "Team Fortress 2" "620" "Portal 2" }
                }
                "2" { "path" "{{Escape(missingLibrary)}}" }
            }
            """;
        await File.WriteAllTextAsync(
            Path.Combine(install, "steamapps", "libraryfolders.vdf"),
            vdf);

        var locator = new CompositeSteamInstallationLocator(
            [new FixedPathProvider("environment", install)],
            NullLogger<CompositeSteamInstallationLocator>.Instance);
        var service = new SteamDetectionService(
            locator,
            new SteamLibraryReader(NullLogger<SteamLibraryReader>.Instance),
            new FixedProcessProbe(isRunning: true),
            fixture.Operations,
            NullLogger<SteamDetectionService>.Instance);

        var result = await service.DetectAsync();

        Assert.Equal(SteamDetectionState.Found, result.State);
        var installation = Assert.IsType<SteamInstallation>(result.Installation);
        Assert.Equal(Path.GetFullPath(install), installation.InstallPath);
        Assert.Equal(Path.GetFullPath(install) + Path.DirectorySeparatorChar + "steam.exe", installation.ExecutablePath);
        Assert.Equal("environment", installation.Source);
        Assert.True(installation.IsRunning);
        Assert.Equal(3, installation.Libraries.Count);

        Assert.Equal(Path.GetFullPath(install), installation.Libraries[0].Path);
        Assert.True(installation.Libraries[0].IsAccessible);
        Assert.Equal(1, installation.Libraries[0].ListedAppCount);
        Assert.Equal(Path.GetFullPath(secondLibrary), installation.Libraries[1].Path);
        Assert.True(installation.Libraries[1].IsAccessible);
        Assert.Equal(2, installation.Libraries[1].ListedAppCount);
        Assert.Equal(Path.GetFullPath(missingLibrary), installation.Libraries[2].Path);
        Assert.False(installation.Libraries[2].IsAccessible);

        var operation = Assert.Single(await fixture.Operations.GetRecentAsync(5));
        Assert.Equal(OperationEvents.SteamFound, operation.EventCode);
        Assert.Equal("environment", operation.Detail);
    }

    [Fact]
    public async Task DetectAsync_SimulatedMissingSteam_RecordsNotFoundWithoutGuessingAPath()
    {
        using var temp = new TestDirectory();
        var fixture = await DatabaseFixture.CreateAsync(temp);
        var emptyInstall = temp.CreateDirectory("NotSteam");

        var locator = new CompositeSteamInstallationLocator(
            [new FixedPathProvider("registry", emptyInstall)],
            NullLogger<CompositeSteamInstallationLocator>.Instance);
        var service = new SteamDetectionService(
            locator,
            new SteamLibraryReader(NullLogger<SteamLibraryReader>.Instance),
            new FixedProcessProbe(isRunning: false),
            fixture.Operations,
            NullLogger<SteamDetectionService>.Instance);

        var result = await service.DetectAsync();

        Assert.Equal(SteamDetectionState.NotFound, result.State);
        Assert.Null(result.Installation);
        var operation = Assert.Single(await fixture.Operations.GetRecentAsync(5));
        Assert.Equal(OperationEvents.SteamNotFound, operation.EventCode);
    }

    [Fact]
    public async Task AppPaths_DefaultResolutionHonorsAbsoluteOverrideAndRejectsRelativeOverride()
    {
        var previous = Environment.GetEnvironmentVariable(AppPaths.DataDirectoryEnvironmentVariable);
        using var temp = new TestDirectory();
        try
        {
            Environment.SetEnvironmentVariable(AppPaths.DataDirectoryEnvironmentVariable, temp.Path);

            var resolved = AppPaths.CreateDefault();

            Assert.Equal(Path.GetFullPath(temp.Path), resolved.RootDirectory);
            Assert.Equal(Path.Combine(Path.GetFullPath(temp.Path), AppPaths.DatabaseFileName), resolved.DatabasePath);
        }
        finally
        {
            Environment.SetEnvironmentVariable(AppPaths.DataDirectoryEnvironmentVariable, previous);
        }

        Assert.Throws<ArgumentException>(() => AppPaths.Create("relative-folder"));
    }

    private static string Escape(string path)
    {
        return path.Replace("\\", "/", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);
    }

    private sealed class FixedPathProvider(string source, params string[] paths) : ISteamInstallPathProvider
    {
        public string Source => source;

        public IReadOnlyList<string> GetCandidatePaths()
        {
            return paths;
        }
    }

    private sealed class FixedProcessProbe(bool isRunning) : ISteamProcessProbe
    {
        public bool IsSteamRunning()
        {
            return isRunning;
        }
    }
}
