using System.Globalization;
using ProjectFree.Domain.Library;
using ProjectFree.Steam.Libraries;
using ProjectFree.Steam.Vdf;

namespace ProjectFree.Library.Manifests;

/// <summary>
/// Reads Steam appmanifest_*.acf files as untrusted data. The installer folder name is
/// restricted to one safe path segment so a manifest cannot point outside its library.
/// </summary>
public static class AppManifestParser
{
    public const long MaxManifestBytes = 1024 * 1024;
    public const int MaxNameLength = 256;
    public const int MaxInstallDirectoryLength = 255;
    public const int MaxInstalledDepots = 1000;
    private const string FilePrefix = "appmanifest_";
    private const string FileSuffix = ".acf";
    private const string InvalidInstallDirectoryCharacters = "<>:\"/\\|?*";

    public static bool TryGetAppIdFromFileName(string fileName, out uint appId)
    {
        appId = 0;
        if (string.IsNullOrEmpty(fileName)
            || !fileName.StartsWith(FilePrefix, StringComparison.OrdinalIgnoreCase)
            || !fileName.EndsWith(FileSuffix, StringComparison.OrdinalIgnoreCase)
            || fileName.Length <= FilePrefix.Length + FileSuffix.Length)
        {
            return false;
        }

        var digits = fileName[FilePrefix.Length..^FileSuffix.Length];
        if (!digits.All(char.IsAsciiDigit))
        {
            return false;
        }

        return uint.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out appId) && appId > 0;
    }

    public static bool TryParse(
        string content,
        uint expectedAppId,
        string libraryPath,
        out InstalledGame? game,
        out string? error)
    {
        game = null;
        error = null;

        if (expectedAppId == 0)
        {
            error = "The AppID must be greater than zero.";
            return false;
        }

        if (!SteamPathValidator.TryNormalize(libraryPath, out var normalizedLibrary))
        {
            error = "The library path is not a valid absolute path.";
            return false;
        }

        IReadOnlyList<VdfNode> roots;
        try
        {
            roots = VdfParser.Parse(content);
        }
        catch (VdfParseException exception)
        {
            error = exception.Message;
            return false;
        }

        var appState = roots.FirstOrDefault(node =>
            node.IsObject && string.Equals(node.Key, "AppState", StringComparison.OrdinalIgnoreCase));
        if (appState is null)
        {
            error = "The AppState block is missing.";
            return false;
        }

        var fields = appState.Children!;
        var appIdText = GetValue(fields, "appid");
        if (!string.IsNullOrEmpty(appIdText))
        {
            if (!uint.TryParse(appIdText, NumberStyles.None, CultureInfo.InvariantCulture, out var manifestAppId)
                || manifestAppId != expectedAppId)
            {
                error = "The AppID in the manifest does not match the file name.";
                return false;
            }
        }

        var rawName = GetValue(fields, "name");
        if (string.IsNullOrWhiteSpace(rawName))
        {
            error = "The game name is missing.";
            return false;
        }

        var name = SanitizeName(rawName);
        if (name.Length == 0)
        {
            error = "The game name is empty after removing control characters.";
            return false;
        }

        var rawInstallDirectory = GetValue(fields, "installdir");
        if (!TryValidateInstallDirectory(rawInstallDirectory, out var installDirectory))
        {
            error = "The install folder name is invalid.";
            return false;
        }

        var sizeBytes = ParseSize(GetValue(fields, "SizeOnDisk"));
        var stateFlags = ParseStateFlags(GetValue(fields, "StateFlags"));
        var lastUpdated = ParseUnixTime(GetValue(fields, "LastUpdated"));

        var fullInstallDirectory = Path.Combine(normalizedLibrary, "steamapps", "common", installDirectory);
        game = new InstalledGame(
            expectedAppId,
            name,
            normalizedLibrary,
            fullInstallDirectory,
            sizeBytes,
            stateFlags,
            lastUpdated)
        {
            InstalledDepots = ParseInstalledDepots(fields)
        };
        return true;
    }

    private static IReadOnlyList<InstalledDepot> ParseInstalledDepots(IReadOnlyList<VdfNode> fields)
    {
        var node = fields.FirstOrDefault(field =>
            field.IsObject && string.Equals(field.Key, "InstalledDepots", StringComparison.OrdinalIgnoreCase));
        if (node?.Children is not { } children)
        {
            return [];
        }

        var depots = new List<InstalledDepot>();
        var seen = new HashSet<uint>();
        foreach (var child in children)
        {
            if (depots.Count >= MaxInstalledDepots)
            {
                break;
            }

            if (!child.IsObject
                || !uint.TryParse(child.Key, NumberStyles.None, CultureInfo.InvariantCulture, out var depotId)
                || depotId == 0
                || !seen.Add(depotId))
            {
                continue;
            }

            var manifestText = GetValue(child.Children!, "manifest");
            if (string.IsNullOrWhiteSpace(manifestText)
                || !ulong.TryParse(manifestText.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var manifestId)
                || manifestId == 0)
            {
                continue;
            }

            depots.Add(new InstalledDepot(depotId, manifestId));
        }

        return depots;
    }

    private static string? GetValue(IReadOnlyList<VdfNode> fields, string key)
    {
        return fields.FirstOrDefault(node =>
            !node.IsObject && string.Equals(node.Key, key, StringComparison.OrdinalIgnoreCase))?.Value;
    }

    private static string SanitizeName(string rawName)
    {
        var builder = new System.Text.StringBuilder(Math.Min(rawName.Length, MaxNameLength));
        foreach (var character in rawName)
        {
            if (char.IsControl(character))
            {
                continue;
            }

            builder.Append(character);
            if (builder.Length >= MaxNameLength)
            {
                break;
            }
        }

        return builder.ToString().Trim();
    }

    private static bool TryValidateInstallDirectory(string? rawDirectory, out string installDirectory)
    {
        installDirectory = string.Empty;
        if (string.IsNullOrWhiteSpace(rawDirectory))
        {
            return false;
        }

        var trimmed = rawDirectory.Trim();
        if (trimmed.Length > MaxInstallDirectoryLength)
        {
            return false;
        }

        if (trimmed is "." or "..")
        {
            return false;
        }

        foreach (var character in trimmed)
        {
            if (char.IsControl(character) || InvalidInstallDirectoryCharacters.Contains(character))
            {
                return false;
            }
        }

        installDirectory = trimmed;
        return true;
    }

    private static long ParseSize(string? rawValue)
    {
        if (string.IsNullOrWhiteSpace(rawValue)
            || !ulong.TryParse(rawValue.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var size))
        {
            return 0;
        }

        return size > long.MaxValue ? long.MaxValue : (long)size;
    }

    private static uint ParseStateFlags(string? rawValue)
    {
        if (string.IsNullOrWhiteSpace(rawValue)
            || !uint.TryParse(rawValue.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var flags))
        {
            return 0;
        }

        return flags;
    }

    private static DateTimeOffset? ParseUnixTime(string? rawValue)
    {
        if (string.IsNullOrWhiteSpace(rawValue)
            || !long.TryParse(rawValue.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            || seconds <= 0)
        {
            return null;
        }

        try
        {
            return DateTimeOffset.FromUnixTimeSeconds(seconds);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }
}
