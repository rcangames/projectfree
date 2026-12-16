using ProjectFree.Domain.Store;

namespace ProjectFree.Core.Abstractions.Store;

/// <summary>Reads and writes cached public store metadata by AppID and language.</summary>
public interface IStoreGameCache
{
    Task<StoreCachedGame?> GetAsync(uint appId, string languageCode, CancellationToken cancellationToken = default);

    Task SetAsync(
        uint appId,
        string languageCode,
        StoreGameDetails details,
        DateTimeOffset fetchedAtUtc,
        CancellationToken cancellationToken = default);
}

/// <summary>Fetches public game metadata from the Steam store API.</summary>
public interface IStoreGameApiClient
{
    Task<StoreGameApiResult> GetAppDetailsAsync(
        uint appId,
        string steamLanguage,
        CancellationToken cancellationToken = default);
}

/// <summary>Resolves game metadata from cache or the public Steam store API.</summary>
public interface IStoreGameService
{
    Task<StoreGameLookupResult> GetGameAsync(
        uint appId,
        string languageCode,
        CancellationToken cancellationToken = default);
}
