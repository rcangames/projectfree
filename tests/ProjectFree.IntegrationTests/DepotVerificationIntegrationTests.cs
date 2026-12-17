using Microsoft.Extensions.Logging.Abstractions;
using ProjectFree.Domain.Library;
using ProjectFree.Domain.Steam;
using ProjectFree.Library;
using ProjectFree.Library.Manifests;
using ProjectFree.TestSupport;

namespace ProjectFree.IntegrationTests;

/// <summary>
/// Uses real temporary folders, appmanifest files, depotcache manifest files and game files
/// with the real library scanner and file verifier. No Steam client is needed.
/// </summary>
public sealed class DepotVerificationIntegrationTests
{
    [Fact]
    public async Task ScanAndVerify_ZipWrappedManifest_DetectsMissingAndChangedFiles()
    {
        using var temp = new TestDirectory();
        var libraryPath = temp.CreateDirectory("Steam");
        var steamApps = Path.Combine(libraryPath, "steamapps");
        Directory.CreateDirectory(steamApps);
        var install = Path.Combine(steamApps, "common", "Portal 2");
        Directory.CreateDirectory(Path.Combine(install, "bin"));
        await File.WriteAllTextAsync(Path.Combine(install, "bin", "portal.exe"), "portal");
        await File.WriteAllTextAsync(Path.Combine(install, "readme.txt"), "changed");

        var manifest = TestDepotManifestBuilder.Build(
            620,
            123456789012345,
            [
                new TestDepotEntry("bin\\portal.exe", "portal"u8.ToArray()),
                new TestDepotEntry("readme.txt", "1234567"u8.ToArray()),
                new TestDepotEntry("missing.dat", "missing"u8.ToArray())
            ],
            compressToZip: true);
        var depotCache = Path.Combine(steamApps, "depotcache");
        Directory.CreateDirectory(depotCache);
        await File.WriteAllBytesAsync(Path.Combine(depotCache, "620_123456789012345.manifest"), manifest);

        await File.WriteAllTextAsync(
            Path.Combine(steamApps, "appmanifest_620.acf"),
            """
            "AppState"
            {
                "appid"       "620"
                "name"        "Portal 2"
                "installdir"  "Portal 2"
                "SizeOnDisk"  "1048576"
                "StateFlags"  "4"
                "LastUpdated" "1700000000"
                "InstalledDepots"
                {
                    "620"
                    {
                        "manifest" "123456789012345"
                    }
                }
            }
            """);

        var libraryService = new GameLibraryService(NullLogger<GameLibraryService>.Instance);
        var scan = await libraryService.ScanAsync(
            [new SteamLibrary(Path.GetFullPath(libraryPath), true, 1)]);
        var game = Assert.Single(scan.Games);
        Assert.Equal(new InstalledDepot(620, 123456789012345UL), Assert.Single(game.InstalledDepots));

        var verifier = new GameFileVerifier(NullLogger<GameFileVerifier>.Instance);
        var result = await verifier.VerifyAsync(game);

        Assert.Equal(GameFileVerificationStatus.IssuesFound, result.Status);
        Assert.Equal(1, result.VerifiedFiles);
        Assert.Equal(1, result.MissingFiles);
        Assert.Equal(1, result.DamagedFiles);
        Assert.Equal(2, result.TotalIssues);
        Assert.Single(result.Issues, issue => issue is { RelativePath: "missing.dat", Kind: GameFileIssueKind.Missing });
        Assert.Single(result.Issues, issue => issue is { RelativePath: "readme.txt", Kind: GameFileIssueKind.ContentMismatch });
        Assert.Equal("changed", await File.ReadAllTextAsync(Path.Combine(install, "readme.txt")));
    }
}
