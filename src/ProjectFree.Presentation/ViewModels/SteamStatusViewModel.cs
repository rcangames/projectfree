using System.Collections.ObjectModel;
using Microsoft.Extensions.Logging;
using ProjectFree.Core.Abstractions.Localization;
using ProjectFree.Core.Abstractions.Settings;
using ProjectFree.Core.Abstractions.Steam;
using ProjectFree.Domain.Steam;

namespace ProjectFree.Presentation.ViewModels;

public enum SteamUiState
{
    Idle,
    Checking,
    Found,
    NotFound,
    Error
}

/// <summary>
/// Shared Steam state for the dashboard and the Steam detection page. It starts detection
/// asynchronously, keeps the UI thread free and never displays a state that was not detected.
/// </summary>
public sealed class SteamStatusViewModel : ObservableObject
{
    private readonly ISteamDetectionService _detection;
    private readonly IUserPreferencesService _preferences;
    private readonly ILocalizationService _localization;
    private readonly ILogger<SteamStatusViewModel> _logger;

    private SteamUiState _state = SteamUiState.Idle;
    private SteamDetectionError _errorCode = SteamDetectionError.None;
    private bool _isRefreshing;
    private string _installationPath = string.Empty;
    private string _executablePath = string.Empty;
    private string _source = string.Empty;
    private bool _isSteamRunning;
    private DateTimeOffset? _lastCheckedUtc;
    private SteamInstallation? _currentInstallation;

    public SteamStatusViewModel(
        ISteamDetectionService detection,
        IUserPreferencesService preferences,
        ILocalizationService localization,
        ILogger<SteamStatusViewModel> logger)
    {
        _detection = detection;
        _preferences = preferences;
        _localization = localization;
        _logger = logger;
        RefreshCommand = new AsyncRelayCommand(() => RefreshAsync());
        _localization.LanguageChanged += (_, _) => RefreshLocalizedText();
    }

    public AsyncRelayCommand RefreshCommand { get; }

    public ObservableCollection<SteamLibraryItemViewModel> Libraries { get; } = [];

    public event EventHandler? DetectionCompleted;

    public SteamUiState State => _state;

    public bool IsIdle => _state == SteamUiState.Idle;

    public bool IsChecking => _state == SteamUiState.Checking;

    public bool IsFound => _state == SteamUiState.Found;

    public bool IsNotFound => _state == SteamUiState.NotFound;

    public bool HasError => _state == SteamUiState.Error;

    public bool HasInstallation => _state == SteamUiState.Found;

    public bool HasLibraries => _state == SteamUiState.Found && Libraries.Count > 0;

    public bool HasNoLibraries => _state == SteamUiState.Found && Libraries.Count == 0;

    public string StatusTitle => _localization[_state switch
    {
        SteamUiState.Idle => "Steam_Status_Idle_Title",
        SteamUiState.Checking => "Steam_Status_Checking_Title",
        SteamUiState.Found => "Steam_Status_Found_Title",
        SteamUiState.NotFound => "Steam_Status_NotFound_Title",
        _ => "Steam_Status_Error_Title"
    }];

    public string StatusDescription => _state switch
    {
        SteamUiState.Idle => _localization["Steam_Status_Idle_Desc"],
        SteamUiState.Checking => _localization["Steam_Status_Checking_Desc"],
        SteamUiState.Found => _localization["Steam_Status_Found_Desc"],
        SteamUiState.NotFound => _localization["Steam_Status_NotFound_Desc"],
        _ => _localization[_errorCode switch
        {
            SteamDetectionError.AccessDenied => "Steam_Status_Error_AccessDenied",
            SteamDetectionError.InvalidInstallation => "Steam_Status_Error_Invalid",
            _ => "Steam_Status_Error_Unexpected"
        }]
    };

    public string StatusGlyph => _state switch
    {
        SteamUiState.Checking => "\uE895",
        SteamUiState.Found => "\uE73E",
        SteamUiState.NotFound => "\uE783",
        SteamUiState.Error => "\uE7BA",
        _ => "\uE946"
    };

    public SteamInstallation? CurrentInstallation => _currentInstallation;

    public string InstallationPath => _installationPath;

    public string InstallationPathText => HasInstallation
        ? _installationPath
        : _localization["Dashboard_Stat_None"];

    public string LibrariesSummaryText => HasInstallation
        ? LibrariesCountText
        : _localization["Dashboard_Stat_None"];

    public string DashboardClientText => HasInstallation
        ? RunningText
        : _localization["Dashboard_Stat_None"];

    public string ExecutablePath => _executablePath;

    public string SourceText => _localization[SteamSourceText.ResourceKey(_source)];

    public string RunningText => _localization[_isSteamRunning ? "Steam_Status_Running" : "Steam_Status_NotRunning"];

    public string LastCheckText => _lastCheckedUtc is null
        ? _localization["Steam_LastChecked_Never"]
        : _lastCheckedUtc.Value.ToLocalTime().ToString("g", _localization.CurrentCulture);

    public string LibrariesCountText => _localization.Format("Steam_Library_Count", Libraries.Count);

    public bool IsSteamRunning => _isSteamRunning;

    /// <summary>Runs one detection pass. Expected failures become visible state, not exceptions.</summary>
    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        if (_isRefreshing)
        {
            return;
        }

        _isRefreshing = true;
        SetState(SteamUiState.Checking);

        try
        {
            var preferences = await _preferences.LoadAsync(cancellationToken);
            var result = await _detection.DetectAsync(preferences.LastSteamPath, cancellationToken);
            ApplyResult(result);

            if (result is { State: SteamDetectionState.Found, Installation: { } installation }
                && !string.Equals(preferences.LastSteamPath, installation.InstallPath, StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    await _preferences.SaveLastSteamPathAsync(installation.InstallPath, cancellationToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    // A cache write failure must not hide a valid detection result.
                    _logger.LogWarning(exception, "The detected Steam path could not be saved as a preference.");
                }
            }
        }
        catch (OperationCanceledException)
        {
            _logger.LogDebug("Steam detection was cancelled.");
            ClearInstallation();
            _errorCode = SteamDetectionError.None;
            SetState(SteamUiState.Idle);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Steam detection failed in the view model.");
            ClearInstallation();
            _errorCode = SteamDetectionError.Unexpected;
            SetState(SteamUiState.Error);
        }
        finally
        {
            _lastCheckedUtc = DateTimeOffset.UtcNow;
            _isRefreshing = false;
            OnPropertyChanged(nameof(LastCheckText));
            DetectionCompleted?.Invoke(this, EventArgs.Empty);
        }
    }

    private void ApplyResult(SteamDetectionResult result)
    {
        switch (result.State)
        {
            case SteamDetectionState.Found when result.Installation is { } installation:
                Libraries.Clear();
                foreach (var library in installation.Libraries)
                {
                    Libraries.Add(new SteamLibraryItemViewModel(library, _localization));
                }

                _currentInstallation = installation;
                _installationPath = installation.InstallPath;
                _executablePath = installation.ExecutablePath;
                _source = installation.Source;
                _isSteamRunning = installation.IsRunning;
                _errorCode = SteamDetectionError.None;
                OnPropertyChanged(nameof(CurrentInstallation));
                OnPropertyChanged(nameof(InstallationPath));
                OnPropertyChanged(nameof(ExecutablePath));
                OnPropertyChanged(nameof(SourceText));
                OnPropertyChanged(nameof(IsSteamRunning));
                OnPropertyChanged(nameof(DashboardClientText));
                RaiseLibrarySummary();
                SetState(SteamUiState.Found);
                break;

            case SteamDetectionState.NotFound:
                ClearInstallation();
                _errorCode = SteamDetectionError.NotFound;
                SetState(SteamUiState.NotFound);
                break;

            default:
                ClearInstallation();
                _errorCode = result.ErrorCode == SteamDetectionError.None
                    ? SteamDetectionError.Unexpected
                    : result.ErrorCode;
                SetState(SteamUiState.Error);
                break;
        }
    }

    private void ClearInstallation()
    {
        Libraries.Clear();
        _currentInstallation = null;
        _installationPath = string.Empty;
        _executablePath = string.Empty;
        _source = string.Empty;
        _isSteamRunning = false;
        OnPropertyChanged(nameof(CurrentInstallation));
        OnPropertyChanged(nameof(InstallationPath));
        OnPropertyChanged(nameof(ExecutablePath));
        OnPropertyChanged(nameof(SourceText));
        OnPropertyChanged(nameof(IsSteamRunning));
        OnPropertyChanged(nameof(DashboardClientText));
        RaiseLibrarySummary();
    }

    private void SetState(SteamUiState newState)
    {
        _state = newState;
        OnPropertyChanged(nameof(State));
        OnPropertyChanged(nameof(IsIdle));
        OnPropertyChanged(nameof(IsChecking));
        OnPropertyChanged(nameof(IsFound));
        OnPropertyChanged(nameof(IsNotFound));
        OnPropertyChanged(nameof(HasError));
        OnPropertyChanged(nameof(HasInstallation));
        OnPropertyChanged(nameof(InstallationPathText));
        OnPropertyChanged(nameof(DashboardClientText));
        OnPropertyChanged(nameof(StatusTitle));
        OnPropertyChanged(nameof(StatusDescription));
        OnPropertyChanged(nameof(StatusGlyph));
        RaiseLibrarySummary();
    }

    private void RaiseLibrarySummary()
    {
        OnPropertyChanged(nameof(HasLibraries));
        OnPropertyChanged(nameof(HasNoLibraries));
        OnPropertyChanged(nameof(LibrariesCountText));
        OnPropertyChanged(nameof(LibrariesSummaryText));
    }

    private void RefreshLocalizedText()
    {
        OnPropertyChanged(nameof(StatusTitle));
        OnPropertyChanged(nameof(StatusDescription));
        OnPropertyChanged(nameof(SourceText));
        OnPropertyChanged(nameof(RunningText));
        OnPropertyChanged(nameof(DashboardClientText));
        OnPropertyChanged(nameof(InstallationPathText));
        OnPropertyChanged(nameof(LibrariesSummaryText));
        OnPropertyChanged(nameof(LastCheckText));
        OnPropertyChanged(nameof(LibrariesCountText));
        foreach (var library in Libraries)
        {
            library.RefreshLocalization();
        }
    }
}

/// <summary>One library folder row in the Steam page.</summary>
public sealed class SteamLibraryItemViewModel : ObservableObject
{
    private readonly ILocalizationService _localization;

    public SteamLibraryItemViewModel(SteamLibrary library, ILocalizationService localization)
    {
        ArgumentNullException.ThrowIfNull(library);
        _localization = localization;
        Path = library.Path;
        IsAccessible = library.IsAccessible;
        ListedAppCount = library.ListedAppCount;
    }

    public string Path { get; }

    public bool IsAccessible { get; }

    public int ListedAppCount { get; }

    public bool HasListedApps => ListedAppCount > 0;

    public bool HasAccessNote => !IsAccessible;

    public string AccessStatus => _localization[IsAccessible ? "Steam_Library_Accessible" : "Steam_Library_Unavailable"];

    public string AccessNote => IsAccessible ? string.Empty : _localization["Steam_Library_PathMissing"];

    public string ListedAppCountText => _localization.Format("Steam_Library_Apps", ListedAppCount);

    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(AccessStatus));
        OnPropertyChanged(nameof(AccessNote));
        OnPropertyChanged(nameof(ListedAppCountText));
    }
}
