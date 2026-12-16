using Microsoft.Extensions.Logging;
using ProjectFree.Core.Abstractions.Library;
using ProjectFree.Domain.Library;
using ProjectFree.Domain.Steam;
using ProjectFree.Library.Manifests;

namespace ProjectFree.Library;

/// <summary>
/// Scans steamapps folders for appmanifest_*.acf files. Only accessible library folders are
/// read, broken manifests are skipped with a warning, and duplicate AppIDs are kept once.
/// </summary>
public sealed class GameLibraryService(ILogger<GameLibraryService> logger) : IGameLibraryService
{
    public const int MaxManifestsPerLibrary = 5000;

    private readonly ILogger<GameLibraryService> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public async Task<GameLibraryScanResult> ScanAsync(
        IReadOnlyList<SteamLibrary> libraries,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(libraries);
        cancellationToken.ThrowIfCancellationRequested();

        var games = new Dictionary<uint, InstalledGame>();
        var scannedLibraries = 0;
        var unreadableLibraries = 0;
        var skippedManifests = 0;

        foreach (var library in libraries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!library.IsAccessible)
            {
                continue;
            }

            var steamAppsPath = Path.Combine(library.Path, "steamapps");
            try
            {
                if (!Directory.Exists(steamAppsPath))
                {
                    continue;
                }

                scannedLibraries++;
                var manifestCount = 0;
                foreach (var manifestPath in Directory.EnumerateFiles(
                             steamAppsPath,
                             "appmanifest_*.acf",
                             SearchOption.TopDirectoryOnly))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    manifestCount++;
                    if (manifestCount > MaxManifestsPerLibrary)
                    {
                        skippedManifests++;
                        _logger.LogWarning(
                            "A library contains more than {MaxManifests} manifest files. The remaining files were skipped.",
                            MaxManifestsPerLibrary);
                        break;
                    }

                    if (!AppManifestParser.TryGetAppIdFromFileName(Path.GetFileName(manifestPath), out var appId))
                    {
                        skippedManifests++;
                        _logger.LogWarning("An appmanifest file name did not contain a valid AppID.");
                        continue;
                    }

                    try
                    {
                        var fileInfo = new FileInfo(manifestPath);
                        if (fileInfo.Length > AppManifestParser.MaxManifestBytes)
                        {
                            skippedManifests++;
                            _logger.LogWarning(
                                "An appmanifest file for AppID {AppId} is larger than the allowed size and was skipped.",
                                appId);
                            continue;
                        }

                        var content = await File.ReadAllTextAsync(manifestPath, cancellationToken).ConfigureAwait(false);
                        if (!AppManifestParser.TryParse(content, appId, library.Path, out var game, out var error))
                        {
                            skippedManifests++;
                            _logger.LogWarning(
                                "An appmanifest file for AppID {AppId} was skipped: {Reason}",
                                appId,
                                error);
                            continue;
                        }

                        if (IsInstallFolderMissing(game!))
                        {
                            game = game! with { IsFolderMissing = true };
                            _logger.LogWarning(
                                "The install folder for AppID {AppId} is missing or empty.",
                                appId);
                        }

                        if (!games.TryAdd(appId, game!))
                        {
                            skippedManifests++;
                            _logger.LogDebug("A duplicate manifest entry for AppID {AppId} was skipped.", appId);
                        }
                    }
                    catch (IOException exception)
                    {
                        skippedManifests++;
                        _logger.LogWarning(exception, "An appmanifest file for AppID {AppId} could not be read.", appId);
                    }
                    catch (UnauthorizedAccessException exception)
                    {
                        skippedManifests++;
                        _logger.LogWarning(exception, "Access to an appmanifest file for AppID {AppId} was denied.", appId);
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                unreadableLibraries++;
                _logger.LogWarning(exception, "A Steam library folder could not be scanned.");
            }
        }

        var orderedGames = games.Values
            .OrderBy(game => game.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(game => game.AppId)
            .ToArray();

        _logger.LogInformation(
            "Game library scan finished. Games={GameCount} Libraries={LibraryCount} UnreadableLibraries={UnreadableCount} SkippedManifests={SkippedCount}.",
            orderedGames.Length,
            scannedLibraries,
            unreadableLibraries,
            skippedManifests);

        return new GameLibraryScanResult(
            orderedGames,
            scannedLibraries,
            unreadableLibraries,
            skippedManifests);
    }

    private bool IsInstallFolderMissing(InstalledGame game)
    {
        try
        {
            if (!Directory.Exists(game.InstallDirectory))
            {
                return true;
            }

            using var entries = Directory.EnumerateFileSystemEntries(game.InstallDirectory).GetEnumerator();
            return !entries.MoveNext();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(
                exception,
                "The install folder for AppID {AppId} could not be checked.",
                game.AppId);
            return false;
        }
    }
}
