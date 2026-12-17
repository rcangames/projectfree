using System.Globalization;
using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using ProjectFree.Core.Abstractions.Library;
using ProjectFree.Domain.Library;

namespace ProjectFree.Library.Manifests;

/// <summary>
/// Verifies a game's files against the local Steam depot manifest files in
/// &lt;library&gt;/steamapps/depotcache. Verification is read-only: it checks existence, size and
/// SHA-1 and never changes, moves or repairs files. Symlinks, directories, missing manifests
/// and encrypted manifests are reported instead of guessed.
/// </summary>
public sealed class GameFileVerifier(ILogger<GameFileVerifier> logger) : IGameFileVerifier
{
    public const int MaxReportedIssues = 50;

    private readonly ILogger<GameFileVerifier> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public async Task<GameFileVerificationResult> VerifyAsync(
        InstalledGame game,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(game);
        cancellationToken.ThrowIfCancellationRequested();

        if (game.IsFolderMissing || !Directory.Exists(game.InstallDirectory))
        {
            return GameFileVerificationResult.NotVerifiable(GameFileVerificationReason.FolderMissing);
        }

        if (game.InstalledDepots.Count == 0)
        {
            return GameFileVerificationResult.NotVerifiable(GameFileVerificationReason.NoInstalledDepots);
        }

        var depotCachePath = Path.Combine(game.LibraryPath, "steamapps", "depotcache");
        var unverifiedDepots = new List<UnverifiedDepot>();
        var manifests = new List<DepotManifest>();

        foreach (var depot in game.InstalledDepots)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (depot.DepotId == 0 || depot.ManifestId == 0)
            {
                unverifiedDepots.Add(new UnverifiedDepot(depot.DepotId, depot.ManifestId, DepotVerificationProblem.ManifestInvalid));
                continue;
            }

            var manifestFileName = string.Create(
                CultureInfo.InvariantCulture,
                $"{depot.DepotId}_{depot.ManifestId}.manifest");
            var manifestPath = Path.Combine(depotCachePath, manifestFileName);
            if (!File.Exists(manifestPath))
            {
                unverifiedDepots.Add(new UnverifiedDepot(depot.DepotId, depot.ManifestId, DepotVerificationProblem.ManifestMissing));
                continue;
            }

            byte[] data;
            try
            {
                var fileInfo = new FileInfo(manifestPath);
                if (fileInfo.Length > DepotManifestParser.MaxManifestBytes)
                {
                    unverifiedDepots.Add(new UnverifiedDepot(depot.DepotId, depot.ManifestId, DepotVerificationProblem.ManifestInvalid));
                    _logger.LogWarning(
                        "A depot manifest for AppID {AppId} and depot {DepotId} is larger than the allowed size and was skipped.",
                        game.AppId,
                        depot.DepotId);
                    continue;
                }

                data = await ReadBoundedAsync(manifestPath, DepotManifestParser.MaxManifestBytes, cancellationToken).ConfigureAwait(false);
            }
            catch (InvalidDataException)
            {
                unverifiedDepots.Add(new UnverifiedDepot(depot.DepotId, depot.ManifestId, DepotVerificationProblem.ManifestInvalid));
                _logger.LogWarning(
                    "A depot manifest for AppID {AppId} and depot {DepotId} was larger than the allowed size and was skipped.",
                    game.AppId,
                    depot.DepotId);
                continue;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                unverifiedDepots.Add(new UnverifiedDepot(depot.DepotId, depot.ManifestId, DepotVerificationProblem.ManifestUnreadable));
                _logger.LogWarning(
                    exception,
                    "A depot manifest for AppID {AppId} and depot {DepotId} could not be read.",
                    game.AppId,
                    depot.DepotId);
                continue;
            }

            if (!DepotManifestParser.TryParse(
                    data,
                    depot.DepotId,
                    depot.ManifestId,
                    out var manifest,
                    out var parseError,
                    out var detail))
            {
                var problem = parseError == DepotManifestParseError.UnsupportedFormat
                    ? DepotVerificationProblem.ManifestUnsupported
                    : DepotVerificationProblem.ManifestInvalid;
                unverifiedDepots.Add(new UnverifiedDepot(depot.DepotId, depot.ManifestId, problem));
                _logger.LogWarning(
                    "A depot manifest for AppID {AppId} and depot {DepotId} was skipped: {Reason}",
                    game.AppId,
                    depot.DepotId,
                    detail);
                continue;
            }

            if (manifest!.FilenamesEncrypted)
            {
                unverifiedDepots.Add(new UnverifiedDepot(depot.DepotId, depot.ManifestId, DepotVerificationProblem.ManifestEncrypted));
                _logger.LogInformation(
                    "A depot manifest for AppID {AppId} and depot {DepotId} has encrypted file names and cannot be verified without a depot key.",
                    game.AppId,
                    depot.DepotId);
                continue;
            }

            manifests.Add(manifest);
        }

        if (manifests.Count == 0)
        {
            return GameFileVerificationResult.NotVerifiable(
                GameFileVerificationReason.NoManifestAvailable,
                unverifiedDepots);
        }

        string baseDirectory;
        try
        {
            baseDirectory = Path.GetFullPath(game.InstallDirectory);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            _logger.LogWarning(exception, "The install folder for AppID {AppId} is not a valid path.", game.AppId);
            return GameFileVerificationResult.NotVerifiable(GameFileVerificationReason.FolderMissing);
        }

        var baseDirectoryWithSeparator = Path.EndsInDirectorySeparator(baseDirectory)
            ? baseDirectory
            : baseDirectory + Path.DirectorySeparatorChar;

        var verifiedFiles = 0;
        var missingFiles = 0;
        var damagedFiles = 0;
        var skippedEntries = 0;
        var totalIssues = 0;
        var issues = new List<GameFileIssue>();

        foreach (var manifest in manifests)
        {
            foreach (var entry in manifest.Files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (entry.IsDirectory)
                {
                    continue;
                }

                if (entry.IsSymlink)
                {
                    skippedEntries++;
                    continue;
                }

                if (!TryResolvePath(baseDirectory, baseDirectoryWithSeparator, entry.RelativePath, out var fullPath))
                {
                    skippedEntries++;
                    _logger.LogWarning(
                        "A depot manifest for AppID {AppId} and depot {DepotId} contained a path outside the install folder; the entry was skipped.",
                        game.AppId,
                        manifest.DepotId);
                    continue;
                }

                try
                {
                    var fileInfo = new FileInfo(fullPath);
                    if (!fileInfo.Exists)
                    {
                        missingFiles++;
                        totalIssues++;
                        AddIssue(issues, new GameFileIssue(
                            manifest.DepotId,
                            entry.RelativePath,
                            GameFileIssueKind.Missing,
                            entry.SizeBytes,
                            null));
                        continue;
                    }

                    if ((fileInfo.Attributes & FileAttributes.ReparsePoint) != 0)
                    {
                        skippedEntries++;
                        continue;
                    }

                    if (fileInfo.Length != entry.SizeBytes)
                    {
                        damagedFiles++;
                        totalIssues++;
                        AddIssue(issues, new GameFileIssue(
                            manifest.DepotId,
                            entry.RelativePath,
                            GameFileIssueKind.SizeMismatch,
                            entry.SizeBytes,
                            fileInfo.Length));
                        continue;
                    }

                    if (entry.Sha1 is { Length: 20 } expectedHash)
                    {
                        var actualHash = await ComputeSha1Async(fullPath, cancellationToken).ConfigureAwait(false);
                        if (!CryptographicOperations.FixedTimeEquals(actualHash, expectedHash))
                        {
                            damagedFiles++;
                            totalIssues++;
                            AddIssue(issues, new GameFileIssue(
                                manifest.DepotId,
                                entry.RelativePath,
                                GameFileIssueKind.ContentMismatch,
                                entry.SizeBytes,
                                fileInfo.Length));
                            continue;
                        }
                    }

                    verifiedFiles++;
                }
                catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
                {
                    missingFiles++;
                    totalIssues++;
                    AddIssue(issues, new GameFileIssue(
                        manifest.DepotId,
                        entry.RelativePath,
                        GameFileIssueKind.Missing,
                        entry.SizeBytes,
                        null));
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    damagedFiles++;
                    totalIssues++;
                    AddIssue(issues, new GameFileIssue(
                        manifest.DepotId,
                        entry.RelativePath,
                        GameFileIssueKind.Unreadable,
                        entry.SizeBytes,
                        null));
                    _logger.LogWarning(exception, "A game file could not be read during verification. AppId={AppId}", game.AppId);
                }
            }
        }

        var checkedFiles = verifiedFiles + missingFiles + damagedFiles;
        if (checkedFiles == 0)
        {
            return GameFileVerificationResult.NotVerifiable(GameFileVerificationReason.NoFilesInManifests, unverifiedDepots);
        }

        var status = totalIssues > 0
            ? GameFileVerificationStatus.IssuesFound
            : unverifiedDepots.Count > 0
                ? GameFileVerificationStatus.PartiallyVerified
                : GameFileVerificationStatus.Verified;

        _logger.LogInformation(
            "Game file verification finished. AppId={AppId} Status={Status} Verified={VerifiedCount} Missing={MissingCount} Damaged={DamagedCount} Skipped={SkippedCount} UnverifiedDepots={UnverifiedCount}.",
            game.AppId,
            status,
            verifiedFiles,
            missingFiles,
            damagedFiles,
            skippedEntries,
            unverifiedDepots.Count);

        return new GameFileVerificationResult(
            status,
            GameFileVerificationReason.None,
            verifiedFiles,
            missingFiles,
            damagedFiles,
            skippedEntries,
            manifests.Count,
            unverifiedDepots,
            issues,
            totalIssues);
    }

    private static void AddIssue(List<GameFileIssue> issues, GameFileIssue issue)
    {
        if (issues.Count < MaxReportedIssues)
        {
            issues.Add(issue);
        }
    }

    private static bool TryResolvePath(
        string baseDirectory,
        string baseDirectoryWithSeparator,
        string relativePath,
        out string fullPath)
    {
        fullPath = string.Empty;
        try
        {
            var osRelativePath = relativePath.Replace('/', Path.DirectorySeparatorChar);
            var combined = Path.GetFullPath(Path.Combine(baseDirectory, osRelativePath));
            var comparison = OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;
            if (!combined.StartsWith(baseDirectoryWithSeparator, comparison))
            {
                return false;
            }

            fullPath = combined;
            return true;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    private static async Task<byte[]> ReadBoundedAsync(string path, int maxBytes, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 81920,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        using var output = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (output.Length + read > maxBytes)
            {
                throw new InvalidDataException("The file is larger than the allowed size.");
            }

            output.Write(buffer, 0, read);
        }

        return output.ToArray();
    }

    private static async Task<byte[]> ComputeSha1Async(string path, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 81920,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        using var sha1 = SHA1.Create();
        return await sha1.ComputeHashAsync(stream, cancellationToken).ConfigureAwait(false);
    }
}
