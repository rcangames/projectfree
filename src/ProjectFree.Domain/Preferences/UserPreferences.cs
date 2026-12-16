using System.Globalization;

namespace ProjectFree.Domain.Preferences;

/// <summary>Supported application themes.</summary>
public enum AppTheme
{
    Dark,
    Light
}

/// <summary>Supported UI languages. Codes use two-letter ISO 639-1 values.</summary>
public static class SupportedLanguages
{
    public const string Turkish = "tr";
    public const string English = "en";

    public static readonly string[] Codes = [Turkish, English];

    public static bool IsSupported(string? code)
    {
        return code is not null
            && Codes.Contains(code, StringComparer.OrdinalIgnoreCase);
    }

    public static string Normalize(string? code)
    {
        return code is not null && IsSupported(code)
            ? code.ToLowerInvariant()
            : DefaultCode();
    }

    /// <summary>Uses Turkish for Turkish systems and English for all other systems.</summary>
    public static string DefaultCode()
    {
        var uiLanguage = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        return string.Equals(uiLanguage, Turkish, StringComparison.OrdinalIgnoreCase)
            ? Turkish
            : English;
    }

    public static CultureInfo ToCulture(string? code)
    {
        return Normalize(code) switch
        {
            Turkish => CultureInfo.GetCultureInfo("tr-TR"),
            _ => CultureInfo.GetCultureInfo("en-US")
        };
    }
}

/// <summary>Local user preferences. This record never contains authentication data.</summary>
public sealed record UserPreferences(
    AppTheme Theme,
    string AccentColorHex,
    string LanguageCode,
    string? LastSteamPath)
{
    public const string DefaultDarkAccent = "#22D3EE";
    public const string DefaultLightAccent = "#0E7490";

    public static UserPreferences Defaults()
    {
        return new UserPreferences(
            AppTheme.Dark,
            DefaultDarkAccent,
            SupportedLanguages.DefaultCode(),
            null);
    }
}
