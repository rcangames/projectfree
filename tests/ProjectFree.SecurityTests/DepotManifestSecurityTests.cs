using Microsoft.Extensions.Logging.Abstractions;
using ProjectFree.Domain.Library;
using ProjectFree.Library.Manifests;
using ProjectFree.TestSupport;

namespace ProjectFree.SecurityTests;

/// <summary>Depot manifest files are untrusted input. Their paths and sizes must stay bounded.</summary>
public sealed class DepotManifestSecurityTests
{
    [Theory]
    [InlineData("../outside.txt")]
    [InlineData("a/../../outside.txt")]
    [InlineData("..\\outside.txt")]
    [InlineData("C:\\Windows\\win.ini")]
    [InlineData("/etc/passwd")]
    [InlineData("data/file.txt:stream")]
    [InlineData("folder/\0file.txt")]
    public void DepotManifestParser_RejectsPathTraversalAndAbsolutePaths(string path)
    {
        var data = TestDepotManifestBuilder.Build(
            100,
            200,
            [new TestDepotEntry(path, "content"u8.ToArray())]);

        var parsed = DepotManifestParser.TryParse(data, 100, 200, out var manifest, out var error, out _);

        Assert.False(parsed);
        Assert.Null(manifest);
        Assert.Equal(DepotManifestParseError.InvalidFormat, error);
    }

    [Fact]
    public async Task GameFileVerifier_TraversalManifest_DoesNotReadFileOutsideInstallFolder()
    {
        using var temp = new TestDirectory();
        var library = System.IO.Path.Combine(temp.Path, "Steam");
        var install = System.IO.Path.Combine(library, "steamapps", "common", "Game");
        Directory.CreateDirectory(install);
        var outside = System.IO.Path.Combine(temp.Path, "outside.txt");
        await File.WriteAllTextAsync(outside, "secret");
        var depotCache = System.IO.Path.Combine(library, "steamapps", "depotcache");
        Directory.CreateDirectory(depotCache);
        var manifest = TestDepotManifestBuilder.Build(
            100,
            200,
            [new TestDepotEntry("../outside.txt", "secret"u8.ToArray())]);
        await File.WriteAllBytesAsync(Path.Combine(depotCache, "100_200.manifest"), manifest);
        var verifier = new GameFileVerifier(NullLogger<GameFileVerifier>.Instance);
        var game = new InstalledGame(
            1,
            "Game",
            Path.GetFullPath(library),
            Path.GetFullPath(install),
            1,
            GameStateFlags.FullyInstalled,
            null)
        {
            InstalledDepots = [new InstalledDepot(100, 200)]
        };

        var result = await verifier.VerifyAsync(game);

        Assert.Equal(GameFileVerificationStatus.NotVerifiable, result.Status);
        Assert.Equal(GameFileVerificationReason.NoManifestAvailable, result.Reason);
        Assert.Equal(DepotVerificationProblem.ManifestInvalid, Assert.Single(result.UnverifiedDepots).Problem);
        Assert.Equal("secret", await File.ReadAllTextAsync(outside));
    }

    [Fact]
    public async Task GameFileVerifier_OversizedManifestFile_IsRejectedWithoutReadingIt()
    {
        using var temp = new TestDirectory();
        var library = System.IO.Path.Combine(temp.Path, "Steam");
        var install = System.IO.Path.Combine(library, "steamapps", "common", "Game");
        Directory.CreateDirectory(install);
        var depotCache = System.IO.Path.Combine(library, "steamapps", "depotcache");
        Directory.CreateDirectory(depotCache);
        var manifestPath = System.IO.Path.Combine(depotCache, "100_200.manifest");
        using (var stream = File.Create(manifestPath))
        {
            stream.SetLength(DepotManifestParser.MaxManifestBytes + 1);
        }

        var verifier = new GameFileVerifier(NullLogger<GameFileVerifier>.Instance);
        var game = new InstalledGame(
            1,
            "Game",
            Path.GetFullPath(library),
            Path.GetFullPath(install),
            1,
            GameStateFlags.FullyInstalled,
            null)
        {
            InstalledDepots = [new InstalledDepot(100, 200)]
        };

        var result = await verifier.VerifyAsync(game);

        Assert.Equal(GameFileVerificationStatus.NotVerifiable, result.Status);
        Assert.Equal(DepotVerificationProblem.ManifestInvalid, Assert.Single(result.UnverifiedDepots).Problem);
    }

    [Fact]
    public void DepotManifestParser_RejectsZipWithMultipleEntriesAndMalformedZip()
    {
        var inner = TestDepotManifestBuilder.Build(
            100,
            200,
            [new TestDepotEntry("file.txt", "content"u8.ToArray())]);
        using var output = new MemoryStream();
        using (var archive = new System.IO.Compression.ZipArchive(
                   output,
                   System.IO.Compression.ZipArchiveMode.Create,
                   leaveOpen: true))
        {
            foreach (var name in new[] { "a", "b" })
            {
                var entry = archive.CreateEntry(name);
                using var stream = entry.Open();
                stream.Write(inner);
            }
        }

        Assert.False(DepotManifestParser.TryParse(output.ToArray(), 100, 200, out _, out _, out _));
        Assert.False(DepotManifestParser.TryParse([0x50, 0x4B, 0x03, 0x04, 0x00], 100, 200, out _, out _, out _));
    }

    [Fact]
    public void DepotManifestParser_RejectsEncryptedPayloadPathsInsteadOfFollowingThem()
    {
        var data = TestDepotManifestBuilder.Build(
            100,
            200,
            [new TestDepotEntry("..\\..\\outside.txt", "content"u8.ToArray())],
            encrypted: true);

        var parsed = DepotManifestParser.TryParse(data, 100, 200, out var manifest, out _, out var detail);

        Assert.True(parsed, detail);
        Assert.True(manifest!.FilenamesEncrypted);
        Assert.Empty(manifest.Files);
    }

    [Fact]
    public void DepotManifestParser_RejectsDuplicatePathsWithDifferentCase()
    {
        var data = TestDepotManifestBuilder.Build(
            100,
            200,
            [
                new TestDepotEntry("Data/File.bin", "a"u8.ToArray()),
                new TestDepotEntry("data/file.bin", "b"u8.ToArray())
            ]);

        Assert.False(DepotManifestParser.TryParse(data, 100, 200, out _, out var error, out _));
        Assert.Equal(DepotManifestParseError.InvalidFormat, error);
    }
}
