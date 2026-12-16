using System.Globalization;
using Microsoft.Extensions.Logging.Abstractions;
using ProjectFree.Core.Services;
using ProjectFree.Domain.Operations;
using ProjectFree.Domain.Preferences;
using ProjectFree.Infrastructure.Paths;
using ProjectFree.Infrastructure.Persistence;

namespace ProjectFree.IntegrationTests;

public sealed class DatabaseTests
{
    [Fact]
    public async Task InitializeAsync_CreatesSchemaAtExpectedVersion()
    {
        using var temp = new TestDirectory();
        var fixture = await DatabaseFixture.CreateAsync(temp);

        Assert.True(File.Exists(fixture.Paths.DatabasePath));

        await using var connection = await fixture.ConnectionFactory.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT (SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name IN ('settings', 'operations', 'store_game_cache'))
                AS table_count,
                (SELECT user_version FROM pragma_user_version) AS schema_version;
            """;
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(3, reader.GetInt32(0));
        Assert.Equal(2, reader.GetInt32(1));
    }

    [Fact]
    public async Task InitializeAsync_CalledTwice_PreservesExistingData()
    {
        using var temp = new TestDirectory();
        var fixture = await DatabaseFixture.CreateAsync(temp);
        await fixture.Settings.SetAsync("ui.theme", "light");

        await fixture.Initializer.InitializeAsync();

        Assert.Equal("light", await fixture.Settings.GetAsync("ui.theme"));
    }

    [Fact]
    public async Task InitializeAsync_CorruptDatabase_PreservesFileAndCreatesWorkingDatabase()
    {
        using var temp = new TestDirectory();
        var paths = AppPaths.Create(temp.Path);
        paths.EnsureCreated();
        const string corruptContent = "this is definitely not a SQLite database";
        await File.WriteAllTextAsync(paths.DatabasePath, corruptContent);

        var fixture = await DatabaseFixture.CreateAsync(temp);

        var preserved = Assert.Single(Directory.GetFiles(paths.RootDirectory, "projectfree.db.corrupt-*"));
        Assert.Equal(corruptContent, await File.ReadAllTextAsync(preserved));

        await fixture.Settings.SetAsync("ui.language", "tr");
        Assert.Equal("tr", await fixture.Settings.GetAsync("ui.language"));
    }

    [Fact]
    public async Task InitializeAsync_DatabaseFromNewerAppVersion_IsRejectedWithoutChanges()
    {
        using var temp = new TestDirectory();
        var fixture = await DatabaseFixture.CreateAsync(temp);

        await using (var connection = await fixture.ConnectionFactory.OpenAsync())
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "PRAGMA user_version = 99;";
            await command.ExecuteNonQueryAsync();
        }

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Initializer.InitializeAsync());
        Assert.Contains("99", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SettingsStore_SetGetOverwriteAndMissingKey()
    {
        using var temp = new TestDirectory();
        var fixture = await DatabaseFixture.CreateAsync(temp);

        Assert.Null(await fixture.Settings.GetAsync("missing.key"));

        await fixture.Settings.SetAsync("ui.theme", "dark");
        await fixture.Settings.SetAsync("ui.theme", "light");

        Assert.Equal("light", await fixture.Settings.GetAsync("ui.theme"));
    }

    [Fact]
    public async Task SettingsStore_RejectsEmptyKeyAndOversizedValue()
    {
        using var temp = new TestDirectory();
        var fixture = await DatabaseFixture.CreateAsync(temp);

        await Assert.ThrowsAsync<ArgumentException>(() => fixture.Settings.SetAsync(" ", "value"));
        await Assert.ThrowsAsync<ArgumentException>(() => fixture.Settings.SetAsync("key", new string('x', 4097)));
    }

    [Fact]
    public async Task OperationStore_ReturnsNewestFirstAndHonorsLimit()
    {
        using var temp = new TestDirectory();
        var fixture = await DatabaseFixture.CreateAsync(temp);
        var baseTime = new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

        await fixture.Operations.AddAsync(OperationLevel.Info, OperationEvents.AppStarted, null, baseTime);
        await fixture.Operations.AddAsync(OperationLevel.Warning, OperationEvents.SteamNotFound, null, baseTime.AddMinutes(1));
        await fixture.Operations.AddAsync(OperationLevel.Error, OperationEvents.SteamError, "detail", baseTime.AddMinutes(2));

        var recent = await fixture.Operations.GetRecentAsync(2);

        Assert.Equal(2, recent.Count);
        Assert.Equal(OperationEvents.SteamError, recent[0].EventCode);
        Assert.Equal(OperationLevel.Error, recent[0].Level);
        Assert.Equal("detail", recent[0].Detail);
        Assert.Equal(baseTime.AddMinutes(2), recent[0].TimestampUtc);
        Assert.Equal(OperationEvents.SteamNotFound, recent[1].EventCode);
        Assert.Equal(OperationLevel.Warning, recent[1].Level);
    }

    [Fact]
    public async Task OperationStore_TruncatesLongDetailAndValidatesArguments()
    {
        using var temp = new TestDirectory();
        var fixture = await DatabaseFixture.CreateAsync(temp);

        await fixture.Operations.AddAsync(OperationLevel.Info, OperationEvents.SteamFound, new string('d', 700));

        var record = Assert.Single(await fixture.Operations.GetRecentAsync(1));
        Assert.Equal(500, record.Detail.Length);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => fixture.Operations.GetRecentAsync(0));
        await Assert.ThrowsAsync<ArgumentException>(() => fixture.Operations.AddAsync(OperationLevel.Info, " "));
    }

    [Fact]
    public async Task UserPreferencesService_RoundTripsThroughSqlite()
    {
        using var temp = new TestDirectory();
        var fixture = await DatabaseFixture.CreateAsync(temp);
        var service = new UserPreferencesService(fixture.Settings);
        var steamPath = Path.GetFullPath(Path.Combine(temp.Path, "Steam"));

        await service.SaveThemeAsync(AppTheme.Light);
        await service.SaveAccentAsync("#8b5cf6");
        await service.SaveLanguageAsync("en");
        await service.SaveLastSteamPathAsync(steamPath);

        var loaded = await new UserPreferencesService(fixture.Settings).LoadAsync();

        Assert.Equal(AppTheme.Light, loaded.Theme);
        Assert.Equal("#8B5CF6", loaded.AccentColorHex);
        Assert.Equal("en", loaded.LanguageCode);
        Assert.Equal(steamPath, loaded.LastSteamPath);
    }
}

public sealed class DatabaseFixture
{
    private DatabaseFixture(
        AppPaths paths,
        SqliteConnectionFactory connectionFactory,
        DatabaseInitializer initializer,
        SqliteSettingsStore settings,
        SqliteOperationLogStore operations)
    {
        Paths = paths;
        ConnectionFactory = connectionFactory;
        Initializer = initializer;
        Settings = settings;
        Operations = operations;
    }

    public AppPaths Paths { get; }

    public SqliteConnectionFactory ConnectionFactory { get; }

    public DatabaseInitializer Initializer { get; }

    public SqliteSettingsStore Settings { get; }

    public SqliteOperationLogStore Operations { get; }

    public static async Task<DatabaseFixture> CreateAsync(TestDirectory temp)
    {
        var paths = AppPaths.Create(temp.Path);
        paths.EnsureCreated();
        var connectionFactory = new SqliteConnectionFactory(paths);
        var initializer = new DatabaseInitializer(
            paths,
            connectionFactory,
            NullLogger<DatabaseInitializer>.Instance);
        await initializer.InitializeAsync();

        return new DatabaseFixture(
            paths,
            connectionFactory,
            initializer,
            new SqliteSettingsStore(connectionFactory),
            new SqliteOperationLogStore(connectionFactory));
    }
}
