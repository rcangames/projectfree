using System.ComponentModel;
using System.Globalization;
using System.Resources;
using ProjectFree.Core.Abstractions.Localization;
using ProjectFree.Domain.Preferences;

namespace ProjectFree.Core.Localization;

/// <summary>
/// Loads localized strings from embedded .resx resources and raises indexer change
/// notifications so WPF bindings update without an application restart.
/// </summary>
public sealed class LocalizationService : ILocalizationService
{
    private const string ResourceBaseName = "ProjectFree.Core.Resources.Strings";

    /// <summary>
    /// Instance used by XAML markup extensions. The application replaces it during startup
    /// with the dependency-injection singleton.
    /// </summary>
    public static LocalizationService Current { get; set; } = new();

    private readonly ResourceManager _resourceManager;
    private CultureInfo _culture;

    public LocalizationService()
    {
        _resourceManager = new ResourceManager(ResourceBaseName, typeof(LocalizationService).Assembly);
        _culture = SupportedLanguages.ToCulture(SupportedLanguages.DefaultCode());
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public event EventHandler? LanguageChanged;

    public CultureInfo CurrentCulture => _culture;

    public IReadOnlyList<string> SupportedLanguageCodes => SupportedLanguages.Codes;

    public string this[string key] => GetString(key);

    public string GetString(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return string.Empty;
        }

        return _resourceManager.GetString(key, _culture) ?? key;
    }

    public string Format(string key, params object[] args)
    {
        return string.Format(_culture, GetString(key), args);
    }

    public void SetLanguage(string languageCode)
    {
        if (!SupportedLanguages.IsSupported(languageCode))
        {
            throw new ArgumentException($"Unsupported language code '{languageCode}'.", nameof(languageCode));
        }

        var normalized = languageCode.ToLowerInvariant();
        var culture = SupportedLanguages.ToCulture(normalized);
        if (string.Equals(_culture.Name, culture.Name, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _culture = culture;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item"));
        LanguageChanged?.Invoke(this, EventArgs.Empty);
    }
}
