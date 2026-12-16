using System.ComponentModel;
using System.Globalization;

namespace ProjectFree.Core.Abstractions.Localization;

/// <summary>
/// Resource-based localization. Bindings to the indexer refresh when the language changes,
/// so the UI does not need a restart.
/// </summary>
public interface ILocalizationService : INotifyPropertyChanged
{
    CultureInfo CurrentCulture { get; }

    IReadOnlyList<string> SupportedLanguageCodes { get; }

    /// <summary>Returns the localized resource for a key, or the key itself when it is missing.</summary>
    string this[string key] { get; }

    /// <summary>Returns a formatted localized resource.</summary>
    string Format(string key, params object[] args);

    /// <summary>Switches the UI language immediately. Unsupported codes throw <see cref="ArgumentException"/>.</summary>
    void SetLanguage(string languageCode);

    event EventHandler? LanguageChanged;
}
