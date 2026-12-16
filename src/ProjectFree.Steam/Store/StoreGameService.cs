using Microsoft.Extensions.Logging;
using ProjectFree.Core.Abstractions.Store;
using ProjectFree.Domain.Store;

namespace ProjectFree.Steam.Store;

/// <summary>
/// Resolves public game metadata from the local SQLite cache or the Steam store API.
/// Fresh cache entries avoid network calls; if the network fails, older cached data is shown
/// and marked as stale. Cache failures never hide a successful network response.
/// </summary>
public sealed class StoreGameService : IStoreGameService
{
    public static readonly TimeSpan CacheLifetime = TimeSpan.FromHours(24);

    private readonly IStoreGameApiClient _apiClient;
    private readonly IStoreGameCache _cache;
    private readonly ILogger<StoreGameService> _logger;
    private readonly TimeProvider _timeProvider;

    public StoreGameService(
        IStoreGameApiClient apiClient,
        IStoreGameCache cache,
        ILogger<StoreGameService> logger,
        TimeProvider? timeProvider = null)
    {
        _apiClient = apiClient ?? throw new ArgumentNullException(nameof(apiClient));
        _cache = cache ?? throw new ArgumentNullException(nameof(cache));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task<StoreGameLookupResult> GetGameAsync(
        uint appId,
        string languageCode,
        CancellationToken cancellationToken = default)
    {
        if (appId == 0)
        {
            return StoreGameLookupResult.Error(StoreGameError.InvalidAppId);
        }

        var language = StoreGameLanguages.NormalizeCode(languageCode);
        var now = _timeProvider.GetUtcNow();
        var cached = await TryReadCacheAsync(appId, language, cancellationToken).ConfigureAwait(false);

        if (cached is { } fresh && IsFresh(fresh.FetchedAtUtc, now))
        {
            _logger.LogDebug("Store metadata for AppID {AppId} was served from the cache.", appId);
            return StoreGameLookupResult.Cached(fresh.Details, fresh.FetchedAtUtc, stale: false);
        }

        StoreGameApiResult apiResult;
        try
        {
            apiResult = await _apiClient
                .GetAppDetailsAsync(appId, StoreGameLanguages.ToSteamLanguage(language), cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "The store lookup for AppID {AppId} failed unexpectedly.", appId);
            apiResult = StoreGameApiResult.Error(StoreGameError.Unexpected, exception.Message);
        }

        switch (apiResult.State)
        {
            case StoreGameApiState.Found when apiResult.Game is { } game:
                await TryWriteCacheAsync(appId, language, game, now, cancellationToken).ConfigureAwait(false);
                _logger.LogInformation("Store metadata for AppID {AppId} was fetched from the Steam store API.", appId);
                return StoreGameLookupResult.Found(game);

            case StoreGameApiState.NotFound:
                _logger.LogInformation("The Steam store reported no app details for AppID {AppId}.", appId);
                return StoreGameLookupResult.NotFound();

            default:
                var errorCode = apiResult.ErrorCode is StoreGameError.None or StoreGameError.NotFound
                    ? StoreGameError.Unexpected
                    : apiResult.ErrorCode;
                _logger.LogWarning(
                    "The Steam store lookup for AppID {AppId} failed with {ErrorCode}: {ErrorDetail}",
                    appId,
                    errorCode,
                    apiResult.ErrorDetail);

                if (cached is { } stale)
                {
                    return StoreGameLookupResult.Cached(stale.Details, stale.FetchedAtUtc, stale: true);
                }

                return StoreGameLookupResult.Error(errorCode);
        }
    }

    private static bool IsFresh(DateTimeOffset fetchedAtUtc, DateTimeOffset now)
    {
        var age = now - fetchedAtUtc;
        return age >= TimeSpan.Zero && age < CacheLifetime;
    }

    private async Task<StoreCachedGame?> TryReadCacheAsync(
        uint appId,
        string language,
        CancellationToken cancellationToken)
    {
        try
        {
            return await _cache.GetAsync(appId, language, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "The store cache could not be read for AppID {AppId}.", appId);
            return null;
        }
    }

    private async Task TryWriteCacheAsync(
        uint appId,
        string language,
        StoreGameDetails details,
        DateTimeOffset fetchedAtUtc,
        CancellationToken cancellationToken)
    {
        try
        {
            await _cache.SetAsync(appId, language, details, fetchedAtUtc, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "The store metadata for AppID {AppId} could not be cached.", appId);
        }
    }
}
