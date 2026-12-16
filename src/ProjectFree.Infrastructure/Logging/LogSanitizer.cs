using System.Text.RegularExpressions;

namespace ProjectFree.Infrastructure.Logging;

/// <summary>
/// Removes credentials, personal identifiers and user-folder names from text before it is
/// written to disk. It is a defence-in-depth filter, not a replacement for not logging secrets.
/// </summary>
public static partial class LogSanitizer
{
    public const string RedactedMarker = "[REDACTED]";

    public static string Sanitize(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var result = BearerPattern().Replace(text, $"$1 {RedactedMarker}");
        result = SecretPairPattern().Replace(result, $"$1$2{RedactedMarker}");
        result = WindowsUserFolderPattern().Replace(result, "$1[user]");
        result = UnixUserFolderPattern().Replace(result, "$1[user]");
        result = SteamIdPattern().Replace(result, "[steamid]");
        result = EmailPattern().Replace(result, "[email]");
        return result;
    }

    [GeneratedRegex(@"(?i)\b(Bearer)\s+[A-Za-z0-9._~+/=-]+", RegexOptions.CultureInvariant)]
    private static partial Regex BearerPattern();

    [GeneratedRegex(
        @"(?i)\b(password|passwd|pwd|token|access_token|refresh_token|client_secret|api_key|secret|authorization|cookie|set-cookie|sessionid|steamloginsecure|steamrememberlogin|webapi_token)\b([""']?\s*[:=]\s*)([""'][^""']*[""']|[^\s,;}\]]+)",
        RegexOptions.CultureInvariant)]
    private static partial Regex SecretPairPattern();

    [GeneratedRegex(@"(?i)([A-Za-z]:\\Users\\)([^\\\s""']+)", RegexOptions.CultureInvariant)]
    private static partial Regex WindowsUserFolderPattern();

    [GeneratedRegex(@"(?i)(/(?:home|Users)/)([^/\s""']+)", RegexOptions.CultureInvariant)]
    private static partial Regex UnixUserFolderPattern();

    [GeneratedRegex(@"\b7656119\d{10}\b", RegexOptions.CultureInvariant)]
    private static partial Regex SteamIdPattern();

    [GeneratedRegex(@"\b[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}\b", RegexOptions.CultureInvariant)]
    private static partial Regex EmailPattern();
}
