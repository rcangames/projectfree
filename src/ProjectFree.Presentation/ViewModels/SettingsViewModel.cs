using System.Collections.ObjectModel;
using Microsoft.Extensions.Logging;
using ProjectFree.Core.Abstractions.Localization;
using ProjectFree.Core.Abstractions.Settings;
using ProjectFree.Core.Services;
using ProjectFree.Domain.Operations;
using ProjectFree.Domain.Preferences;
using ProjectFree.Presentation.Services;

namespace ProjectFree.Presentation.ViewModels;

/// <summary>Applies and persists theme, accent and language choices immediately.</summary>
public sealed class SettingsViewModel : ObservableObject
{
    private readonly IUserPreferencesService _preferences;
    private readonly IThemeService _themeService;
    private readonly ILocalizationService _localization;
    private readonly IOperationLogStore _operations;
    private readonly IAppDataLocation _dataLocation;
    private readonly ILogger<SettingsViewModel> _logger;

    private AppTheme _theme = AppTheme.Dark;
    private string _selectedAccentHex = UserPreferences.DefaultDarkAccent;
    private string _customAccentHex = UserPreferences.DefaultDarkAccent;
    private string _languageCode = SupportedLanguages.Turkish;
    private string? _statusMessageKey;
    private bool _isStatusError;
    private bool _hasCustomAccentError;

    public SettingsViewModel(
        IUserPreferencesService preferences,
        IThemeService themeService,
        ILocalizationService localization,
        IOperationLogStore operations,
        IAppDataLocation dataLocation,
        ILogger<SettingsViewModel> logger)
    {
        _preferences = preferences;
        _themeService = themeService;
        _localization = localization;
        _operations = operations;
        _dataLocation = dataLocation;
        _logger = logger;

        AccentOptions =
        [
            new AccentOption("Settings_Accent_Ocean", "#22D3EE", localization),
            new AccentOption("Settings_Accent_Violet", "#8B5CF6", localization),
            new AccentOption("Settings_Accent_Emerald", "#34D399", localization),
            new AccentOption("Settings_Accent_Amber", "#F59E0B", localization),
            new AccentOption("Settings_Accent_Rose", "#FB7185", localization),
            new AccentOption("Settings_Accent_Azure", "#60A5FA", localization)
        ];
        Languages =
        [
            new LanguageChoice("tr", "Settings_Language_Turkish", localization),
            new LanguageChoice("en", "Settings_Language_English", localization)
        ];

        SetThemeCommand = new AsyncRelayCommand(SetThemeAsync);
        ApplyAccentCommand = new AsyncRelayCommand(ApplyAccentAsync);
        ApplyCustomAccentCommand = new AsyncRelayCommand(ApplyCustomAccentAsync);
        SetLanguageCommand = new AsyncRelayCommand(SetLanguageAsync);

        _localization.LanguageChanged += OnLanguageChanged;
    }

    public ObservableCollection<AccentOption> AccentOptions { get; }

    public IReadOnlyList<LanguageChoice> Languages { get; }

    public AsyncRelayCommand SetThemeCommand { get; }

    public AsyncRelayCommand ApplyAccentCommand { get; }

    public AsyncRelayCommand ApplyCustomAccentCommand { get; }

    public AsyncRelayCommand SetLanguageCommand { get; }

    public bool IsDarkTheme => _theme == AppTheme.Dark;

    public bool IsLightTheme => _theme == AppTheme.Light;

    public string SelectedAccentHex => _selectedAccentHex;

    public string CustomAccentHex
    {
        get => _customAccentHex;
        set
        {
            if (SetProperty(ref _customAccentHex, value))
            {
                SetCustomAccentError(false);
            }
        }
    }

    public bool HasCustomAccentError => _hasCustomAccentError;

    public string CustomAccentError => _hasCustomAccentError ? _localization["Settings_Accent_Invalid"] : string.Empty;

    public bool HasStatusMessage => !string.IsNullOrEmpty(_statusMessageKey);

    public bool IsStatusError => _isStatusError;

    public string StatusMessage => HasStatusMessage ? _localization[_statusMessageKey!] : string.Empty;

    public string DataDirectory => _dataLocation.RootDirectory;

    /// <summary>Called once after the saved preferences were already applied during startup.</summary>
    public void ApplyPreferences(UserPreferences preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);

        _theme = preferences.Theme;
        _languageCode = preferences.LanguageCode;
        _customAccentHex = preferences.AccentColorHex;
        SetSelectedAccent(preferences.AccentColorHex);
        UpdateLanguageSelection();

        OnPropertyChanged(nameof(IsDarkTheme));
        OnPropertyChanged(nameof(IsLightTheme));
        OnPropertyChanged(nameof(CustomAccentHex));
    }

    private async Task SetThemeAsync(object? parameter)
    {
        if (parameter is not string text || !Enum.TryParse<AppTheme>(text, ignoreCase: true, out var theme))
        {
            return;
        }

        var previous = _theme;
        if (previous == theme)
        {
            return;
        }

        _theme = theme;
        RaiseThemeProperties();
        _themeService.Apply(_theme, _selectedAccentHex);

        try
        {
            await _preferences.SaveThemeAsync(theme);
            await TryRecordSettingAsync("theme");
            SetStatus("Settings_Saved", isError: false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError(exception, "The theme preference could not be saved.");
            _theme = previous;
            RaiseThemeProperties();
            _themeService.Apply(_theme, _selectedAccentHex);
            SetStatus("Settings_Save_Failed", isError: true);
        }
    }

    private async Task ApplyCustomAccentAsync(object? parameter)
    {
        if (!UserPreferencesService.IsValidHexColor(CustomAccentHex))
        {
            SetCustomAccentError(true);
            return;
        }

        SetCustomAccentError(false);
        await ApplyAccentValueAsync(CustomAccentHex);
    }

    private async Task ApplyAccentAsync(object? parameter)
    {
        if (parameter is string hex)
        {
            await ApplyAccentValueAsync(hex);
        }
    }

    private async Task ApplyAccentValueAsync(string rawHex)
    {
        if (!UserPreferencesService.IsValidHexColor(rawHex))
        {
            SetCustomAccentError(true);
            return;
        }

        var normalized = NormalizeHex(rawHex);
        SetCustomAccentError(false);
        CustomAccentHex = normalized;

        if (string.Equals(_selectedAccentHex, normalized, StringComparison.OrdinalIgnoreCase))
        {
            SetStatus("Settings_Saved", isError: false);
            return;
        }

        var previous = _selectedAccentHex;
        SetSelectedAccent(normalized);
        _themeService.Apply(_theme, normalized);

        try
        {
            await _preferences.SaveAccentAsync(normalized);
            await TryRecordSettingAsync("accent");
            SetStatus("Settings_Saved", isError: false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError(exception, "The accent preference could not be saved.");
            SetSelectedAccent(previous);
            CustomAccentHex = previous;
            _themeService.Apply(_theme, previous);
            SetStatus("Settings_Save_Failed", isError: true);
        }
    }

    private async Task SetLanguageAsync(object? parameter)
    {
        if (parameter is not string code || !SupportedLanguages.IsSupported(code))
        {
            return;
        }

        var normalized = code.ToLowerInvariant();
        if (string.Equals(_languageCode, normalized, StringComparison.Ordinal))
        {
            return;
        }

        try
        {
            await _preferences.SaveLanguageAsync(normalized);
            _languageCode = normalized;
            _localization.SetLanguage(normalized);
            UpdateLanguageSelection();
            await TryRecordSettingAsync("language");
            SetStatus("Settings_Saved", isError: false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError(exception, "The language preference could not be saved.");
            SetStatus("Settings_Save_Failed", isError: true);
        }
    }

    private async Task TryRecordSettingAsync(string detail)
    {
        try
        {
            await _operations.AddAsync(OperationLevel.Info, OperationEvents.SettingsChanged, detail);
        }
        catch (OperationCanceledException)
        {
            // A cancelled history write must not undo a saved preference.
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "The settings change could not be written to the operation history.");
        }
    }

    private void SetSelectedAccent(string hex)
    {
        foreach (var option in AccentOptions)
        {
            option.IsSelected = string.Equals(option.Hex, hex, StringComparison.OrdinalIgnoreCase);
        }

        _selectedAccentHex = hex;
        OnPropertyChanged(nameof(SelectedAccentHex));
    }

    private void UpdateLanguageSelection()
    {
        foreach (var language in Languages)
        {
            language.IsSelected = string.Equals(language.Code, _languageCode, StringComparison.OrdinalIgnoreCase);
        }
    }

    private void RaiseThemeProperties()
    {
        OnPropertyChanged(nameof(IsDarkTheme));
        OnPropertyChanged(nameof(IsLightTheme));
    }

    private void SetCustomAccentError(bool hasError)
    {
        if (_hasCustomAccentError == hasError)
        {
            return;
        }

        _hasCustomAccentError = hasError;
        OnPropertyChanged(nameof(HasCustomAccentError));
        OnPropertyChanged(nameof(CustomAccentError));
    }

    private void SetStatus(string key, bool isError)
    {
        _statusMessageKey = key;
        _isStatusError = isError;
        OnPropertyChanged(nameof(HasStatusMessage));
        OnPropertyChanged(nameof(IsStatusError));
        OnPropertyChanged(nameof(StatusMessage));
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        foreach (var option in AccentOptions)
        {
            option.RefreshLocalization();
        }

        foreach (var language in Languages)
        {
            language.RefreshLocalization();
        }

        OnPropertyChanged(nameof(CustomAccentError));
        OnPropertyChanged(nameof(StatusMessage));
    }

    private static string NormalizeHex(string value)
    {
        return $"#{value.Trim().TrimStart('#').ToUpperInvariant()}";
    }
}

/// <summary>Preset accent swatch.</summary>
public sealed class AccentOption : ObservableObject
{
    private readonly ILocalizationService _localization;
    private bool _isSelected;

    public AccentOption(string nameKey, string hex, ILocalizationService localization)
    {
        NameKey = nameKey;
        Hex = hex;
        _localization = localization;
    }

    public string NameKey { get; }

    public string Hex { get; }

    public string Name => _localization[NameKey];

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(Name));
    }
}

/// <summary>Language choice chip. Language names are shown in their own language.</summary>
public sealed class LanguageChoice : ObservableObject
{
    private readonly ILocalizationService _localization;
    private bool _isSelected;

    public LanguageChoice(string code, string labelKey, ILocalizationService localization)
    {
        Code = code;
        LabelKey = labelKey;
        _localization = localization;
    }

    public string Code { get; }

    public string LabelKey { get; }

    public string Label => _localization[LabelKey];

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(Label));
    }
}
