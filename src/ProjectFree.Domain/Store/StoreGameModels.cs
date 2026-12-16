namespace ProjectFree.Domain.Store;

/// <summary>Classified failures of a public Steam store lookup. Values map to localized UI messages.</summary>
public enum StoreGameError
{
    None,
    InvalidAppId,
    NotFound,
    Timeout,
    Network,
    HttpError,
    InvalidResponse,
    Unexpected
}

/// <summary>High-level result state of one store lookup.</summary>
public enum StoreGameLookupState
{
    Found,
    NotFound,
    Error
}

/// <summary>High-level result state of one Steam store API request.</summary>
public enum StoreGameApiState
{
    Found,
    NotFound,
    Error
}

/// <summary>Public Steam store metadata for one AppID. All text is plain text without HTML markup.</summary>
public sealed record StoreGameDetails(
    uint AppId,
    string Name,
    string Type,
    string ShortDescription,
    string HeaderImageUrl,
    string CapsuleImageUrl,
    IReadOnlyList<string> Developers,
    IReadOnlyList<string> Publishers,
    IReadOnlyList<string> Genres,
    bool SupportsWindows,
    bool SupportsMac,
    bool SupportsLinux,
    string ReleaseDate,
    bool IsComingSoon,
    bool IsFree,
    string PriceText,
    string SupportedLanguages);

/// <summary>One cached store lookup. The cache keeps only public store metadata.</summary>
public sealed record StoreCachedGame(
    StoreGameDetails Details,
    string LanguageCode,
    DateTimeOffset FetchedAtUtc);

/// <summary>Result of a single Steam store API request before caching.</summary>
public sealed record StoreGameApiResult
{
    private StoreGameApiResult(
        StoreGameApiState state,
        StoreGameDetails? game,
        StoreGameError errorCode,
        string? errorDetail)
    {
        State = state;
        Game = game;
        ErrorCode = errorCode;
        ErrorDetail = errorDetail;
    }

    public StoreGameApiState State { get; }

    public StoreGameDetails? Game { get; }

    public StoreGameError ErrorCode { get; }

    /// <summary>Technical detail for logs. Not shown directly in the UI.</summary>
    public string? ErrorDetail { get; }

    public static StoreGameApiResult Found(StoreGameDetails game)
    {
        ArgumentNullException.ThrowIfNull(game);
        return new StoreGameApiResult(StoreGameApiState.Found, game, StoreGameError.None, null);
    }

    public static StoreGameApiResult NotFound()
    {
        return new StoreGameApiResult(StoreGameApiState.NotFound, null, StoreGameError.NotFound, null);
    }

    public static StoreGameApiResult Error(StoreGameError errorCode, string? detail)
    {
        if (errorCode is StoreGameError.None or StoreGameError.NotFound)
        {
            throw new ArgumentOutOfRangeException(nameof(errorCode), "An error result needs an error code.");
        }

        return new StoreGameApiResult(StoreGameApiState.Error, null, errorCode, detail);
    }
}

/// <summary>Result of a cached store lookup as shown in the UI.</summary>
public sealed record StoreGameLookupResult
{
    private StoreGameLookupResult(
        StoreGameLookupState state,
        StoreGameDetails? details,
        StoreGameError errorCode,
        bool fromCache,
        bool usedStaleCache,
        DateTimeOffset? cachedAtUtc)
    {
        State = state;
        Details = details;
        ErrorCode = errorCode;
        FromCache = fromCache;
        UsedStaleCache = usedStaleCache;
        CachedAtUtc = cachedAtUtc;
    }

    public StoreGameLookupState State { get; }

    public StoreGameDetails? Details { get; }

    public StoreGameError ErrorCode { get; }

    public bool FromCache { get; }

    /// <summary>True when the network lookup failed and older cached data is shown instead.</summary>
    public bool UsedStaleCache { get; }

    public DateTimeOffset? CachedAtUtc { get; }

    public static StoreGameLookupResult Found(StoreGameDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);
        return new StoreGameLookupResult(
            StoreGameLookupState.Found, details, StoreGameError.None, false, false, null);
    }

    public static StoreGameLookupResult Cached(StoreGameDetails details, DateTimeOffset cachedAtUtc, bool stale)
    {
        ArgumentNullException.ThrowIfNull(details);
        return new StoreGameLookupResult(
            StoreGameLookupState.Found, details, StoreGameError.None, true, stale, cachedAtUtc);
    }

    public static StoreGameLookupResult NotFound()
    {
        return new StoreGameLookupResult(
            StoreGameLookupState.NotFound, null, StoreGameError.NotFound, false, false, null);
    }

    public static StoreGameLookupResult Error(StoreGameError errorCode)
    {
        if (errorCode is StoreGameError.None or StoreGameError.NotFound)
        {
            throw new ArgumentOutOfRangeException(nameof(errorCode), "An error result needs an error code.");
        }

        return new StoreGameLookupResult(
            StoreGameLookupState.Error, null, errorCode, false, false, null);
    }
}

/// <summary>Maps the app language code to cache keys and Steam store language names.</summary>
public static class StoreGameLanguages
{
    public static string NormalizeCode(string? languageCode)
    {
        return string.Equals(languageCode?.Trim(), "tr", StringComparison.OrdinalIgnoreCase)
            ? "tr"
            : "en";
    }

    public static string ToSteamLanguage(string? languageCode)
    {
        return NormalizeCode(languageCode) == "tr" ? "turkish" : "english";
    }
}
