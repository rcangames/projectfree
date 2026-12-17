using System.Collections.ObjectModel;
using System.Globalization;
using Microsoft.Extensions.Logging;
using ProjectFree.Core.Abstractions.Library;
using ProjectFree.Core.Abstractions.Localization;
using ProjectFree.Domain.Library;
using ProjectFree.Presentation.Services;

namespace ProjectFree.Presentation.ViewModels;

public enum GameLibraryFilter
{
    All,
    Installed,
    NeedsAttention
}

public enum GameLibrarySort
{
    NameAscending,
    NameDescending,
    SizeDescending
}

/// <summary>
/// Local game library: scans installed games from Steam libraries, filters and sorts them,
/// and starts a game or opens its folder only after the user confirms the action.
/// </summary>
public sealed class LibraryViewModel : ObservableObject
{
    private readonly SteamStatusViewModel _steam;
    private readonly IGameLibraryService _libraryService;
    private readonly IGameLauncher _launcher;
    private readonly IGameFileVerifier _fileVerifier;
    private readonly IConfirmationService _confirmation;
    private readonly ILocalizationService _localization;
    private readonly ILogger<LibraryViewModel> _logger;

    private List<InstalledGame> _allGames = [];
    private readonly Dictionary<uint, GameFileVerificationResult> _verificationResults = [];
    private GameLibraryScanResult? _lastResult;
    private bool _isScanning;
    private bool _hasScanned;
    private bool _isSteamUnavailable;
    private string _searchText = string.Empty;
    private GameLibraryFilter _filter = GameLibraryFilter.All;
    private GameLibrarySort _sort = GameLibrarySort.NameAscending;
    private string? _statusMessageKey;
    private string? _statusArgument;
    private bool _isStatusError;

    public LibraryViewModel(
        SteamStatusViewModel steam,
        IGameLibraryService libraryService,
        IGameLauncher launcher,
        IGameFileVerifier fileVerifier,
        IConfirmationService confirmation,
        ILocalizationService localization,
        ILogger<LibraryViewModel> logger)
    {
        _steam = steam;
        _libraryService = libraryService;
        _launcher = launcher;
        _fileVerifier = fileVerifier;
        _confirmation = confirmation;
        _localization = localization;
        _logger = logger;

        FilterOptions =
        [
            new LibraryOption("all", "Library_Filter_All", localization),
            new LibraryOption("installed", "Library_Filter_Installed", localization),
            new LibraryOption("attention", "Library_Filter_Attention", localization)
        ];
        SortOptions =
        [
            new LibraryOption("name_asc", "Library_Sort_NameAsc", localization),
            new LibraryOption("name_desc", "Library_Sort_NameDesc", localization),
            new LibraryOption("size_desc", "Library_Sort_SizeDesc", localization)
        ];
        UpdateOptionSelection();

        RefreshCommand = new AsyncRelayCommand(() => RefreshAsync());
        SetFilterCommand = new RelayCommand(SetFilter);
        SetSortCommand = new RelayCommand(SetSort);
        LaunchCommand = new RelayCommand(LaunchGame);
        OpenFolderCommand = new RelayCommand(OpenFolder);
        VerifyCommand = new AsyncRelayCommand(VerifyGameAsync);

        _localization.LanguageChanged += (_, _) => OnLanguageChanged();
    }

    public ObservableCollection<InstalledGameItemViewModel> VisibleGames { get; } = [];

    public IReadOnlyList<LibraryOption> FilterOptions { get; }

    public IReadOnlyList<LibraryOption> SortOptions { get; }

    public AsyncRelayCommand RefreshCommand { get; }

    public RelayCommand SetFilterCommand { get; }

    public RelayCommand SetSortCommand { get; }

    public RelayCommand LaunchCommand { get; }

    public RelayCommand OpenFolderCommand { get; }

    public AsyncRelayCommand VerifyCommand { get; }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value ?? string.Empty))
            {
                ApplyView();
            }
        }
    }

    public GameLibraryFilter Filter => _filter;

    public GameLibrarySort Sort => _sort;

    public bool IsScanning => _isScanning;

    public bool HasScanned => _hasScanned;

    public bool IsSteamUnavailable => _isSteamUnavailable;

    public bool ShowLibraryContent => !_isSteamUnavailable;

    public bool HasGames => _allGames.Count > 0;

    public bool HasVisibleGames => VisibleGames.Count > 0;

    public bool ShowEmptyState => _hasScanned && !_isScanning && !_isSteamUnavailable && VisibleGames.Count == 0;

    public string SteamUnavailableTitle => _localization[_steam.State == SteamUiState.Error
        ? "Library_SteamError_Title"
        : "Library_SteamMissing_Title"];

    public string SteamUnavailableDescription => _localization[_steam.State == SteamUiState.Error
        ? "Library_SteamError_Desc"
        : "Library_SteamMissing_Desc"];

    public string GamesCountText => _localization.Format("Library_Summary_Games", _allGames.Count);

    public string TotalSizeText => _localization.Format(
        "Library_Summary_Size",
        LibraryText.FormatBytes(_allGames.Sum(game => game.SizeOnDiskBytes), _localization.CurrentCulture));

    public bool HasScanSummary => _lastResult is not null;

    public string ScanSummaryText => _lastResult is null
        ? string.Empty
        : _localization.Format("Library_Scan_Summary", _lastResult.ScannedLibraries, _lastResult.SkippedManifests);

    public string EmptyTitleText => _localization[_allGames.Count == 0 ? "Library_Empty_Title" : "Library_NoMatches_Title"];

    public string EmptyDescriptionText => _localization[_allGames.Count == 0 ? "Library_Empty_Desc" : "Library_NoMatches_Desc"];

    public bool HasStatusMessage => !string.IsNullOrEmpty(_statusMessageKey);

    public bool IsStatusError => _isStatusError;

    public string StatusMessage => _statusMessageKey is null
        ? string.Empty
        : _statusArgument is null
            ? _localization[_statusMessageKey]
            : _localization.Format(_statusMessageKey, _statusArgument);

    /// <summary>Scans the current Steam installation without running a new detection pass.</summary>
    public Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        return ScanAsync(detectFirst: false, cancellationToken);
    }

    /// <summary>Runs Steam detection again and then scans the detected libraries.</summary>
    public Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        return ScanAsync(detectFirst: true, cancellationToken);
    }

    private async Task ScanAsync(bool detectFirst, CancellationToken cancellationToken)
    {
        if (_isScanning)
        {
            return;
        }

        _isScanning = true;
        _verificationResults.Clear();
        SetStatus(null, isError: false, argument: null);
        RaiseScanState();

        try
        {
            if (detectFirst)
            {
                await _steam.RefreshAsync(cancellationToken);
            }

            _isSteamUnavailable = _steam.State is SteamUiState.NotFound or SteamUiState.Error;
            if (!_isSteamUnavailable && _steam.CurrentInstallation is { } installation)
            {
                var result = await _libraryService.ScanAsync(installation.Libraries, cancellationToken);
                _lastResult = result;
                _allGames = result.Games.ToList();
            }
            else
            {
                _lastResult = null;
                _allGames = [];
            }

            _hasScanned = true;
            ApplyView();
        }
        catch (OperationCanceledException)
        {
            _logger.LogDebug("Game library scan was cancelled.");
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "The game library scan failed in the view model.");
            _isSteamUnavailable = _steam.State is SteamUiState.NotFound or SteamUiState.Error;
            _lastResult = null;
            _allGames = [];
            _hasScanned = true;
            ApplyView();
            SetStatus("Library_Scan_Failed", isError: true, argument: null);
        }
        finally
        {
            _isScanning = false;
            RaiseScanState();
        }
    }

    private void SetFilter(object? parameter)
    {
        if (parameter is not string key)
        {
            return;
        }

        var filter = key switch
        {
            "all" => GameLibraryFilter.All,
            "installed" => GameLibraryFilter.Installed,
            "attention" => GameLibraryFilter.NeedsAttention,
            _ => (GameLibraryFilter?)null
        };

        if (filter is null || _filter == filter)
        {
            return;
        }

        _filter = filter.Value;
        UpdateOptionSelection();
        OnPropertyChanged(nameof(Filter));
        ApplyView();
    }

    private void SetSort(object? parameter)
    {
        if (parameter is not string key)
        {
            return;
        }

        var sort = key switch
        {
            "name_asc" => GameLibrarySort.NameAscending,
            "name_desc" => GameLibrarySort.NameDescending,
            "size_desc" => GameLibrarySort.SizeDescending,
            _ => (GameLibrarySort?)null
        };

        if (sort is null || _sort == sort)
        {
            return;
        }

        _sort = sort.Value;
        UpdateOptionSelection();
        OnPropertyChanged(nameof(Sort));
        ApplyView();
    }

    private void LaunchGame(object? parameter)
    {
        if (parameter is not InstalledGameItemViewModel item)
        {
            return;
        }

        var title = _localization["Library_Confirm_Launch_Title"];
        var message = _localization.Format("Library_Confirm_Launch_Message", item.Name);
        if (!Confirm(title, message))
        {
            return;
        }

        try
        {
            _launcher.LaunchGame(item.AppId);
            SetStatus("Library_Status_Launching", isError: false, argument: null);
            _logger.LogInformation("A game launch was requested through Steam. AppId={AppId}", item.AppId);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "The game launch request failed. AppId={AppId}", item.AppId);
            SetStatus("Library_Action_Failed", isError: true, argument: null);
        }
    }

    private void OpenFolder(object? parameter)
    {
        if (parameter is not InstalledGameItemViewModel item)
        {
            return;
        }

        var title = _localization["Library_Confirm_Folder_Title"];
        var message = _localization.Format("Library_Confirm_Folder_Message", item.Name);
        if (!Confirm(title, message))
        {
            return;
        }

        try
        {
            _launcher.OpenFolder(item.Game);
            SetStatus("Library_Status_FolderOpened", isError: false, argument: null);
            _logger.LogInformation("An install folder was opened. AppId={AppId}", item.AppId);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "The install folder could not be opened. AppId={AppId}", item.AppId);
            SetStatus("Library_Action_Failed", isError: true, argument: null);
        }
    }

    private bool Confirm(string title, string message)
    {
        try
        {
            return _confirmation.Confirm(title, message);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "The confirmation dialog could not be shown.");
            SetStatus("Library_Action_Failed", isError: true, argument: null);
            return false;
        }
    }

    private async Task VerifyGameAsync(object? parameter)
    {
        if (parameter is not InstalledGameItemViewModel item || item.IsVerifying)
        {
            return;
        }

        item.SetVerifying(true);
        SetStatus(null, isError: false, argument: null);
        try
        {
            var result = await _fileVerifier.VerifyAsync(item.Game);
            _verificationResults[item.AppId] = result;
            item.SetVerification(result);
            _logger.LogInformation(
                "File verification finished in the view model. AppId={AppId} Status={Status}",
                item.AppId,
                result.Status);
        }
        catch (OperationCanceledException)
        {
            _logger.LogDebug("Game file verification was cancelled.");
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "The game files could not be verified. AppId={AppId}", item.AppId);
            SetStatus("Library_Verify_Failed", isError: true, argument: null);
        }
        finally
        {
            item.SetVerifying(false);
        }
    }

    private void ApplyView()
    {
        IEnumerable<InstalledGame> query = _allGames;

        query = _filter switch
        {
            GameLibraryFilter.Installed => query.Where(game => game.InstallState == GameInstallState.Installed),
            GameLibraryFilter.NeedsAttention => query.Where(game => game.InstallState != GameInstallState.Installed),
            _ => query
        };

        var search = _searchText.Trim();
        if (search.Length > 0)
        {
            var appIdText = search.StartsWith("appid", StringComparison.OrdinalIgnoreCase)
                ? search[5..].Trim()
                : search;
            query = query.Where(game =>
                game.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
                || game.AppId.ToString(CultureInfo.InvariantCulture).Contains(appIdText, StringComparison.Ordinal));
        }

        query = _sort switch
        {
            GameLibrarySort.NameDescending => query
                .OrderByDescending(game => game.Name, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(game => game.AppId),
            GameLibrarySort.SizeDescending => query
                .OrderByDescending(game => game.SizeOnDiskBytes)
                .ThenBy(game => game.Name, StringComparer.CurrentCultureIgnoreCase),
            _ => query
                .OrderBy(game => game.Name, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(game => game.AppId)
        };

        VisibleGames.Clear();
        foreach (var game in query)
        {
            var item = new InstalledGameItemViewModel(game, _localization);
            if (_verificationResults.TryGetValue(game.AppId, out var verification))
            {
                item.SetVerification(verification);
            }

            VisibleGames.Add(item);
        }

        RaiseViewProperties();
    }

    private void RaiseViewProperties()
    {
        OnPropertyChanged(nameof(HasGames));
        OnPropertyChanged(nameof(HasVisibleGames));
        OnPropertyChanged(nameof(ShowEmptyState));
        OnPropertyChanged(nameof(GamesCountText));
        OnPropertyChanged(nameof(TotalSizeText));
        OnPropertyChanged(nameof(HasScanSummary));
        OnPropertyChanged(nameof(ScanSummaryText));
        OnPropertyChanged(nameof(EmptyTitleText));
        OnPropertyChanged(nameof(EmptyDescriptionText));
    }

    private void RaiseScanState()
    {
        OnPropertyChanged(nameof(IsScanning));
        OnPropertyChanged(nameof(HasScanned));
        OnPropertyChanged(nameof(IsSteamUnavailable));
        OnPropertyChanged(nameof(ShowLibraryContent));
        OnPropertyChanged(nameof(SteamUnavailableTitle));
        OnPropertyChanged(nameof(SteamUnavailableDescription));
        OnPropertyChanged(nameof(ShowEmptyState));
    }

    private void UpdateOptionSelection()
    {
        foreach (var option in FilterOptions)
        {
            option.IsSelected = option.Key == (_filter switch
            {
                GameLibraryFilter.All => "all",
                GameLibraryFilter.Installed => "installed",
                _ => "attention"
            });
        }

        foreach (var option in SortOptions)
        {
            option.IsSelected = option.Key == (_sort switch
            {
                GameLibrarySort.NameAscending => "name_asc",
                GameLibrarySort.NameDescending => "name_desc",
                _ => "size_desc"
            });
        }
    }

    private void SetStatus(string? key, bool isError, string? argument)
    {
        _statusMessageKey = key;
        _statusArgument = argument;
        _isStatusError = isError;
        OnPropertyChanged(nameof(HasStatusMessage));
        OnPropertyChanged(nameof(IsStatusError));
        OnPropertyChanged(nameof(StatusMessage));
    }

    private void OnLanguageChanged()
    {
        foreach (var option in FilterOptions)
        {
            option.RefreshLocalization();
        }

        foreach (var option in SortOptions)
        {
            option.RefreshLocalization();
        }

        ApplyView();
        OnPropertyChanged(nameof(SteamUnavailableTitle));
        OnPropertyChanged(nameof(SteamUnavailableDescription));
        OnPropertyChanged(nameof(StatusMessage));
    }
}

/// <summary>One installed game row in the library list.</summary>
public sealed class InstalledGameItemViewModel : ObservableObject
{
    private readonly ILocalizationService _localization;
    private GameFileVerificationResult? _verification;
    private bool _isVerifying;

    public InstalledGameItemViewModel(InstalledGame game, ILocalizationService localization)
    {
        ArgumentNullException.ThrowIfNull(game);
        Game = game;
        _localization = localization;
    }

    public InstalledGame Game { get; }

    public bool IsVerifying => _isVerifying;

    public bool HasVerification => _verification is not null;

    public bool VerificationIsOk => _verification is { Status: GameFileVerificationStatus.Verified };

    public bool VerificationHasIssues => _verification is { Status: GameFileVerificationStatus.IssuesFound };

    public bool VerificationIsWarning => _verification is
    {
        Status: GameFileVerificationStatus.PartiallyVerified or GameFileVerificationStatus.NotVerifiable
    };

    public string VerifyButtonText => _localization[_isVerifying ? "Library_Action_Verifying" : "Library_Action_Verify"];

    public string VerificationTitleText => _verification is null
        ? string.Empty
        : _localization[_verification.Status switch
        {
            GameFileVerificationStatus.Verified => "Library_Verify_Status_Verified",
            GameFileVerificationStatus.IssuesFound => "Library_Verify_Status_Issues",
            GameFileVerificationStatus.PartiallyVerified => "Library_Verify_Status_Partial",
            _ => "Library_Verify_Status_NotVerified"
        }];

    public bool HasVerificationSummary => _verification is { Status: not GameFileVerificationStatus.NotVerifiable };

    public string VerificationSummaryText => _verification is null or { Status: GameFileVerificationStatus.NotVerifiable }
        ? string.Empty
        : _localization.Format(
            "Library_Verify_Summary",
            _verification.VerifiedFiles + _verification.MissingFiles + _verification.DamagedFiles,
            _verification.MissingFiles,
            _verification.DamagedFiles,
            _verification.SkippedEntries,
            _verification.UnverifiedDepots.Count);

    public bool HasVerificationDetail => !string.IsNullOrEmpty(VerificationDetailText);

    public string VerificationDetailText
    {
        get
        {
            if (_verification is null)
            {
                return string.Empty;
            }

            var lines = new List<string>();
            if (_verification.Reason != GameFileVerificationReason.None)
            {
                lines.Add(_localization[_verification.Reason switch
                {
                    GameFileVerificationReason.FolderMissing => "Library_Verify_Reason_FolderMissing",
                    GameFileVerificationReason.NoInstalledDepots => "Library_Verify_Reason_NoInstalledDepots",
                    GameFileVerificationReason.NoManifestAvailable => "Library_Verify_Reason_NoManifestAvailable",
                    _ => "Library_Verify_Reason_NoFilesInManifests"
                }]);
            }

            const int maxDetailLines = 3;
            var depotLines = _verification.UnverifiedDepots
                .Take(maxDetailLines)
                .Select(depot => _localization.Format(
                    "Library_Verify_DepotProblem",
                    depot.DepotId,
                    _localization[depot.Problem switch
                    {
                        DepotVerificationProblem.ManifestMissing => "Library_Verify_Problem_ManifestMissing",
                        DepotVerificationProblem.ManifestUnreadable => "Library_Verify_Problem_ManifestUnreadable",
                        DepotVerificationProblem.ManifestUnsupported => "Library_Verify_Problem_ManifestUnsupported",
                        DepotVerificationProblem.ManifestEncrypted => "Library_Verify_Problem_ManifestEncrypted",
                        _ => "Library_Verify_Problem_ManifestInvalid"
                    }]));
            lines.AddRange(depotLines);
            var remainingDepots = _verification.UnverifiedDepots.Count - maxDetailLines;
            if (remainingDepots > 0)
            {
                lines.Add(_localization.Format("Library_Verify_MoreIssues", remainingDepots));
            }

            var issueLines = _verification.Issues
                .Take(maxDetailLines)
                .Select(issue => _localization.Format(
                    "Library_Verify_IssueLine",
                    issue.RelativePath,
                    _localization[issue.Kind switch
                    {
                        GameFileIssueKind.Missing => "Library_Verify_Issue_Missing",
                        GameFileIssueKind.SizeMismatch => "Library_Verify_Issue_SizeMismatch",
                        GameFileIssueKind.ContentMismatch => "Library_Verify_Issue_ContentMismatch",
                        _ => "Library_Verify_Issue_Unreadable"
                    }]));
            lines.AddRange(issueLines);
            var remainingShownIssues = Math.Min(_verification.Issues.Count, maxDetailLines);
            var remainingIssues = _verification.TotalIssues - remainingShownIssues;
            if (remainingIssues > 0)
            {
                lines.Add(_localization.Format("Library_Verify_MoreIssues", remainingIssues));
            }

            return string.Join(Environment.NewLine, lines);
        }
    }

    public void SetVerifying(bool isVerifying)
    {
        if (_isVerifying == isVerifying)
        {
            return;
        }

        _isVerifying = isVerifying;
        OnPropertyChanged(nameof(IsVerifying));
        OnPropertyChanged(nameof(VerifyButtonText));
    }

    public void SetVerification(GameFileVerificationResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        _verification = result;
        OnPropertyChanged(nameof(HasVerification));
        OnPropertyChanged(nameof(VerificationIsOk));
        OnPropertyChanged(nameof(VerificationHasIssues));
        OnPropertyChanged(nameof(VerificationIsWarning));
        OnPropertyChanged(nameof(VerificationTitleText));
        OnPropertyChanged(nameof(HasVerificationSummary));
        OnPropertyChanged(nameof(VerificationSummaryText));
        OnPropertyChanged(nameof(HasVerificationDetail));
        OnPropertyChanged(nameof(VerificationDetailText));
    }

    public uint AppId => Game.AppId;

    public string Name => Game.Name;

    public string AppIdText => _localization.Format("Library_AppId", Game.AppId);

    public bool IsInstalled => Game.InstallState == GameInstallState.Installed;

    public bool NeedsAttention => !IsInstalled;

    public bool IsFolderMissing => Game.IsFolderMissing;

    public string InstallStateText => _localization[Game.IsFolderMissing
        ? "Library_State_FolderMissing"
        : Game.InstallState switch
        {
            GameInstallState.Installed => "Library_State_Installed",
            GameInstallState.NeedsUpdate => "Library_State_NeedsUpdate",
            _ => "Library_State_Incomplete"
        }];

    public string StateGlyph => Game.InstallState switch
    {
        GameInstallState.Installed => "\uE73E",
        GameInstallState.NeedsUpdate => "\uE895",
        _ => "\uE7BA"
    };

    public string SizeText => LibraryText.FormatBytes(Game.SizeOnDiskBytes, _localization.CurrentCulture);

    public bool HasLastUpdated => Game.LastUpdatedUtc is not null;

    public string LastUpdatedText => Game.LastUpdatedUtc is null
        ? _localization["Library_LastUpdated_Never"]
        : Game.LastUpdatedUtc.Value.ToLocalTime().ToString("g", _localization.CurrentCulture);

    public string LibraryPath => Game.LibraryPath;

    public string InstallDirectory => Game.InstallDirectory;

    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(AppIdText));
        OnPropertyChanged(nameof(InstallStateText));
        OnPropertyChanged(nameof(SizeText));
        OnPropertyChanged(nameof(LastUpdatedText));
        OnPropertyChanged(nameof(VerifyButtonText));
        OnPropertyChanged(nameof(VerificationTitleText));
        OnPropertyChanged(nameof(VerificationSummaryText));
        OnPropertyChanged(nameof(VerificationDetailText));
    }
}

/// <summary>Filter or sort chip in the library toolbar.</summary>
public sealed class LibraryOption : ObservableObject
{
    private readonly ILocalizationService _localization;
    private bool _isSelected;

    public LibraryOption(string key, string labelKey, ILocalizationService localization)
    {
        Key = key;
        LabelKey = labelKey;
        _localization = localization;
    }

    public string Key { get; }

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

internal static class LibraryText
{
    private static readonly string[] Units = ["B", "KB", "MB", "GB", "TB"];

    public static string FormatBytes(long bytes, CultureInfo culture)
    {
        if (bytes < 0)
        {
            bytes = 0;
        }

        double value = bytes;
        var unitIndex = 0;
        while (value >= 1024 && unitIndex < Units.Length - 1)
        {
            value /= 1024;
            unitIndex++;
        }

        var format = unitIndex == 0 ? "0" : "0.#";
        return string.Format(culture, "{0} {1}", value.ToString(format, culture), Units[unitIndex]);
    }
}
