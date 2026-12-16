using System.Text.RegularExpressions;
using ProjectFree.Core.Abstractions.Settings;
using ProjectFree.Domain.Preferences;

namespace ProjectFree.Core.Services;

/// <summary>
/// Loads and saves validated user preferences through <see cref="ISettingsStore"/>.
/// Invalid or missing stored values fall back to safe defaults.
/// </summary>
public sealed partial class UserPreferencesService(ISettingsStore store) : IUserPreferencesService
{
    public const string ThemeKey = "ui.theme";
    public const string AccentKey = "ui.accent";
    public const string LanguageKey = "ui.language";
    public const string LastSteamPathKey = "steam.last_path";

    private readonly ISettingsStore _store = store ?? throw new ArgumentNullException(nameof(store));

    public async Task<UserPreferences> LoadAsync(CancellationToken cancellationToken = default)
    {
        var defaults = UserPreferences.Defaults();

        var themeText = await _store.GetAsync(ThemeKey, cancellationToken).ConfigureAwait(false);
        var theme = Enum.TryParse<AppTheme>(themeText, ignoreCase: true, out var parsedTheme)
            ? parsedTheme
            : defaults.Theme;

        var accentText = await _store.GetAsync(AccentKey, cancellationToken).ConfigureAwait(false);
        var accent = IsValidHexColor(accentText) ? NormalizeHex(accentText!) : defaults.AccentColorHex;

        var languageText = await _store.GetAsync(LanguageKey, cancellationToken).ConfigureAwait(false);
        var language = SupportedLanguages.IsSupported(languageText)
            ? languageText!.ToLowerInvariant()
            : defaults.LanguageCode;

        var steamPathText = await _store.GetAsync(LastSteamPathKey, cancellationToken).ConfigureAwait(false);
        var steamPath = NormalizeOptionalPath(steamPathText);

        return new UserPreferences(theme, accent, language, steamPath);
    }

    public Task SaveThemeAsync(AppTheme theme, CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(theme))
        {
            throw new ArgumentOutOfRangeException(nameof(theme));
        }

        return _store.SetAsync(ThemeKey, theme.ToString().ToLowerInvariant(), cancellationToken);
    }

    public Task SaveAccentAsync(string accentColorHex, CancellationToken cancellationToken = default)
    {
        if (!IsValidHexColor(accentColorHex))
        {
            throw new ArgumentException("Accent color must be a #RRGGBB value.", nameof(accentColorHex));
        }

        return _store.SetAsync(AccentKey, NormalizeHex(accentColorHex), cancellationToken);
    }

    public Task SaveLanguageAsync(string languageCode, CancellationToken cancellationToken = default)
    {
        if (!SupportedLanguages.IsSupported(languageCode))
        {
            throw new ArgumentException("Unsupported language code.", nameof(languageCode));
        }

        return _store.SetAsync(LanguageKey, languageCode.ToLowerInvariant(), cancellationToken);
    }

    public Task SaveLastSteamPathAsync(string? installPath, CancellationToken cancellationToken = default)
    {
        var normalized = NormalizeOptionalPath(installPath)
            ?? throw new ArgumentException("Steam path must be an absolute path.", nameof(installPath));

        return _store.SetAsync(LastSteamPathKey, normalized, cancellationToken);
    }

    public static bool IsValidHexColor(string? value)
    {
        return value is not null && HexColorPattern().IsMatch(value);
    }

    private static string NormalizeHex(string value)
    {
        return $"#{value.Trim().TrimStart('#').ToUpperInvariant()}";
    }

    private static string? NormalizeOptionalPath(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        if (trimmed.Contains('\0'))
        {
            return null;
        }

        if (!Path.IsPathFullyQualified(trimmed) || trimmed.Contains("..", StringComparison.Ordinal))
        {
            return null;
        }

        return Path.TrimEndingDirectorySeparator(trimmed);
    }

    [GeneratedRegex("^#?[0-9A-Fa-f]{6}$", RegexOptions.CultureInvariant)]
    private static partial Regex HexColorPattern();
}
