using Microsoft.Extensions.Logging.Abstractions;
using ProjectFree.Domain.Library;
using ProjectFree.Library.Manifests;
using ProjectFree.TestSupport;

namespace ProjectFree.UnitTests;

public sealed class AppManifestDepotTests
{
    [Fact]
    public void TryParse_InstalledDepots_ParsesValidEntriesAndSkipsInvalidOnes()
    {
        const string content = """
            "AppState"
            {
                "appid"       "440"
                "name"        "Team Fortress 2"
                "installdir"  "Team Fortress 2"
                "StateFlags"  "4"
                "InstalledDepots"
                {
                    "441"
                    {
                        "manifest" "1111111111111111111"
                        "size"     "123"
                    }
                    "442"
                    {
                        "manifest" "2222222222222222222"
                    }
                    "bad"
                    {
                        "manifest" "333"
                    }
                    "441"
                    {
                        "manifest" "444"
                    }
                    "443"
                    {
                        "manifest" "not-a-number"
                    }
                    "444"
                    {
                        "manifest" "0"
                    }
                }
                "SharedDepots"
                {
                    "228990"
                    {
                        "manifest" "555"
                    }
                }
            }
            """;

        var parsed = AppManifestParser.TryParse(content, 440, "/opt/steam", out var game, out var error);

        Assert.True(parsed, error);
        var depots = game!.InstalledDepots;
        Assert.Equal(2, depots.Count);
        Assert.Equal(new InstalledDepot(441, 1111111111111111111UL), depots[0]);
        Assert.Equal(new InstalledDepot(442, 2222222222222222222UL), depots[1]);
    }

    [Fact]
    public void TryParse_WithoutInstalledDepots_ReturnsEmptyList()
    {
        const string content = """
            "AppState"
            {
                "appid"       "440"
                "name"        "Team Fortress 2"
                "installdir"  "Team Fortress 2"
                "StateFlags"  "4"
            }
            """;

        var parsed = AppManifestParser.TryParse(content, 440, "/opt/steam", out var game, out var error);

        Assert.True(parsed, error);
        Assert.Empty(game!.InstalledDepots);
    }
}

public sealed class DepotManifestParserTests
{
    private static readonly byte[] Content = "game-content"u8.ToArray();

    [Fact]
    public void TryParse_ProtobufSections_ReadsFilesAndNormalizesPaths()
    {
        var data = TestDepotManifestBuilder.Build(
            100,
            200,
            [
                new TestDepotEntry("bin\\game.exe", Content),
                new TestDepotEntry("bin", Flags: DepotManifestFile.DirectoryFlag),
                new TestDepotEntry("link", Flags: DepotManifestFile.SymlinkFlag, LinkTarget: "bin\\game.exe")
            ]);

        var parsed = DepotManifestParser.TryParse(data, 100, 200, out var manifest, out var error, out var detail);

        Assert.True(parsed, detail);
        Assert.Equal(DepotManifestParseError.None, error);
        Assert.Equal(100u, manifest!.DepotId);
        Assert.Equal(200UL, manifest.ManifestId);
        Assert.False(manifest.FilenamesEncrypted);
        Assert.Equal(3, manifest.Files.Count);

        var file = manifest.Files[0];
        Assert.Equal("bin/game.exe", file.RelativePath);
        Assert.Equal(Content.Length, file.SizeBytes);
        Assert.Equal(20, file.Sha1!.Length);
        Assert.Equal(System.Security.Cryptography.SHA1.HashData(Content), file.Sha1);
        Assert.False(file.IsDirectory);
        Assert.False(file.IsSymlink);

        Assert.True(manifest.Files[1].IsDirectory);
        Assert.False(manifest.Files[1].IsSymlink);
        Assert.True(manifest.Files[2].IsSymlink);
    }

    [Fact]
    public void TryParse_ZipWrappedManifest_IsUnwrappedWithoutExtractingToDisk()
    {
        var data = TestDepotManifestBuilder.Build(
            100,
            200,
            [new TestDepotEntry("data/file.bin", Content)],
            compressToZip: true);

        var parsed = DepotManifestParser.TryParse(data, 100, 200, out var manifest, out _, out var detail);

        Assert.True(parsed, detail);
        var file = Assert.Single(manifest!.Files);
        Assert.Equal("data/file.bin", file.RelativePath);
    }

    [Fact]
    public void TryParse_EncryptedFileNames_ReturnsEncryptedFlagWithoutFileList()
    {
        var data = TestDepotManifestBuilder.Build(
            100,
            200,
            [new TestDepotEntry("cipher-text", Content)],
            encrypted: true);

        var parsed = DepotManifestParser.TryParse(data, 100, 200, out var manifest, out _, out var detail);

        Assert.True(parsed, detail);
        Assert.True(manifest!.FilenamesEncrypted);
        Assert.Empty(manifest.Files);
    }

    [Fact]
    public void TryParse_MismatchedMetadataIds_AreRejected()
    {
        var wrongDepot = TestDepotManifestBuilder.Build(100, 200, [], metadataDepotId: 101);
        var wrongManifest = TestDepotManifestBuilder.Build(100, 200, [], metadataManifestId: 201);

        Assert.False(DepotManifestParser.TryParse(wrongDepot, 100, 200, out _, out var depotError, out _));
        Assert.Equal(DepotManifestParseError.InvalidFormat, depotError);
        Assert.False(DepotManifestParser.TryParse(wrongManifest, 100, 200, out _, out var manifestError, out _));
        Assert.Equal(DepotManifestParseError.InvalidFormat, manifestError);
    }

    [Fact]
    public void TryParse_LegacyBinaryManifest_IsReportedAsUnsupported()
    {
        var data = new byte[64];
        BitConverter.GetBytes(TestDepotManifestBuilder.LegacyMagic).CopyTo(data, 0);

        var parsed = DepotManifestParser.TryParse(data, 100, 200, out _, out var error, out _);

        Assert.False(parsed);
        Assert.Equal(DepotManifestParseError.UnsupportedFormat, error);
    }

    [Fact]
    public void TryParse_TruncatedOrUnknownSections_AreRejected()
    {
        var valid = TestDepotManifestBuilder.Build(100, 200, [new TestDepotEntry("a.txt", Content)]);
        var truncated = valid[..^1];

        Assert.False(DepotManifestParser.TryParse(truncated, 100, 200, out _, out var truncationError, out _));
        Assert.Equal(DepotManifestParseError.InvalidFormat, truncationError);

        using var unknown = new MemoryStream();
        TestDepotManifestBuilder.WriteUInt32(unknown, 0x12345678);
        TestDepotManifestBuilder.WriteUInt32(unknown, 0);
        Assert.False(DepotManifestParser.TryParse(unknown.ToArray(), 100, 200, out _, out var unknownError, out _));
        Assert.Equal(DepotManifestParseError.InvalidFormat, unknownError);

        using var oversizedSection = new MemoryStream();
        TestDepotManifestBuilder.WriteUInt32(oversizedSection, TestDepotManifestBuilder.PayloadMagic);
        TestDepotManifestBuilder.WriteUInt32(oversizedSection, (uint)DepotManifestParser.MaxUncompressedBytes + 1);
        Assert.False(DepotManifestParser.TryParse(oversizedSection.ToArray(), 100, 200, out _, out var sizeError, out _));
        Assert.Equal(DepotManifestParseError.InvalidFormat, sizeError);
    }

    [Theory]
    [InlineData("../outside.txt")]
    [InlineData("folder/../../outside.txt")]
    [InlineData("/absolute/path.txt")]
    [InlineData("\\absolute\\path.txt")]
    [InlineData("C:\\Windows\\file.txt")]
    [InlineData("folder//file.txt")]
    [InlineData("folder/file.txt:stream")]
    [InlineData("folder./file.txt")]
    [InlineData("folder/file.txt ")]
    [InlineData("folder/\0file.txt")]
    public void TryParse_UnsafeRelativePaths_AreRejected(string path)
    {
        var data = TestDepotManifestBuilder.Build(100, 200, [new TestDepotEntry(path, Content)]);

        var parsed = DepotManifestParser.TryParse(data, 100, 200, out _, out var error, out _);

        Assert.False(parsed);
        Assert.Equal(DepotManifestParseError.InvalidFormat, error);
    }

    [Fact]
    public void TryParse_InvalidHashesAndDuplicatePaths_AreRejected()
    {
        var badHash = TestDepotManifestBuilder.Build(
            100,
            200,
            [new TestDepotEntry("file.bin", Content, HashOverride: new byte[19])]);
        Assert.False(DepotManifestParser.TryParse(badHash, 100, 200, out _, out _, out _));

        var duplicate = TestDepotManifestBuilder.Build(
            100,
            200,
            [new TestDepotEntry("Data/File.bin", Content), new TestDepotEntry("data/file.bin", Content)]);
        Assert.False(DepotManifestParser.TryParse(duplicate, 100, 200, out _, out _, out _));
    }

    [Fact]
    public void TryParse_EmptyOrOversizedManifest_IsRejected()
    {
        Assert.False(DepotManifestParser.TryParse([], 100, 200, out _, out _, out _));
        Assert.False(DepotManifestParser.TryParse(
            new byte[DepotManifestParser.MaxManifestBytes + 1],
            100,
            200,
            out _,
            out _,
            out _));
    }
}

public sealed class GameFileVerifierTests
{
    [Fact]
    public async Task VerifyAsync_MatchingFiles_ReturnsVerifiedAndDoesNotModifyFiles()
    {
        using var temp = new TestDirectory();
        var library = temp.CreateDirectory("Steam");
        var install = CreateInstallFolder(library, "Game");
        var gameContent = "game-bytes"u8.ToArray();
        var configContent = "config"u8.ToArray();
        Directory.CreateDirectory(Path.Combine(install, "bin"));
        await File.WriteAllBytesAsync(Path.Combine(install, "bin", "game.exe"), gameContent);
        await File.WriteAllBytesAsync(Path.Combine(install, "config.txt"), configContent);
        WriteManifest(library, 1000, 5000, TestDepotManifestBuilder.Build(
            1000,
            5000,
            [
                new TestDepotEntry("bin\\game.exe", gameContent),
                new TestDepotEntry("config.txt", configContent),
                new TestDepotEntry("bin", Flags: DepotManifestFile.DirectoryFlag),
                new TestDepotEntry("link", Flags: DepotManifestFile.SymlinkFlag, LinkTarget: "config.txt")
            ]));
        var verifier = new GameFileVerifier(NullLogger<GameFileVerifier>.Instance);

        var result = await verifier.VerifyAsync(CreateGame(library, "Game", new InstalledDepot(1000, 5000)));

        Assert.Equal(GameFileVerificationStatus.Verified, result.Status);
        Assert.Equal(GameFileVerificationReason.None, result.Reason);
        Assert.Equal(2, result.VerifiedFiles);
        Assert.Equal(0, result.MissingFiles);
        Assert.Equal(0, result.DamagedFiles);
        Assert.Equal(1, result.SkippedEntries);
        Assert.Equal(1, result.DepotsChecked);
        Assert.Empty(result.UnverifiedDepots);
        Assert.Empty(result.Issues);
        Assert.Equal(0, result.TotalIssues);
        Assert.Equal(gameContent, await File.ReadAllBytesAsync(Path.Combine(install, "bin", "game.exe")));
        Assert.Equal(configContent, await File.ReadAllBytesAsync(Path.Combine(install, "config.txt")));
    }

    [Fact]
    public async Task VerifyAsync_MissingAndDamagedFiles_ReportsEachKind()
    {
        using var temp = new TestDirectory();
        var library = temp.CreateDirectory("Steam");
        var install = CreateInstallFolder(library, "Game");
        await File.WriteAllTextAsync(Path.Combine(install, "ok.txt"), "ok");
        await File.WriteAllTextAsync(Path.Combine(install, "size.txt"), "short");
        await File.WriteAllTextAsync(Path.Combine(install, "content.txt"), "wxyz");
        WriteManifest(library, 2000, 6000, TestDepotManifestBuilder.Build(
            2000,
            6000,
            [
                new TestDepotEntry("ok.txt", "ok"u8.ToArray()),
                new TestDepotEntry("missing.txt", "missing"u8.ToArray()),
                new TestDepotEntry("size.txt", "expected-size"u8.ToArray()),
                new TestDepotEntry("content.txt", "abcd"u8.ToArray())
            ]));
        var verifier = new GameFileVerifier(NullLogger<GameFileVerifier>.Instance);

        var result = await verifier.VerifyAsync(CreateGame(library, "Game", new InstalledDepot(2000, 6000)));

        Assert.Equal(GameFileVerificationStatus.IssuesFound, result.Status);
        Assert.Equal(1, result.VerifiedFiles);
        Assert.Equal(1, result.MissingFiles);
        Assert.Equal(2, result.DamagedFiles);
        Assert.Equal(3, result.TotalIssues);
        Assert.Equal(3, result.Issues.Count);
        Assert.Single(result.Issues, issue => issue is { RelativePath: "missing.txt", Kind: GameFileIssueKind.Missing });
        Assert.Single(result.Issues, issue => issue is { RelativePath: "size.txt", Kind: GameFileIssueKind.SizeMismatch });
        Assert.Single(result.Issues, issue => issue is { RelativePath: "content.txt", Kind: GameFileIssueKind.ContentMismatch });
        Assert.Equal("short", await File.ReadAllTextAsync(Path.Combine(install, "size.txt")));
        Assert.Equal("wxyz", await File.ReadAllTextAsync(Path.Combine(install, "content.txt")));
    }

    [Fact]
    public async Task VerifyAsync_OneMissingManifest_ReturnsPartiallyVerified()
    {
        using var temp = new TestDirectory();
        var library = temp.CreateDirectory("Steam");
        var install = CreateInstallFolder(library, "Game");
        await File.WriteAllTextAsync(Path.Combine(install, "ok.txt"), "ok");
        WriteManifest(library, 3000, 7000, TestDepotManifestBuilder.Build(
            3000,
            7000,
            [new TestDepotEntry("ok.txt", "ok"u8.ToArray())]));
        var verifier = new GameFileVerifier(NullLogger<GameFileVerifier>.Instance);

        var result = await verifier.VerifyAsync(CreateGame(
            library,
            "Game",
            new InstalledDepot(3000, 7000),
            new InstalledDepot(3001, 7001)));

        Assert.Equal(GameFileVerificationStatus.PartiallyVerified, result.Status);
        Assert.Equal(1, result.VerifiedFiles);
        Assert.Equal(1, result.DepotsChecked);
        var unverified = Assert.Single(result.UnverifiedDepots);
        Assert.Equal(new UnverifiedDepot(3001, 7001, DepotVerificationProblem.ManifestMissing), unverified);
    }

    [Fact]
    public async Task VerifyAsync_UnusableManifests_ReturnsNotVerifiableWithProblem()
    {
        using var temp = new TestDirectory();
        var library = temp.CreateDirectory("Steam");
        CreateInstallFolder(library, "Game");
        var depotCache = Path.Combine(library, "steamapps", "depotcache");
        Directory.CreateDirectory(depotCache);
        await File.WriteAllBytesAsync(
            Path.Combine(depotCache, "4000_8000.manifest"),
            TestDepotManifestBuilder.Build(4000, 8000, [new TestDepotEntry("a.txt", "a"u8.ToArray())], encrypted: true));
        await File.WriteAllBytesAsync(Path.Combine(depotCache, "4001_8001.manifest"), [1, 2, 3, 4]);
        var legacy = new byte[16];
        BitConverter.GetBytes(TestDepotManifestBuilder.LegacyMagic).CopyTo(legacy, 0);
        await File.WriteAllBytesAsync(Path.Combine(depotCache, "4002_8002.manifest"), legacy);
        var verifier = new GameFileVerifier(NullLogger<GameFileVerifier>.Instance);

        var encrypted = await verifier.VerifyAsync(CreateGame(library, "Game", new InstalledDepot(4000, 8000)));
        Assert.Equal(GameFileVerificationStatus.NotVerifiable, encrypted.Status);
        Assert.Equal(GameFileVerificationReason.NoManifestAvailable, encrypted.Reason);
        Assert.Equal(
            DepotVerificationProblem.ManifestEncrypted,
            Assert.Single(encrypted.UnverifiedDepots).Problem);

        var invalid = await verifier.VerifyAsync(CreateGame(library, "Game", new InstalledDepot(4001, 8001)));
        Assert.Equal(GameFileVerificationReason.NoManifestAvailable, invalid.Reason);
        Assert.Equal(DepotVerificationProblem.ManifestInvalid, Assert.Single(invalid.UnverifiedDepots).Problem);

        var unsupported = await verifier.VerifyAsync(CreateGame(library, "Game", new InstalledDepot(4002, 8002)));
        Assert.Equal(GameFileVerificationReason.NoManifestAvailable, unsupported.Reason);
        Assert.Equal(DepotVerificationProblem.ManifestUnsupported, Assert.Single(unsupported.UnverifiedDepots).Problem);
    }

    [Fact]
    public async Task VerifyAsync_MissingFolderNoDepotsAndEmptyManifest_ReturnReasons()
    {
        using var temp = new TestDirectory();
        var library = temp.CreateDirectory("Steam");
        var verifier = new GameFileVerifier(NullLogger<GameFileVerifier>.Instance);

        var missingFolder = await verifier.VerifyAsync(
            CreateGame(library, "Missing", new InstalledDepot(100, 200)) with { IsFolderMissing = true });
        Assert.Equal(GameFileVerificationReason.FolderMissing, missingFolder.Reason);

        CreateInstallFolder(library, "Empty");
        var noDepots = await verifier.VerifyAsync(CreateGame(library, "Empty"));
        Assert.Equal(GameFileVerificationReason.NoInstalledDepots, noDepots.Reason);

        WriteManifest(library, 5000, 9000, TestDepotManifestBuilder.Build(
            5000,
            9000,
            [new TestDepotEntry("folder", Flags: DepotManifestFile.DirectoryFlag)]));
        var noFiles = await verifier.VerifyAsync(CreateGame(library, "Empty", new InstalledDepot(5000, 9000)));
        Assert.Equal(GameFileVerificationReason.NoFilesInManifests, noFiles.Reason);
    }

    [Fact]
    public async Task VerifyAsync_ManyIssues_CapsTheReportedListAndKeepsTotalCount()
    {
        using var temp = new TestDirectory();
        var library = temp.CreateDirectory("Steam");
        CreateInstallFolder(library, "Game");
        var entries = Enumerable.Range(0, 60)
            .Select(index => new TestDepotEntry($"missing/file{index}.bin", [1, 2, 3]))
            .ToArray();
        WriteManifest(library, 6000, 10000, TestDepotManifestBuilder.Build(6000, 10000, entries));
        var verifier = new GameFileVerifier(NullLogger<GameFileVerifier>.Instance);

        var result = await verifier.VerifyAsync(CreateGame(library, "Game", new InstalledDepot(6000, 10000)));

        Assert.Equal(GameFileVerificationStatus.IssuesFound, result.Status);
        Assert.Equal(60, result.MissingFiles);
        Assert.Equal(60, result.TotalIssues);
        Assert.Equal(GameFileVerifier.MaxReportedIssues, result.Issues.Count);
    }

    [Fact]
    public async Task VerifyAsync_PreCancelledToken_ThrowsOperationCanceledException()
    {
        using var temp = new TestDirectory();
        var library = temp.CreateDirectory("Steam");
        CreateInstallFolder(library, "Game");
        var verifier = new GameFileVerifier(NullLogger<GameFileVerifier>.Instance);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() => verifier.VerifyAsync(
            CreateGame(library, "Game", new InstalledDepot(1, 2)),
            cancellation.Token));
    }

    private static string CreateInstallFolder(string library, string name)
    {
        var install = Path.Combine(library, "steamapps", "common", name);
        Directory.CreateDirectory(install);
        return install;
    }

    private static void WriteManifest(string library, uint depotId, ulong manifestId, byte[] data)
    {
        var depotCache = Path.Combine(library, "steamapps", "depotcache");
        Directory.CreateDirectory(depotCache);
        File.WriteAllBytes(Path.Combine(depotCache, $"{depotId}_{manifestId}.manifest"), data);
    }

    private static InstalledGame CreateGame(
        string library,
        string name,
        params InstalledDepot[] depots)
    {
        return new InstalledGame(
            440,
            "Test Game",
            library,
            Path.Combine(library, "steamapps", "common", name),
            1024,
            GameStateFlags.FullyInstalled,
            DateTimeOffset.FromUnixTimeSeconds(1_700_000_000))
        {
            InstalledDepots = depots
        };
    }
}
