using System.Text;

namespace ProjectFree.Steam.Libraries;

/// <summary>
/// Validates Steam library paths read from files. Only absolute paths are accepted and
/// parent-directory segments ("..") are rejected to block path traversal.
/// </summary>
public static class SteamPathValidator
{
    public const int MaxPathLength = 1024;

    public static bool TryNormalize(string? rawPath, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(rawPath))
        {
            return false;
        }

        var path = rawPath.Trim();
        if (path.Length > MaxPathLength)
        {
            return false;
        }

        foreach (var character in path)
        {
            if (character == '\0' || char.IsControl(character))
            {
                return false;
            }
        }

        if (!IsAbsolute(path))
        {
            return false;
        }

        var useBackslash = IsWindowsStyle(path);
        var separator = useBackslash ? '\\' : '/';
        var segments = path.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);
        if (segments.Any(segment => segment == ".."))
        {
            return false;
        }

        var meaningfulSegments = segments.Where(segment => segment != ".").ToArray();
        if (meaningfulSegments.Length == 0)
        {
            return false;
        }

        var builder = new StringBuilder(path.Length);
        if (IsUnc(path))
        {
            if (meaningfulSegments.Length < 2)
            {
                return false;
            }

            builder.Append(@"\\");
            builder.Append(string.Join('\\', meaningfulSegments));
            normalized = builder.ToString();
            return true;
        }

        if (IsWindowsDrive(path))
        {
            builder.Append(char.ToUpperInvariant(path[0]));
            builder.Append(':');
            builder.Append('\\');
            builder.Append(string.Join('\\', meaningfulSegments.Skip(1)));
            normalized = builder.ToString();
            return true;
        }

        builder.Append('/');
        builder.Append(string.Join(separator, meaningfulSegments));
        normalized = builder.ToString();
        return true;
    }

    /// <summary>Comparison key used to remove duplicates. Windows paths are case-insensitive.</summary>
    public static string GetComparisonKey(string normalizedPath)
    {
        return IsWindowsStyle(normalizedPath)
            ? normalizedPath.ToUpperInvariant()
            : normalizedPath;
    }

    private static bool IsAbsolute(string path)
    {
        return IsWindowsDrive(path) || IsUnc(path) || (path[0] == '/' && !path.StartsWith("//", StringComparison.Ordinal));
    }

    private static bool IsWindowsDrive(string path)
    {
        return path.Length >= 3
            && char.IsAsciiLetter(path[0])
            && path[1] == ':'
            && path[2] is '\\' or '/';
    }

    private static bool IsUnc(string path)
    {
        return path.Length >= 3
            && path[0] == '\\'
            && path[1] == '\\'
            && !char.IsWhiteSpace(path[2]);
    }

    private static bool IsWindowsStyle(string path)
    {
        return IsWindowsDrive(path) || IsUnc(path);
    }
}
