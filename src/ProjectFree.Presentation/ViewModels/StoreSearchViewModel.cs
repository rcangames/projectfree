using System.Globalization;
using Microsoft.Extensions.Logging;
using ProjectFree.Core.Abstractions.Localization;
using ProjectFree.Core.Abstractions.Store;
using ProjectFree.Domain.Store;

namespace ProjectFree.Presentation.ViewModels;

public enum StoreSearchState
{
    Idle,
    Loading,
    Found,
    NotFound,
    InvalidInput,
    Error
}

/// <summary>
/// Public Steam store search by AppID. It shows only public store metadata and never
/// verifies or changes game ownership.
/// </summary>
public sealed class StoreSearchViewModel : ObservableObject
{
    private readonly IStoreGameService _service;
    private readonly ILocalizationService _localization;
    private readonly ILogger<StoreSearchViewModel> _logger;

    private StoreSearchState _state = StoreSearchState.Idle;
    private string _appIdText = string.Empty;
    private string _lastInput = string.Empty;
    private StoreGameDetails? _details;
    private StoreGameError _errorCode = StoreGameError.None;
    private bool _fromCache;
    private bool _usedStaleCache;
    private DateTimeOffset? _cachedAtUtc;

    public StoreSearchViewModel(
        IStoreGameService service,
        ILocalizationService localization,
        ILogger<StoreSearchViewModel> logger)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _localization = localization ?? throw new ArgumentNullException(nameof(localization));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        SearchCommand = new AsyncRelayCommand(() => SearchAsync());
        _localization.LanguageChanged += (_, _) => RaiseViewProperties();
    }

    public AsyncRelayCommand SearchCommand { get; }

    public string AppIdText
    {
        get => _appIdText;
        set => SetProperty(ref _appIdText, value ?? string.Empty);
    }

    public StoreSearchState State => _state;

    public bool IsIdle => _state == StoreSearchState.Idle;

    public bool IsLoading => _state == StoreSearchState.Loading;

    public bool IsFound => _state == StoreSearchState.Found;

    public bool HasStatus => _state is StoreSearchState.NotFound or StoreSearchState.InvalidInput or StoreSearchState.Error;

    public bool IsOfflineFallback => IsFound && _usedStaleCache;

    public string StatusTitle => _state switch
    {
        StoreSearchState.NotFound => _localization["Store_NotFound_Title"],
        StoreSearchState.InvalidInput => _localization["Store_Invalid_Title"],
        StoreSearchState.Error => _localization["Store_Error_Title"],
        _ => string.Empty
    };

    public string StatusDescription => _state switch
    {
        StoreSearchState.NotFound => _localization.Format("Store_NotFound_Desc", _lastInput),
        StoreSearchState.InvalidInput => _localization["Store_Invalid_Desc"],
        StoreSearchState.Error => _localization[_errorCode switch
        {
            StoreGameError.Timeout => "Store_Error_Timeout",
            StoreGameError.Network => "Store_Error_Network",
            StoreGameError.HttpError => "Store_Error_Http",
            StoreGameError.InvalidResponse => "Store_Error_InvalidResponse",
            _ => "Store_Error_Unexpected"
        }],
        _ => string.Empty
    };

    public string HeaderImageUrl => _details?.HeaderImageUrl ?? string.Empty;

    public bool HasHeaderImage => IsFound && HeaderImageUrl.Length > 0;

    public string Name => _details?.Name ?? string.Empty;

    public string AppIdBadgeText => _details is null
        ? string.Empty
        : _localization.Format("Store_AppId", _details.AppId);

    public string TypeText
    {
        get
        {
            if (_details is null || string.IsNullOrEmpty(_details.Type))
            {
                return string.Empty;
            }

            return _details.Type switch
            {
                "game" => _localization["Store_Type_Game"],
                "dlc" => _localization["Store_Type_Dlc"],
                "demo" => _localization["Store_Type_Demo"],
                "music" => _localization["Store_Type_Music"],
                "video" => _localization["Store_Type_Video"],
                "mod" => _localization["Store_Type_Mod"],
                _ => _details.Type
            };
        }
    }

    public string ShortDescription => _details?.ShortDescription ?? string.Empty;

    public bool HasShortDescription => IsFound && ShortDescription.Length > 0;

    public string DevelopersText => JoinOrNotSpecified(_details?.Developers);

    public string PublishersText => JoinOrNotSpecified(_details?.Publishers);

    public string GenresText => JoinOrNotSpecified(_details?.Genres);

    public string PlatformsText
    {
        get
        {
            if (_details is null)
            {
                return string.Empty;
            }

            var platforms = new List<string>(3);
            if (_details.SupportsWindows)
            {
                platforms.Add(_localization["Store_Platform_Windows"]);
            }

            if (_details.SupportsMac)
            {
                platforms.Add(_localization["Store_Platform_Mac"]);
            }

            if (_details.SupportsLinux)
            {
                platforms.Add(_localization["Store_Platform_Linux"]);
            }

            return platforms.Count > 0
                ? string.Join(" · ", platforms)
                : _localization["Store_NotSpecified"];
        }
    }

    public string ReleaseDateText
    {
        get
        {
            if (_details is null)
            {
                return string.Empty;
            }

            if (_details.IsComingSoon)
            {
                return _details.ReleaseDate.Length > 0
                    ? _localization.Format("Store_Release_ComingSoon", _details.ReleaseDate)
                    : _localization["Store_ComingSoon_Only"];
            }

            return _details.ReleaseDate.Length > 0
                ? _details.ReleaseDate
                : _localization["Store_NotSpecified"];
        }
    }

    public string PriceText
    {
        get
        {
            if (_details is null)
            {
                return string.Empty;
            }

            if (_details.IsFree)
            {
                return _localization["Store_Price_Free"];
            }

            return _details.PriceText.Length > 0
                ? _details.PriceText
                : _localization["Store_Price_Paid"];
        }
    }

    public string SupportedLanguagesText => _details is null || _details.SupportedLanguages.Length == 0
        ? _localization["Store_NotSpecified"]
        : _details.SupportedLanguages;

    public string SourceText => _localization[
        !_fromCache
            ? "Store_Source_Api"
            : _usedStaleCache
                ? "Store_Source_CacheOffline"
                : "Store_Source_Cache"];

    public bool HasCachedAt => IsFound && _cachedAtUtc is not null;

    public string FetchedAtText => _cachedAtUtc is null
        ? string.Empty
        : _localization.Format(
            "Store_FetchedAt",
            _cachedAtUtc.Value.ToLocalTime().ToString("g", _localization.CurrentCulture));

    /// <summary>Validates the AppID and loads public metadata for it. Expected failures become state, not exceptions.</summary>
    public async Task SearchAsync(CancellationToken cancellationToken = default)
    {
        if (_state == StoreSearchState.Loading)
        {
            return;
        }

        var input = _appIdText.Trim();
        if (!TryParseAppId(input, out var appId))
        {
            ClearResult();
            _errorCode = StoreGameError.InvalidAppId;
            _lastInput = string.Empty;
            UpdateState(StoreSearchState.InvalidInput);
            return;
        }

        _lastInput = input;
        ClearResult();
        UpdateState(StoreSearchState.Loading);

        try
        {
            var languageCode = _localization.CurrentCulture.TwoLetterISOLanguageName;
            var result = await _service.GetGameAsync(appId, languageCode, cancellationToken).ConfigureAwait(true);

            switch (result.State)
            {
                case StoreGameLookupState.Found when result.Details is { } details:
                    _details = details;
                    _fromCache = result.FromCache;
                    _usedStaleCache = result.UsedStaleCache;
                    _cachedAtUtc = result.CachedAtUtc;
                    _errorCode = StoreGameError.None;
                    UpdateState(StoreSearchState.Found);
                    _logger.LogInformation(
                        "Store search succeeded for AppID {AppId}. FromCache={FromCache} Stale={UsedStaleCache}",
                        appId,
                        result.FromCache,
                        result.UsedStaleCache);
                    break;

                case StoreGameLookupState.NotFound:
                    ClearResult();
                    _errorCode = StoreGameError.NotFound;
                    UpdateState(StoreSearchState.NotFound);
                    break;

                default:
                    ClearResult();
                    _errorCode = result.ErrorCode is StoreGameError.None or StoreGameError.NotFound
                        ? StoreGameError.Unexpected
                        : result.ErrorCode;
                    UpdateState(StoreSearchState.Error);
                    break;
            }
        }
        catch (OperationCanceledException)
        {
            _logger.LogDebug("Store search was cancelled.");
            ClearResult();
            _errorCode = StoreGameError.None;
            UpdateState(StoreSearchState.Idle);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "The store search failed in the view model. AppId={AppId}", appId);
            ClearResult();
            _errorCode = StoreGameError.Unexpected;
            UpdateState(StoreSearchState.Error);
        }
    }

    internal static bool TryParseAppId(string? input, out uint appId)
    {
        appId = 0;
        var text = input?.Trim() ?? string.Empty;
        if (text.Length is 0 or > 10)
        {
            return false;
        }

        foreach (var character in text)
        {
            if (character is < '0' or > '9')
            {
                return false;
            }
        }

        return uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out appId) && appId > 0;
    }

    private string JoinOrNotSpecified(IReadOnlyList<string>? values)
    {
        return values is { Count: > 0 }
            ? string.Join(", ", values)
            : _localization["Store_NotSpecified"];
    }

    private void ClearResult()
    {
        _details = null;
        _fromCache = false;
        _usedStaleCache = false;
        _cachedAtUtc = null;
    }

    private void UpdateState(StoreSearchState state)
    {
        _state = state;
        OnPropertyChanged(nameof(State));
        RaiseViewProperties();
    }

    private void RaiseViewProperties()
    {
        OnPropertyChanged(nameof(IsIdle));
        OnPropertyChanged(nameof(IsLoading));
        OnPropertyChanged(nameof(IsFound));
        OnPropertyChanged(nameof(HasStatus));
        OnPropertyChanged(nameof(IsOfflineFallback));
        OnPropertyChanged(nameof(StatusTitle));
        OnPropertyChanged(nameof(StatusDescription));
        OnPropertyChanged(nameof(HeaderImageUrl));
        OnPropertyChanged(nameof(HasHeaderImage));
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(AppIdBadgeText));
        OnPropertyChanged(nameof(TypeText));
        OnPropertyChanged(nameof(ShortDescription));
        OnPropertyChanged(nameof(HasShortDescription));
        OnPropertyChanged(nameof(DevelopersText));
        OnPropertyChanged(nameof(PublishersText));
        OnPropertyChanged(nameof(GenresText));
        OnPropertyChanged(nameof(PlatformsText));
        OnPropertyChanged(nameof(ReleaseDateText));
        OnPropertyChanged(nameof(PriceText));
        OnPropertyChanged(nameof(SupportedLanguagesText));
        OnPropertyChanged(nameof(SourceText));
        OnPropertyChanged(nameof(HasCachedAt));
        OnPropertyChanged(nameof(FetchedAtText));
    }
}
