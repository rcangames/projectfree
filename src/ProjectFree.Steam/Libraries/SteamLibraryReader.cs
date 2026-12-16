using Microsoft.Extensions.Logging;
using ProjectFree.Core.Abstractions.Steam;
using ProjectFree.Domain.Steam;
using ProjectFree.Steam.Vdf;

namespace ProjectFree.Steam.Libraries;

/// <summary>
/// Reads libraryfolders.vdf, validates every folder path and checks whether each
/// steamapps directory is accessible. The installation folder is always included.
/// </summary>
public sealed class SteamLibraryReader(ILogger<SteamLibraryReader> logger) : ISteamLibraryReader
{
    private const int MaxVdfBytes = 1024 * 1024;

    private readonly ILogger<SteamLibraryReader> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public async Task<IReadOnlyList<SteamLibrary>> ReadLibrariesAsync(
        string installPath,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(installPath);
        cancellationToken.ThrowIfCancellationRequested();

        var fullInstallPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(installPath));
        var entries = new List<LibraryFolderEntry>();

        AddEntry(new LibraryFolderEntry(fullInstallPath, 0));

        var vdfPath = Path.Combine(fullInstallPath, "steamapps", "libraryfolders.vdf");
        if (File.Exists(vdfPath))
        {
            var fileInfo = new FileInfo(vdfPath);
            if (fileInfo.Length > MaxVdfBytes)
            {
                _logger.LogWarning("libraryfolders.vdf is larger than the allowed size and was skipped.");
            }
            else
            {
                try
                {
                    var content = await File.ReadAllTextAsync(vdfPath, cancellationToken).ConfigureAwait(false);
                    foreach (var parsedEntry in LibraryFoldersParser.Parse(content))
                    {
                        AddEntry(parsedEntry);
                    }
                }
                catch (VdfParseException exception)
                {
                    _logger.LogWarning(
                        exception,
                        "libraryfolders.vdf could not be parsed. Only the installation folder will be checked.");
                }
                catch (IOException exception)
                {
                    _logger.LogWarning(exception, "libraryfolders.vdf could not be read.");
                }
                catch (UnauthorizedAccessException exception)
                {
                    _logger.LogWarning(exception, "Access to libraryfolders.vdf was denied.");
                }
            }
        }

        var libraries = new List<SteamLibrary>(entries.Count);
        foreach (var entry in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var steamAppsPath = Path.Combine(entry.Path, "steamapps");
            var isAccessible = Directory.Exists(steamAppsPath);
            libraries.Add(new SteamLibrary(entry.Path, isAccessible, entry.ListedAppCount));
        }

        return libraries;

        void AddEntry(LibraryFolderEntry entry)
        {
            var key = SteamPathValidator.GetComparisonKey(entry.Path);
            var existingIndex = entries.FindIndex(existing =>
                string.Equals(SteamPathValidator.GetComparisonKey(existing.Path), key, StringComparison.Ordinal));

            if (existingIndex >= 0)
            {
                if (entries[existingIndex].ListedAppCount == 0 && entry.ListedAppCount > 0)
                {
                    entries[existingIndex] = entries[existingIndex] with { ListedAppCount = entry.ListedAppCount };
                }

                return;
            }

            if (entries.Count < LibraryFoldersParser.MaxLibraries)
            {
                entries.Add(entry);
            }
        }
    }
}
