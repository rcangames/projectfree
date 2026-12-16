using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using ProjectFree.Core.Abstractions.Store;
using ProjectFree.Core.Localization;
using ProjectFree.Domain.Store;
using ProjectFree.Presentation.ViewModels;
using ProjectFree.Steam.Store;

namespace ProjectFree.UnitTests;

public sealed class SteamStoreApiClientTests
{
    private const string ValidJson =
        """
        {
          "620": {
            "success": true,
            "data": {
              "steam_appid": 620,
              "type": "game",
              "name": "Portal 2",
              "short_description": "&quot;Test&quot; &amp; <strong>more</strong>",
              "header_image": "https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/620/header.jpg",
              "capsule_image": "http://evil.example/capsule.jpg",
              "developers": ["Valve", "Valve"],
              "publishers": ["Valve"],
              "genres": [{ "id": "1", "description": "Action" }, { "id": "25", "description": "Adventure" }],
              "platforms": { "windows": true, "mac": false, "linux": true },
              "release_date": { "coming_soon": false, "date": "18 Apr 2011" },
              "is_free": false,
              "price_overview": { "final_formatted": "$19.99" },
              "supported_languages": "English<strong>*</strong><br>Turkish"
            }
          }
        }
        """;

    [Fact]
    public async Task GetAppDetailsAsync_ValidResponse_ParsesSanitizedDetailsAndUsesHttps()
    {
        var handler = new StubHttpMessageHandler();
        handler.EnqueueResponse(HttpStatusCode.OK, ValidJson);
        using var httpClient = CreateHttpClient(handler);
        var client = new SteamStoreApiClient(httpClient, NullLogger<SteamStoreApiClient>.Instance);

        var result = await client.GetAppDetailsAsync(620, "turkish");

        Assert.Equal(StoreGameApiState.Found, result.State);
        var game = Assert.IsType<StoreGameDetails>(result.Game);
        Assert.Equal(620u, game.AppId);
        Assert.Equal("Portal 2", game.Name);
        Assert.Equal("game", game.Type);
        Assert.Equal("\"Test\" & more", game.ShortDescription);
        Assert.Equal("https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/620/header.jpg", game.HeaderImageUrl);
        Assert.Equal(string.Empty, game.CapsuleImageUrl);
        Assert.Equal(["Valve"], game.Developers);
        Assert.Equal(["Action", "Adventure"], game.Genres);
        Assert.True(game.SupportsWindows);
        Assert.False(game.SupportsMac);
        Assert.True(game.SupportsLinux);
        Assert.Equal("18 Apr 2011", game.ReleaseDate);
        Assert.False(game.IsComingSoon);
        Assert.False(game.IsFree);
        Assert.Equal("$19.99", game.PriceText);
        Assert.Equal("English* Turkish", game.SupportedLanguages);

        var requestUri = Assert.Single(handler.Requests);
        Assert.NotNull(requestUri);
        Assert.Equal(Uri.UriSchemeHttps, requestUri.Scheme);
        Assert.Equal("store.steampowered.com", requestUri.Host);
        Assert.Equal("/api/appdetails", requestUri.AbsolutePath);
        Assert.Contains("appids=620", requestUri.Query, StringComparison.Ordinal);
        Assert.Contains("l=turkish", requestUri.Query, StringComparison.Ordinal);
        Assert.Contains("cc=us", requestUri.Query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetAppDetailsAsync_InvalidAppId_ReturnsErrorWithoutRequest()
    {
        var handler = new StubHttpMessageHandler();
        using var httpClient = CreateHttpClient(handler);
        var client = new SteamStoreApiClient(httpClient, NullLogger<SteamStoreApiClient>.Instance);

        var result = await client.GetAppDetailsAsync(0, "english");

        Assert.Equal(StoreGameApiState.Error, result.State);
        Assert.Equal(StoreGameError.InvalidAppId, result.ErrorCode);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task GetAppDetailsAsync_TransientServerErrors_RetryThenSucceed()
    {
        var handler = new StubHttpMessageHandler();
        handler.EnqueueResponse(HttpStatusCode.ServiceUnavailable);
        handler.EnqueueResponse(HttpStatusCode.OK, ValidJson);
        var delay = new RecordingDelay();
        using var httpClient = CreateHttpClient(handler);
        var client = new SteamStoreApiClient(httpClient, NullLogger<SteamStoreApiClient>.Instance, delay.DelayAsync);

        var result = await client.GetAppDetailsAsync(620, "english");

        Assert.Equal(StoreGameApiState.Found, result.State);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal([TimeSpan.FromMilliseconds(200)], delay.Delays);
    }

    [Fact]
    public async Task GetAppDetailsAsync_ServerErrorsExhausted_RetryThreeTimesAndFail()
    {
        var handler = new StubHttpMessageHandler();
        handler.EnqueueResponse(HttpStatusCode.ServiceUnavailable);
        handler.EnqueueResponse(HttpStatusCode.TooManyRequests);
        handler.EnqueueResponse(HttpStatusCode.BadGateway);
        var delay = new RecordingDelay();
        using var httpClient = CreateHttpClient(handler);
        var client = new SteamStoreApiClient(httpClient, NullLogger<SteamStoreApiClient>.Instance, delay.DelayAsync);

        var result = await client.GetAppDetailsAsync(620, "english");

        Assert.Equal(StoreGameApiState.Error, result.State);
        Assert.Equal(StoreGameError.HttpError, result.ErrorCode);
        Assert.Equal(3, handler.Requests.Count);
        Assert.Equal([TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(400)], delay.Delays);
    }

    [Fact]
    public async Task GetAppDetailsAsync_ClientError_DoesNotRetry()
    {
        var handler = new StubHttpMessageHandler();
        handler.EnqueueResponse(HttpStatusCode.NotFound);
        var delay = new RecordingDelay();
        using var httpClient = CreateHttpClient(handler);
        var client = new SteamStoreApiClient(httpClient, NullLogger<SteamStoreApiClient>.Instance, delay.DelayAsync);

        var result = await client.GetAppDetailsAsync(620, "english");

        Assert.Equal(StoreGameApiState.Error, result.State);
        Assert.Equal(StoreGameError.HttpError, result.ErrorCode);
        Assert.Single(handler.Requests);
        Assert.Empty(delay.Delays);
    }

    [Fact]
    public async Task GetAppDetailsAsync_Redirect_IsTreatedAsHttpErrorWithoutRetry()
    {
        var handler = new StubHttpMessageHandler();
        handler.EnqueueResponse(HttpStatusCode.Found);
        using var httpClient = CreateHttpClient(handler);
        var client = new SteamStoreApiClient(httpClient, NullLogger<SteamStoreApiClient>.Instance);

        var result = await client.GetAppDetailsAsync(620, "english");

        Assert.Equal(StoreGameApiState.Error, result.State);
        Assert.Equal(StoreGameError.HttpError, result.ErrorCode);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task GetAppDetailsAsync_SuccessFalse_ReturnsNotFound()
    {
        var handler = new StubHttpMessageHandler();
        handler.EnqueueResponse(HttpStatusCode.OK, """{ "999999999": { "success": false } }""");
        using var httpClient = CreateHttpClient(handler);
        var client = new SteamStoreApiClient(httpClient, NullLogger<SteamStoreApiClient>.Instance);

        var result = await client.GetAppDetailsAsync(999999999, "english");

        Assert.Equal(StoreGameApiState.NotFound, result.State);
        Assert.Equal(StoreGameError.NotFound, result.ErrorCode);
        Assert.Single(handler.Requests);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{ "620": { "success": "yes" } }""")]
    [InlineData("""{ "620": { "success": true, "data": { "steam_appid": 999, "name": "Wrong" } } }""")]
    [InlineData("""{ "620": { "success": true, "data": { "steam_appid": 620, "name": "   " } } }""")]
    [InlineData("""{ "999": { "success": true, "data": { "steam_appid": 620, "name": "Wrong key" } } }""")]
    public async Task GetAppDetailsAsync_MalformedOrMismatchedPayload_ReturnsInvalidResponse(string payload)
    {
        var handler = new StubHttpMessageHandler();
        handler.EnqueueResponse(HttpStatusCode.OK, payload);
        using var httpClient = CreateHttpClient(handler);
        var client = new SteamStoreApiClient(httpClient, NullLogger<SteamStoreApiClient>.Instance);

        var result = await client.GetAppDetailsAsync(620, "english");

        Assert.Equal(StoreGameApiState.Error, result.State);
        Assert.Equal(StoreGameError.InvalidResponse, result.ErrorCode);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task GetAppDetailsAsync_OversizedResponse_ReturnsInvalidResponseWithoutRetry()
    {
        var handler = new StubHttpMessageHandler();
        handler.Enqueue((_, _) =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(new byte[(1024 * 1024) + 1])
            };
            response.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
            return Task.FromResult(response);
        });
        using var httpClient = CreateHttpClient(handler);
        var client = new SteamStoreApiClient(httpClient, NullLogger<SteamStoreApiClient>.Instance);

        var result = await client.GetAppDetailsAsync(620, "english");

        Assert.Equal(StoreGameApiState.Error, result.State);
        Assert.Equal(StoreGameError.InvalidResponse, result.ErrorCode);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task GetAppDetailsAsync_Timeout_RetriesAndReturnsTimeout()
    {
        var handler = new StubHttpMessageHandler();
        handler.Enqueue(async (_, cancellationToken) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var delay = new RecordingDelay();
        using var httpClient = CreateHttpClient(handler);
        var client = new SteamStoreApiClient(
            httpClient,
            NullLogger<SteamStoreApiClient>.Instance,
            delay.DelayAsync,
            TimeSpan.FromMilliseconds(30));

        var result = await client.GetAppDetailsAsync(620, "english");

        Assert.Equal(StoreGameApiState.Error, result.State);
        Assert.Equal(StoreGameError.Timeout, result.ErrorCode);
        Assert.Equal(3, handler.Requests.Count);
        Assert.Equal(2, delay.Delays.Count);
    }

    [Fact]
    public async Task GetAppDetailsAsync_HttpRequestException_RetriesThenSucceeds()
    {
        var handler = new StubHttpMessageHandler();
        handler.Enqueue((_, _) => throw new HttpRequestException("offline"));
        handler.EnqueueResponse(HttpStatusCode.OK, ValidJson);
        var delay = new RecordingDelay();
        using var httpClient = CreateHttpClient(handler);
        var client = new SteamStoreApiClient(httpClient, NullLogger<SteamStoreApiClient>.Instance, delay.DelayAsync);

        var result = await client.GetAppDetailsAsync(620, "english");

        Assert.Equal(StoreGameApiState.Found, result.State);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Single(delay.Delays);
    }

    [Fact]
    public async Task GetAppDetailsAsync_CallerCancellation_Propagates()
    {
        var handler = new StubHttpMessageHandler();
        handler.Enqueue((_, cancellationToken) => Task.FromException<HttpResponseMessage>(
            new OperationCanceledException(cancellationToken)));
        using var httpClient = CreateHttpClient(handler);
        var client = new SteamStoreApiClient(httpClient, NullLogger<SteamStoreApiClient>.Instance);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => client.GetAppDetailsAsync(620, "english", cts.Token));
    }

    private static HttpClient CreateHttpClient(StubHttpMessageHandler handler)
    {
        return new HttpClient(handler, disposeHandler: false)
        {
            BaseAddress = SteamStoreApiClient.BaseAddress,
            Timeout = Timeout.InfiniteTimeSpan
        };
    }
}

public sealed class StoreGameServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task GetGameAsync_FreshCache_ReturnsCachedWithoutApiCall()
    {
        var cache = new InMemoryStoreCache();
        cache.Entries[(620u, "tr")] = new StoreCachedGame(CreateDetails(), "tr", Now.AddHours(-1));
        var api = new FakeStoreApiClient();
        var service = CreateService(api, cache, out _);

        var result = await service.GetGameAsync(620, "tr");

        Assert.Equal(StoreGameLookupState.Found, result.State);
        Assert.True(result.FromCache);
        Assert.False(result.UsedStaleCache);
        Assert.Equal(Now.AddHours(-1), result.CachedAtUtc);
        Assert.Empty(api.Calls);
    }

    [Fact]
    public async Task GetGameAsync_StaleCache_FetchesAndUpdatesCacheInRequestedLanguage()
    {
        var cache = new InMemoryStoreCache();
        cache.Entries[(620u, "tr")] = new StoreCachedGame(CreateDetails(name: "Eski"), "tr", Now.AddHours(-25));
        var api = new FakeStoreApiClient
        {
            Handler = (_, _, _) => Task.FromResult(StoreGameApiResult.Found(CreateDetails(name: "Yeni")))
        };
        var service = CreateService(api, cache, out _);

        var result = await service.GetGameAsync(620, "tr");

        Assert.Equal(StoreGameLookupState.Found, result.State);
        Assert.False(result.FromCache);
        Assert.Equal("Yeni", result.Details!.Name);
        var call = Assert.Single(api.Calls);
        Assert.Equal(620u, call.AppId);
        Assert.Equal("turkish", call.Language);
        Assert.Equal("Yeni", cache.Entries[(620u, "tr")].Details.Name);
        Assert.Equal(Now, cache.Entries[(620u, "tr")].FetchedAtUtc);
    }

    [Fact]
    public async Task GetGameAsync_CacheMissWithFoundResponse_CachesResult()
    {
        var cache = new InMemoryStoreCache();
        var api = new FakeStoreApiClient
        {
            Handler = (_, _, _) => Task.FromResult(StoreGameApiResult.Found(CreateDetails()))
        };
        var service = CreateService(api, cache, out _);

        var result = await service.GetGameAsync(620, "en");

        Assert.Equal(StoreGameLookupState.Found, result.State);
        Assert.False(result.FromCache);
        var cached = Assert.Single(cache.Entries).Value;
        Assert.Equal("en", cached.LanguageCode);
        Assert.Equal(Now, cached.FetchedAtUtc);
        Assert.Equal("english", Assert.Single(api.Calls).Language);
    }

    [Fact]
    public async Task GetGameAsync_NetworkErrorWithStaleCache_ReturnsStaleCache()
    {
        var cache = new InMemoryStoreCache();
        var cachedAt = Now.AddHours(-48);
        cache.Entries[(620u, "en")] = new StoreCachedGame(CreateDetails(), "en", cachedAt);
        var api = new FakeStoreApiClient
        {
            Handler = (_, _, _) => Task.FromResult(StoreGameApiResult.Error(StoreGameError.Network, "offline"))
        };
        var service = CreateService(api, cache, out _);

        var result = await service.GetGameAsync(620, "en");

        Assert.Equal(StoreGameLookupState.Found, result.State);
        Assert.True(result.FromCache);
        Assert.True(result.UsedStaleCache);
        Assert.Equal(cachedAt, result.CachedAtUtc);
        Assert.Single(api.Calls);
    }

    [Fact]
    public async Task GetGameAsync_NetworkErrorWithoutCache_ReturnsError()
    {
        var cache = new InMemoryStoreCache();
        var api = new FakeStoreApiClient
        {
            Handler = (_, _, _) => Task.FromResult(StoreGameApiResult.Error(StoreGameError.Network, "offline"))
        };
        var service = CreateService(api, cache, out _);

        var result = await service.GetGameAsync(620, "en");

        Assert.Equal(StoreGameLookupState.Error, result.State);
        Assert.Equal(StoreGameError.Network, result.ErrorCode);
        Assert.Null(result.Details);
        Assert.Empty(cache.Entries);
    }

    [Fact]
    public async Task GetGameAsync_ApiNotFound_DoesNotReturnStaleCache()
    {
        var cache = new InMemoryStoreCache();
        cache.Entries[(620u, "en")] = new StoreCachedGame(CreateDetails(), "en", Now.AddHours(-48));
        var api = new FakeStoreApiClient
        {
            Handler = (_, _, _) => Task.FromResult(StoreGameApiResult.NotFound())
        };
        var service = CreateService(api, cache, out _);

        var result = await service.GetGameAsync(620, "en");

        Assert.Equal(StoreGameLookupState.NotFound, result.State);
        Assert.Null(result.Details);
    }

    [Fact]
    public async Task GetGameAsync_InvalidAppId_ReturnsErrorWithoutCallingDependencies()
    {
        var cache = new InMemoryStoreCache();
        var api = new FakeStoreApiClient();
        var service = CreateService(api, cache, out _);

        var result = await service.GetGameAsync(0, "en");

        Assert.Equal(StoreGameLookupState.Error, result.State);
        Assert.Equal(StoreGameError.InvalidAppId, result.ErrorCode);
        Assert.Empty(api.Calls);
        Assert.Empty(cache.Entries);
    }

    [Fact]
    public async Task GetGameAsync_CacheFailures_DoNotHideSuccessfulApiResponse()
    {
        var cache = new InMemoryStoreCache
        {
            ReadException = new IOException("cache read failed"),
            WriteException = new IOException("cache write failed")
        };
        var api = new FakeStoreApiClient
        {
            Handler = (_, _, _) => Task.FromResult(StoreGameApiResult.Found(CreateDetails()))
        };
        var service = CreateService(api, cache, out _);

        var result = await service.GetGameAsync(620, "en");

        Assert.Equal(StoreGameLookupState.Found, result.State);
        Assert.Equal("Portal 2", result.Details!.Name);
        Assert.Empty(cache.Entries);
    }

    [Fact]
    public async Task GetGameAsync_ApiThrowsUnexpectedException_ReturnsUnexpectedError()
    {
        var cache = new InMemoryStoreCache();
        var api = new FakeStoreApiClient
        {
            Handler = (_, _, _) => throw new InvalidOperationException("boom")
        };
        var service = CreateService(api, cache, out _);

        var result = await service.GetGameAsync(620, "en");

        Assert.Equal(StoreGameLookupState.Error, result.State);
        Assert.Equal(StoreGameError.Unexpected, result.ErrorCode);
    }

    [Fact]
    public async Task GetGameAsync_Cancellation_Propagates()
    {
        var cache = new InMemoryStoreCache();
        var api = new FakeStoreApiClient
        {
            Handler = (_, _, cancellationToken) => Task.FromException<StoreGameApiResult>(
                new OperationCanceledException(cancellationToken))
        };
        var service = CreateService(api, cache, out _);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.GetGameAsync(620, "en"));
    }

    private static StoreGameService CreateService(
        FakeStoreApiClient api,
        InMemoryStoreCache cache,
        out FakeTimeProvider timeProvider)
    {
        timeProvider = new FakeTimeProvider(Now);
        return new StoreGameService(
            api,
            cache,
            NullLogger<StoreGameService>.Instance,
            timeProvider);
    }

    internal static StoreGameDetails CreateDetails(
        uint appId = 620,
        string name = "Portal 2",
        string type = "game")
    {
        return new StoreGameDetails(
            appId,
            name,
            type,
            "A puzzle game.",
            "https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/620/header.jpg",
            "https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/620/capsule.jpg",
            ["Valve"],
            ["Valve"],
            ["Action", "Adventure"],
            SupportsWindows: true,
            SupportsMac: false,
            SupportsLinux: true,
            "18 Apr 2011",
            IsComingSoon: false,
            IsFree: false,
            "$19.99",
            "English, Turkish");
    }
}

public sealed class StoreSearchViewModelTests
{
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("620a")]
    [InlineData("12345678901")]
    [InlineData("4 620")]
    public async Task SearchAsync_InvalidInput_ShowsValidationWithoutCallingService(string input)
    {
        var context = CreateViewModel();
        context.ViewModel.AppIdText = input;

        await context.ViewModel.SearchAsync();

        Assert.Equal(StoreSearchState.InvalidInput, context.ViewModel.State);
        Assert.True(context.ViewModel.HasStatus);
        Assert.False(context.ViewModel.IsFound);
        Assert.Equal("Invalid AppID", context.ViewModel.StatusTitle);
        Assert.Equal(context.Localization["Store_Invalid_Desc"], context.ViewModel.StatusDescription);
        Assert.Empty(context.Service.Calls);
    }

    [Fact]
    public async Task SearchCommand_Found_ShowsDetailsAndRefreshesLanguage()
    {
        var context = CreateViewModel();
        context.Service.Handler = (_, _, _) =>
            Task.FromResult(StoreGameLookupResult.Found(StoreGameServiceTests.CreateDetails()));
        context.ViewModel.AppIdText = " 620 ";

        await context.ViewModel.SearchCommand.ExecuteAsync();

        Assert.Equal(StoreSearchState.Found, context.ViewModel.State);
        Assert.True(context.ViewModel.IsFound);
        Assert.False(context.ViewModel.HasStatus);
        Assert.Equal("Portal 2", context.ViewModel.Name);
        Assert.Equal("AppID 620", context.ViewModel.AppIdBadgeText);
        Assert.Equal("Game", context.ViewModel.TypeText);
        Assert.Equal("Valve", context.ViewModel.DevelopersText);
        Assert.Equal("Valve", context.ViewModel.PublishersText);
        Assert.Equal("Action, Adventure", context.ViewModel.GenresText);
        Assert.Equal("Windows · Linux", context.ViewModel.PlatformsText);
        Assert.Equal("18 Apr 2011", context.ViewModel.ReleaseDateText);
        Assert.Equal("$19.99", context.ViewModel.PriceText);
        Assert.Equal("English, Turkish", context.ViewModel.SupportedLanguagesText);
        Assert.Equal("Steam Store API", context.ViewModel.SourceText);
        Assert.True(context.ViewModel.HasHeaderImage);
        Assert.True(context.ViewModel.HasShortDescription);
        Assert.False(context.ViewModel.IsOfflineFallback);
        Assert.False(context.ViewModel.HasCachedAt);
        var call = Assert.Single(context.Service.Calls);
        Assert.Equal(620u, call.AppId);
        Assert.Equal("en", call.Language);

        context.Localization.SetLanguage("tr");

        Assert.Equal("Oyun", context.ViewModel.TypeText);
        Assert.Equal("Windows · Linux", context.ViewModel.PlatformsText);
        Assert.Equal("Steam Mağaza API'si", context.ViewModel.SourceText);
        Assert.Equal("Portal 2", context.ViewModel.Name);
    }

    [Fact]
    public async Task SearchAsync_FreshCache_ShowsLocalCacheSource()
    {
        var context = CreateViewModel();
        var cachedAt = new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
        context.Service.Handler = (_, _, _) =>
            Task.FromResult(StoreGameLookupResult.Cached(StoreGameServiceTests.CreateDetails(), cachedAt, stale: false));
        context.ViewModel.AppIdText = "620";

        await context.ViewModel.SearchAsync();

        Assert.Equal(StoreSearchState.Found, context.ViewModel.State);
        Assert.Equal("Local cache", context.ViewModel.SourceText);
        Assert.False(context.ViewModel.IsOfflineFallback);
        Assert.True(context.ViewModel.HasCachedAt);
        Assert.Contains("Cached:", context.ViewModel.FetchedAtText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchAsync_StaleCache_ShowsOfflineSourceAndFallbackState()
    {
        var context = CreateViewModel();
        context.Service.Handler = (_, _, _) =>
            Task.FromResult(StoreGameLookupResult.Cached(
                StoreGameServiceTests.CreateDetails(),
                new DateTimeOffset(2026, 12, 10, 10, 0, 0, TimeSpan.Zero),
                stale: true));
        context.ViewModel.AppIdText = "620";

        await context.ViewModel.SearchAsync();

        Assert.Equal(StoreSearchState.Found, context.ViewModel.State);
        Assert.Equal("Local cache (offline)", context.ViewModel.SourceText);
        Assert.True(context.ViewModel.IsOfflineFallback);
        Assert.True(context.ViewModel.HasCachedAt);
    }

    [Fact]
    public async Task SearchAsync_NotFound_ShowsNotFoundMessageWithAppId()
    {
        var context = CreateViewModel();
        context.Service.Handler = (_, _, _) => Task.FromResult(StoreGameLookupResult.NotFound());
        context.ViewModel.AppIdText = "730";

        await context.ViewModel.SearchAsync();

        Assert.Equal(StoreSearchState.NotFound, context.ViewModel.State);
        Assert.True(context.ViewModel.HasStatus);
        Assert.False(context.ViewModel.IsFound);
        Assert.Equal("Game not found", context.ViewModel.StatusTitle);
        Assert.Contains("730", context.ViewModel.StatusDescription, StringComparison.Ordinal);
        Assert.Equal(string.Empty, context.ViewModel.Name);
    }

    [Theory]
    [InlineData(StoreGameError.Timeout, "Store_Error_Timeout")]
    [InlineData(StoreGameError.Network, "Store_Error_Network")]
    [InlineData(StoreGameError.HttpError, "Store_Error_Http")]
    [InlineData(StoreGameError.InvalidResponse, "Store_Error_InvalidResponse")]
    [InlineData(StoreGameError.Unexpected, "Store_Error_Unexpected")]
    public async Task SearchAsync_Errors_MapToLocalizedMessages(StoreGameError errorCode, string expectedKey)
    {
        var context = CreateViewModel();
        context.Service.Handler = (_, _, _) => Task.FromResult(StoreGameLookupResult.Error(errorCode));
        context.ViewModel.AppIdText = "620";

        await context.ViewModel.SearchAsync();

        Assert.Equal(StoreSearchState.Error, context.ViewModel.State);
        Assert.True(context.ViewModel.HasStatus);
        Assert.False(context.ViewModel.IsFound);
        Assert.Equal("Game information could not be loaded", context.ViewModel.StatusTitle);
        Assert.Equal(context.Localization[expectedKey], context.ViewModel.StatusDescription);
    }

    [Fact]
    public async Task SearchAsync_ServiceThrows_ShowsUnexpectedErrorWithoutThrowing()
    {
        var context = CreateViewModel();
        context.Service.Handler = (_, _, _) => throw new InvalidOperationException("boom");
        context.ViewModel.AppIdText = "620";

        await context.ViewModel.SearchAsync();

        Assert.Equal(StoreSearchState.Error, context.ViewModel.State);
        Assert.Equal(context.Localization["Store_Error_Unexpected"], context.ViewModel.StatusDescription);
    }

    [Fact]
    public async Task SearchAsync_MinimalDetails_UsesNotSpecifiedFallbacks()
    {
        var context = CreateViewModel();
        var details = new StoreGameDetails(
            10,
            "Minimal",
            "other",
            string.Empty,
            string.Empty,
            string.Empty,
            [],
            [],
            [],
            SupportsWindows: false,
            SupportsMac: false,
            SupportsLinux: false,
            string.Empty,
            IsComingSoon: false,
            IsFree: true,
            string.Empty,
            string.Empty);
        context.Service.Handler = (_, _, _) => Task.FromResult(StoreGameLookupResult.Found(details));
        context.ViewModel.AppIdText = "10";

        await context.ViewModel.SearchAsync();

        Assert.Equal(StoreSearchState.Found, context.ViewModel.State);
        Assert.Equal("Not specified", context.ViewModel.DevelopersText);
        Assert.Equal("Not specified", context.ViewModel.PublishersText);
        Assert.Equal("Not specified", context.ViewModel.GenresText);
        Assert.Equal("Not specified", context.ViewModel.PlatformsText);
        Assert.Equal("Not specified", context.ViewModel.ReleaseDateText);
        Assert.Equal("Free", context.ViewModel.PriceText);
        Assert.Equal("Not specified", context.ViewModel.SupportedLanguagesText);
        Assert.False(context.ViewModel.HasHeaderImage);
        Assert.False(context.ViewModel.HasShortDescription);
        Assert.Equal("other", context.ViewModel.TypeText);
    }

    [Fact]
    public async Task SearchCommand_LoadingState_DisablesReentry()
    {
        var context = CreateViewModel();
        var completion = new TaskCompletionSource<StoreGameLookupResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        context.Service.Handler = (_, _, _) => completion.Task;
        context.ViewModel.AppIdText = "620";

        var firstRun = context.ViewModel.SearchCommand.ExecuteAsync();
        Assert.Equal(StoreSearchState.Loading, context.ViewModel.State);
        Assert.True(context.ViewModel.IsLoading);
        Assert.False(context.ViewModel.SearchCommand.CanExecute(null));

        await context.ViewModel.SearchCommand.ExecuteAsync();
        Assert.Single(context.Service.Calls);

        completion.SetResult(StoreGameLookupResult.Cached(
            StoreGameServiceTests.CreateDetails(),
            new DateTimeOffset(2026, 12, 16, 9, 0, 0, TimeSpan.Zero),
            stale: false));
        await firstRun;

        Assert.Equal(StoreSearchState.Found, context.ViewModel.State);
        Assert.True(context.ViewModel.SearchCommand.CanExecute(null));
    }

    private static StoreViewModelContext CreateViewModel()
    {
        var localization = new LocalizationService();
        localization.SetLanguage("en");
        var service = new FakeStoreGameService();
        var viewModel = new StoreSearchViewModel(
            service,
            localization,
            NullLogger<StoreSearchViewModel>.Instance);
        return new StoreViewModelContext(viewModel, service, localization);
    }

    private sealed record StoreViewModelContext(
        StoreSearchViewModel ViewModel,
        FakeStoreGameService Service,
        LocalizationService Localization);
}

internal sealed class StubHttpMessageHandler : HttpMessageHandler
{
    private readonly Queue<Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>> _handlers = new();

    public List<Uri?> Requests { get; } = [];

    public void Enqueue(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler)
    {
        _handlers.Enqueue(handler);
    }

    public void Enqueue(Func<HttpRequestMessage, HttpResponseMessage> handler)
    {
        _handlers.Enqueue((request, _) => Task.FromResult(handler(request)));
    }

    public void EnqueueResponse(HttpStatusCode statusCode, string? json = null)
    {
        _handlers.Enqueue((_, _) =>
        {
            var response = new HttpResponseMessage(statusCode);
            if (json is not null)
            {
                response.Content = new StringContent(json, Encoding.UTF8, "application/json");
            }

            return Task.FromResult(response);
        });
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request.RequestUri);
        if (_handlers.Count == 0)
        {
            throw new InvalidOperationException("No HTTP response was configured.");
        }

        var handler = _handlers.Count > 1 ? _handlers.Dequeue() : _handlers.Peek();
        return handler(request, cancellationToken);
    }
}

internal sealed class RecordingDelay
{
    public List<TimeSpan> Delays { get; } = [];

    public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Delays.Add(delay);
        return Task.CompletedTask;
    }
}

internal sealed class FakeTimeProvider(DateTimeOffset now) : TimeProvider
{
    private DateTimeOffset _now = now;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan duration) => _now += duration;
}

internal sealed class FakeStoreApiClient : IStoreGameApiClient
{
    public Func<uint, string, CancellationToken, Task<StoreGameApiResult>> Handler { get; set; } =
        (_, _, _) => Task.FromResult(StoreGameApiResult.NotFound());

    public List<(uint AppId, string Language)> Calls { get; } = [];

    public Task<StoreGameApiResult> GetAppDetailsAsync(
        uint appId,
        string steamLanguage,
        CancellationToken cancellationToken = default)
    {
        Calls.Add((appId, steamLanguage));
        return Handler(appId, steamLanguage, cancellationToken);
    }
}

internal sealed class InMemoryStoreCache : IStoreGameCache
{
    public Dictionary<(uint AppId, string Language), StoreCachedGame> Entries { get; } = [];

    public Exception? ReadException { get; set; }

    public Exception? WriteException { get; set; }

    public Task<StoreCachedGame?> GetAsync(uint appId, string languageCode, CancellationToken cancellationToken = default)
    {
        if (ReadException is not null)
        {
            return Task.FromException<StoreCachedGame?>(ReadException);
        }

        Entries.TryGetValue((appId, StoreGameLanguages.NormalizeCode(languageCode)), out var entry);
        return Task.FromResult(entry);
    }

    public Task SetAsync(
        uint appId,
        string languageCode,
        StoreGameDetails details,
        DateTimeOffset fetchedAtUtc,
        CancellationToken cancellationToken = default)
    {
        if (WriteException is not null)
        {
            return Task.FromException(WriteException);
        }

        Entries[(appId, StoreGameLanguages.NormalizeCode(languageCode))] =
            new StoreCachedGame(details, StoreGameLanguages.NormalizeCode(languageCode), fetchedAtUtc);
        return Task.CompletedTask;
    }
}

internal sealed class FakeStoreGameService : IStoreGameService
{
    public Func<uint, string, CancellationToken, Task<StoreGameLookupResult>> Handler { get; set; } =
        (_, _, _) => Task.FromResult(StoreGameLookupResult.NotFound());

    public List<(uint AppId, string Language)> Calls { get; } = [];

    public Task<StoreGameLookupResult> GetGameAsync(
        uint appId,
        string languageCode,
        CancellationToken cancellationToken = default)
    {
        Calls.Add((appId, languageCode));
        return Handler(appId, languageCode, cancellationToken);
    }
}
