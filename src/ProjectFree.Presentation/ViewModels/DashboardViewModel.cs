using System.Collections.ObjectModel;
using Microsoft.Extensions.Logging;
using ProjectFree.Core.Abstractions.Localization;
using ProjectFree.Core.Abstractions.Settings;
using ProjectFree.Domain.Operations;

namespace ProjectFree.Presentation.ViewModels;

/// <summary>Dashboard data: shared Steam state, recent operations and an honest roadmap.</summary>
public sealed class DashboardViewModel : ObservableObject
{
    private readonly IOperationLogStore _operations;
    private readonly ILocalizationService _localization;
    private readonly ILogger<DashboardViewModel> _logger;
    private IReadOnlyList<OperationRecord> _records = [];
    private bool _initializing;

    public DashboardViewModel(
        SteamStatusViewModel steam,
        IOperationLogStore operations,
        ILocalizationService localization,
        ILogger<DashboardViewModel> logger)
    {
        Steam = steam;
        _operations = operations;
        _localization = localization;
        _logger = logger;

        Modules =
        [
            new RoadmapModuleViewModel("Module_SteamDetection_Title", "Module_SteamDetection_Desc", "Module_SteamDetection_Status", true, localization),
            new RoadmapModuleViewModel("Module_Core_Title", "Module_Core_Desc", "Module_Core_Status", true, localization),
            new RoadmapModuleViewModel("Module_Search_Title", "Module_Search_Desc", "Module_Search_Status", false, localization),
            new RoadmapModuleViewModel("Module_Library_Title", "Module_Library_Desc", "Module_Library_Status", false, localization),
            new RoadmapModuleViewModel("Module_Downloads_Title", "Module_Downloads_Desc", "Module_Downloads_Status", false, localization),
            new RoadmapModuleViewModel("Module_Backups_Title", "Module_Backups_Desc", "Module_Backups_Status", false, localization)
        ];

        Steam.DetectionCompleted += OnDetectionCompleted;
        _localization.LanguageChanged += (_, _) => RefreshOperationTexts();
    }

    public SteamStatusViewModel Steam { get; }

    public ObservableCollection<OperationItemViewModel> RecentOperations { get; } = [];

    public IReadOnlyList<RoadmapModuleViewModel> Modules { get; }

    public bool HasRecentOperations => RecentOperations.Count > 0;

    public bool HasNoRecentOperations => RecentOperations.Count == 0;

    public string EmptyRecentText => _localization["Dashboard_Recent_Empty"];

    public async Task InitializeAsync()
    {
        _initializing = true;
        try
        {
            await Steam.RefreshAsync();
        }
        finally
        {
            _initializing = false;
        }

        await LoadOperationsAsync();
    }

    public async Task LoadOperationsAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            _records = await _operations.GetRecentAsync(8, cancellationToken);
            RefreshOperationTexts();
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Recent operations could not be loaded.");
            _records = [];
            RefreshOperationTexts();
        }
    }

    private async void OnDetectionCompleted(object? sender, EventArgs e)
    {
        if (_initializing)
        {
            return;
        }

        try
        {
            await LoadOperationsAsync();
        }
        catch (OperationCanceledException)
        {
            // The app is closing; no UI update is needed.
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Recent operations could not be refreshed after Steam detection.");
        }
    }

    private void RefreshOperationTexts()
    {
        RecentOperations.Clear();
        foreach (var record in _records)
        {
            RecentOperations.Add(new OperationItemViewModel(record, _localization));
        }

        foreach (var module in Modules)
        {
            module.RefreshLocalization();
        }

        OnPropertyChanged(nameof(HasRecentOperations));
        OnPropertyChanged(nameof(HasNoRecentOperations));
        OnPropertyChanged(nameof(EmptyRecentText));
    }
}

/// <summary>A sanitized operation row. Localized text is resolved from resource keys.</summary>
public sealed class OperationItemViewModel
{
    public OperationItemViewModel(OperationRecord record, ILocalizationService localization)
    {
        ArgumentNullException.ThrowIfNull(record);
        Level = record.Level;
        IsError = record.Level == OperationLevel.Error;
        IsWarning = record.Level == OperationLevel.Warning;
        Title = ResolveTitle(record.EventCode, localization);
        Detail = ResolveDetail(record, localization);
        TimeText = record.TimestampUtc.ToLocalTime().ToString("g", localization.CurrentCulture);
    }

    public OperationLevel Level { get; }

    public bool IsError { get; }

    public bool IsWarning { get; }

    public string Title { get; }

    public string Detail { get; }

    public bool HasDetail => !string.IsNullOrEmpty(Detail);

    public string TimeText { get; }

    private static string ResolveTitle(string eventCode, ILocalizationService localization)
    {
        return eventCode switch
        {
            OperationEvents.AppStarted => localization["Operation_AppStarted"],
            OperationEvents.AppStopped => localization["Operation_AppStopped"],
            OperationEvents.SteamFound => localization["Operation_SteamFound"],
            OperationEvents.SteamNotFound => localization["Operation_SteamNotFound"],
            OperationEvents.SteamError => localization["Operation_SteamError"],
            OperationEvents.SettingsChanged => localization["Operation_SettingsChanged"],
            _ => eventCode
        };
    }

    private static string ResolveDetail(OperationRecord record, ILocalizationService localization)
    {
        if (record.EventCode == OperationEvents.SteamFound)
        {
            return localization[SteamSourceText.ResourceKey(record.Detail)];
        }

        if (record.EventCode == OperationEvents.SettingsChanged)
        {
            return record.Detail switch
            {
                "theme" => localization["Operation_Detail_Theme"],
                "accent" => localization["Operation_Detail_Accent"],
                "language" => localization["Operation_Detail_Language"],
                _ => string.Empty
            };
        }

        return string.Empty;
    }
}

/// <summary>Roadmap row on the dashboard.</summary>
public sealed class RoadmapModuleViewModel : ObservableObject
{
    private readonly ILocalizationService _localization;
    private readonly string _titleKey;
    private readonly string _descriptionKey;
    private readonly string _statusKey;

    public RoadmapModuleViewModel(
        string titleKey,
        string descriptionKey,
        string statusKey,
        bool isActive,
        ILocalizationService localization)
    {
        _titleKey = titleKey;
        _descriptionKey = descriptionKey;
        _statusKey = statusKey;
        IsActive = isActive;
        _localization = localization;
    }

    public bool IsActive { get; }

    public string Title => _localization[_titleKey];

    public string Description => _localization[_descriptionKey];

    public string Status => _localization[_statusKey];

    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Description));
        OnPropertyChanged(nameof(Status));
    }
}
