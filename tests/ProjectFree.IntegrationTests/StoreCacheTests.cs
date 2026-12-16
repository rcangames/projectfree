using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using ProjectFree.Domain.Store;
using ProjectFree.Infrastructure.Paths;
using ProjectFree.Infrastructure.Persistence;
using ProjectFree.Steam.Store;

namespace ProjectFree.IntegrationTests;

public sealed class StoreCacheTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task StoreCache_RoundTripsOverwritesAndSeparatesLanguages()
    {
        using var temp = new TestDirectory();
        var fixture = await DatabaseFixture.CreateAsync(temp);
        var cache = new SqliteStoreGameCache(
            fixture.ConnectionFactory,
            NullLogger<SqliteStoreGameCache>.Instance);
        var english = CreateDetails("Portal 2");
        var turkish = CreateDetails("Portal 2 (TR)");

        await cache.SetAsync(620, "en", english, Now);
        await cache.SetAsync(620, "tr", turkish, Now.AddHours(1));

        var cachedEnglish = await cache.GetAsync(620, "en");
        Assert.NotNull(cachedEnglish);
        Assert.Equal("Portal 2", cachedEnglish.Details.Name);
        Assert.Equal("en", cachedEnglish.LanguageCode);
        Assert.Equal(Now, cachedEnglish.FetchedAtUtc);
        Assert.Equal(["Valve"], cachedEnglish.Details.Developers);
        Assert.True(cachedEnglish.Details.SupportsLinux);
        Assert.Equal("$19.99", cachedEnglish.Details.PriceText);

        var cachedTurkish = await cache.GetAsync(620, "tr");
        Assert.NotNull(cachedTurkish);
        Assert.Equal("Portal 2 (TR)", cachedTurkish.Details.Name);
        Assert.Equal(Now.AddHours(1), cachedTurkish.FetchedAtUtc);

        await cache.SetAsync(620, "en", english with { Name = "Portal 2 Updated" }, Now.AddHours(2));

        var updated = await cache.GetAsync(620, "en");
        Assert.Equal("Portal 2 Updated", updated!.Details.Name);
        Assert.Equal(Now.AddHours(2), updated.FetchedAtUtc);
        Assert.Null(await cache.GetAsync(999, "en"));
        Assert.Null(await cache.GetAsync(0, "en"));
    }

    [Fact]
    public async Task StoreCache_CorruptRows_AreIgnored()
    {
        using var temp = new TestDirectory();
        var fixture = await DatabaseFixture.CreateAsync(temp);
        var cache = new SqliteStoreGameCache(
            fixture.ConnectionFactory,
            NullLogger<SqliteStoreGameCache>.Instance);

        await using (var connection = await fixture.ConnectionFactory.OpenAsync())
        await using (var command = connection.CreateCommand())
        {
            command.CommandText =
                """
                INSERT INTO store_game_cache (app_id, language_code, name, short_description, details_json, fetched_at_utc)
                VALUES (100, 'en', 'Broken JSON', '', 'not-json', $timestamp);
                INSERT INTO store_game_cache (app_id, language_code, name, short_description, details_json, fetched_at_utc)
                VALUES (101, 'en', 'Broken time', '', $json, 'not-a-date');
                """;
            command.Parameters.AddWithValue("$timestamp", Now.ToString("O"));
            command.Parameters.AddWithValue("$json", JsonSerializer.Serialize(CreateDetails("Valid JSON")));
            await command.ExecuteNonQueryAsync();
        }

        Assert.Null(await cache.GetAsync(100, "en"));
        Assert.Null(await cache.GetAsync(101, "en"));
    }

    [Fact]
    public async Task DatabaseMigration_FromVersionOne_AddsStoreCacheAndKeepsExistingData()
    {
        using var temp = new TestDirectory();
        var paths = AppPaths.Create(temp.Path);
        paths.EnsureCreated();

        await using (var connection = new SqliteConnection(
            SqliteConnectionFactory.BuildConnectionString(paths.DatabasePath)))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText =
                """
                CREATE TABLE settings (
                    key TEXT PRIMARY KEY NOT NULL CHECK (length(key) BETWEEN 1 AND 128),
                    value TEXT NOT NULL CHECK (length(value) <= 4096),
                    updated_at TEXT NOT NULL
                );
                CREATE TABLE operations (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    timestamp_utc TEXT NOT NULL,
                    level TEXT NOT NULL CHECK (level IN ('Info', 'Warning', 'Error')),
                    event_code TEXT NOT NULL CHECK (length(event_code) BETWEEN 1 AND 100),
                    detail TEXT NOT NULL DEFAULT '' CHECK (length(detail) <= 500)
                );
                INSERT INTO settings (key, value, updated_at) VALUES ('ui.theme', 'light', '2026-12-16T00:00:00.0000000+00:00');
                PRAGMA user_version = 1;
                """;
            await command.ExecuteNonQueryAsync();
        }

        var connectionFactory = new SqliteConnectionFactory(paths);
        var initializer = new DatabaseInitializer(
            paths,
            connectionFactory,
            NullLogger<DatabaseInitializer>.Instance);
        await initializer.InitializeAsync();

        await using (var connection = await connectionFactory.OpenAsync())
        await using (var command = connection.CreateCommand())
        {
            command.CommandText =
                """
                SELECT (SELECT user_version FROM pragma_user_version) AS schema_version,
                       (SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'store_game_cache') AS cache_table,
                       (SELECT value FROM settings WHERE key = 'ui.theme') AS theme;
                """;
            await using var reader = await command.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal(2, reader.GetInt32(0));
            Assert.Equal(1, reader.GetInt32(1));
            Assert.Equal("light", reader.GetString(2));
        }
    }

    [Fact]
    public async Task StoreGameService_WithSqliteCache_UsesFreshCacheThenFallsBackToStaleEntry()
    {
        using var temp = new TestDirectory();
        var fixture = await DatabaseFixture.CreateAsync(temp);
        var cache = new SqliteStoreGameCache(
            fixture.ConnectionFactory,
            NullLogger<SqliteStoreGameCache>.Instance);
        var timeProvider = new MutableTimeProvider(Now);
        var api = new MutableStoreApiClient
        {
            Handler = (_, _, _) => Task.FromResult(StoreGameApiResult.Found(CreateDetails("Portal 2")))
        };
        var service = new StoreGameService(
            api,
            cache,
            NullLogger<StoreGameService>.Instance,
            timeProvider);

        var first = await service.GetGameAsync(620, "en");
        Assert.Equal(StoreGameLookupState.Found, first.State);
        Assert.False(first.FromCache);
        Assert.Equal(1, api.CallCount);

        var second = await service.GetGameAsync(620, "en");
        Assert.Equal(StoreGameLookupState.Found, second.State);
        Assert.True(second.FromCache);
        Assert.False(second.UsedStaleCache);
        Assert.Equal(1, api.CallCount);

        timeProvider.Advance(TimeSpan.FromHours(25));
        api.Handler = (_, _, _) => Task.FromResult(StoreGameApiResult.Error(StoreGameError.Network, "offline"));

        var third = await service.GetGameAsync(620, "en");
        Assert.Equal(StoreGameLookupState.Found, third.State);
        Assert.True(third.FromCache);
        Assert.True(third.UsedStaleCache);
        Assert.Equal("Portal 2", third.Details!.Name);
        Assert.Equal(Now, third.CachedAtUtc);
        Assert.Equal(2, api.CallCount);
    }

    [Fact]
    public async Task LiveSteamStoreApi_AppDetails_WhenEnvironmentVariableIsEnabled()
    {
        if (!string.Equals(
                Environment.GetEnvironmentVariable("PROJECTFREE_LIVE_STEAM_API"),
                "1",
                StringComparison.Ordinal))
        {
            return;
        }

        using var httpClient = new HttpClient
        {
            BaseAddress = SteamStoreApiClient.BaseAddress,
            Timeout = Timeout.InfiniteTimeSpan
        };
        var client = new SteamStoreApiClient(httpClient, NullLogger<SteamStoreApiClient>.Instance);

        var result = await client.GetAppDetailsAsync(620, "english");

        Assert.Equal(StoreGameApiState.Found, result.State);
        Assert.False(string.IsNullOrWhiteSpace(result.Game?.Name));
    }

    private static StoreGameDetails CreateDetails(string name)
    {
        return new StoreGameDetails(
            620,
            name,
            "game",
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

    private sealed class MutableTimeProvider(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan duration) => _now += duration;
    }

    private sealed class MutableStoreApiClient : ProjectFree.Core.Abstractions.Store.IStoreGameApiClient
    {
        public Func<uint, string, CancellationToken, Task<StoreGameApiResult>> Handler { get; set; } =
            (_, _, _) => Task.FromResult(StoreGameApiResult.NotFound());

        public int CallCount { get; private set; }

        public Task<StoreGameApiResult> GetAppDetailsAsync(
            uint appId,
            string steamLanguage,
            CancellationToken cancellationToken = default)
        {
            CallCount++;
            return Handler(appId, steamLanguage, cancellationToken);
        }
    }
}
