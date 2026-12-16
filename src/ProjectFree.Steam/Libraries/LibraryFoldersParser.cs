using ProjectFree.Steam.Vdf;

namespace ProjectFree.Steam.Libraries;

/// <summary>A validated library folder path and the app count listed beside it in the VDF file.</summary>
public sealed record LibraryFolderEntry(string Path, int ListedAppCount);

/// <summary>
/// Extracts library folders from Steam's steamapps/libraryfolders.vdf.
/// Both the current object format and the legacy "index" "path" format are supported.
/// </summary>
public static class LibraryFoldersParser
{
    public const int MaxLibraries = 128;

    public static IReadOnlyList<LibraryFolderEntry> Parse(string vdfContent)
    {
        ArgumentNullException.ThrowIfNull(vdfContent);

        var roots = VdfParser.Parse(vdfContent);
        var libraryFolders = roots.FirstOrDefault(node =>
            node.IsObject && string.Equals(node.Key, "libraryfolders", StringComparison.OrdinalIgnoreCase));

        if (libraryFolders?.Children is null)
        {
            return [];
        }

        var entries = new List<LibraryFolderEntry>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var child in libraryFolders.Children)
        {
            var (rawPath, appCount) = ReadEntry(child);
            if (!SteamPathValidator.TryNormalize(rawPath, out var normalizedPath))
            {
                continue;
            }

            if (!seen.Add(SteamPathValidator.GetComparisonKey(normalizedPath)))
            {
                continue;
            }

            entries.Add(new LibraryFolderEntry(normalizedPath, appCount));
            if (entries.Count >= MaxLibraries)
            {
                break;
            }
        }

        return entries;
    }

    private static (string? Path, int AppCount) ReadEntry(VdfNode node)
    {
        if (!node.IsObject || node.Children is null)
        {
            // Legacy format: "1" "D:\\SteamLibrary"
            return (node.Value, 0);
        }

        string? path = null;
        var appCount = 0;

        foreach (var child in node.Children)
        {
            if (string.Equals(child.Key, "path", StringComparison.OrdinalIgnoreCase) && !child.IsObject)
            {
                path = child.Value;
            }
            else if (string.Equals(child.Key, "apps", StringComparison.OrdinalIgnoreCase) && child.Children is not null)
            {
                appCount = child.Children.Count;
            }
        }

        return (path, appCount);
    }
}
