using System.Collections.ObjectModel;
using ProjectFree.Core.Abstractions.Localization;
using ProjectFree.Domain.Preferences;

namespace ProjectFree.Presentation.ViewModels;

/// <summary>Shell view model: owns navigation and the current page.</summary>
public sealed class MainViewModel : ObservableObject
{
    private readonly ILocalizationService _localization;
    private readonly DashboardViewModel _dashboard;
    private readonly SteamStatusViewModel _steam;
    private readonly LibraryViewModel _library;
    private readonly StoreSearchViewModel _storeSearch;
    private readonly SettingsViewModel _settings;
    private readonly Dictionary<string, PlaceholderViewModel> _placeholders = new(StringComparer.Ordinal);
    private NavigationItem _selectedItem;
    private object _currentPage;

    public MainViewModel(
        DashboardViewModel dashboard,
        SteamStatusViewModel steam,
        LibraryViewModel library,
        StoreSearchViewModel storeSearch,
        SettingsViewModel settings,
        ILocalizationService localization)
    {
        _dashboard = dashboard;
        _steam = steam;
        _library = library;
        _storeSearch = storeSearch;
        _settings = settings;
        _localization = localization;
        About = new AboutViewModel();

        var dashboardItem = new NavigationItem("dashboard", "Shell_Nav_Dashboard", "Page_Dashboard_Title", "Page_Dashboard_Subtitle", "\uE80F", false, localization);
        var steamItem = new NavigationItem("steam", "Shell_Nav_Steam", "Page_Steam_Title", "Page_Steam_Subtitle", "\uE7FC", false, localization);
        var searchItem = new NavigationItem("search", "Shell_Nav_Search", "Page_Search_Title", "Page_Search_Subtitle", "\uE721", false, localization);
        var libraryItem = new NavigationItem("library", "Shell_Nav_Library", "Page_Library_Title", "Page_Library_Subtitle", "\uE8F1", false, localization);
        var downloadsItem = new NavigationItem("downloads", "Shell_Nav_Downloads", "Page_Downloads_Title", "Page_Downloads_Subtitle", "\uE896", true, localization);
        var backupsItem = new NavigationItem("backups", "Shell_Nav_Backups", "Page_Backups_Title", "Page_Backups_Subtitle", "\uE74E", true, localization);
        var settingsItem = new NavigationItem("settings", "Shell_Nav_Settings", "Page_Settings_Title", "Page_Settings_Subtitle", "\uE713", false, localization);
        var logsItem = new NavigationItem("logs", "Shell_Nav_Logs", "Page_Logs_Title", "Page_Logs_Subtitle", "\uE7C3", true, localization);

        NavigationGroups =
        [
            new NavigationGroup("Shell_Nav_Section_Overview", localization, [dashboardItem]),
            new NavigationGroup("Shell_Nav_Section_Steam", localization, [steamItem, searchItem, libraryItem, downloadsItem, backupsItem]),
            new NavigationGroup("Shell_Nav_Section_System", localization, [settingsItem, logsItem, new NavigationItem("about", "Shell_Nav_About", "Page_About_Title", "Page_About_Subtitle", "\uE946", false, localization)])
        ];

        SelectCommand = new RelayCommand(Select);
        _selectedItem = dashboardItem;
        _selectedItem.IsSelected = true;
        _currentPage = _dashboard;

        _localization.LanguageChanged += (_, _) => RefreshLocalization();
    }

    public ObservableCollection<NavigationGroup> NavigationGroups { get; }

    public RelayCommand SelectCommand { get; }

    public DashboardViewModel Dashboard => _dashboard;

    public SteamStatusViewModel Steam => _steam;

    public LibraryViewModel Library => _library;

    public StoreSearchViewModel StoreSearch => _storeSearch;

    public SettingsViewModel Settings => _settings;

    public AboutViewModel About { get; }

    public object CurrentPage
    {
        get => _currentPage;
        private set => SetProperty(ref _currentPage, value);
    }

    public string PageTitle => _localization[_selectedItem.PageTitleKey];

    public string PageSubtitle => _localization[_selectedItem.PageSubtitleKey];

    /// <summary>Applies loaded preferences to the settings page and starts Steam detection.</summary>
    public async Task InitializeAsync(UserPreferences preferences)
    {
        _settings.ApplyPreferences(preferences);
        await _dashboard.InitializeAsync();
        await _library.InitializeAsync();
    }

    private void Select(object? parameter)
    {
        if (parameter is not NavigationItem item)
        {
            return;
        }

        foreach (var navigationItem in NavigationGroups.SelectMany(group => group.Items))
        {
            navigationItem.IsSelected = ReferenceEquals(navigationItem, item);
        }

        _selectedItem = item;
        CurrentPage = ResolvePage(item.Key);
        OnPropertyChanged(nameof(PageTitle));
        OnPropertyChanged(nameof(PageSubtitle));
    }

    private object ResolvePage(string key)
    {
        return key switch
        {
            "dashboard" => _dashboard,
            "steam" => _steam,
            "search" => _storeSearch,
            "library" => _library,
            "settings" => _settings,
            "about" => About,
            _ => (object?)GetOrCreatePlaceholder(key) ?? _dashboard
        };
    }

    private PlaceholderViewModel? GetOrCreatePlaceholder(string key)
    {
        if (_placeholders.TryGetValue(key, out var existing))
        {
            return existing;
        }

        var created = PlaceholderViewModel.CreateFor(key, _localization);
        if (created is not null)
        {
            _placeholders[key] = created;
        }

        return created;
    }

    private void RefreshLocalization()
    {
        foreach (var group in NavigationGroups)
        {
            group.RefreshLocalization();
        }

        OnPropertyChanged(nameof(PageTitle));
        OnPropertyChanged(nameof(PageSubtitle));
    }
}
