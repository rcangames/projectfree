using Microsoft.Extensions.Logging.Abstractions;
using ProjectFree.Domain.Operations;
using ProjectFree.Infrastructure.Paths;
using ProjectFree.Infrastructure.Persistence;
using ProjectFree.Steam.Libraries;
using ProjectFree.Steam.Vdf;

namespace ProjectFree.SecurityTests;

public sealed class SteamPathSecurityTests
{
    [Theory]
    [InlineData("Steam")]
    [InlineData("relative/path")]
    [InlineData("C:Steam")]
    [InlineData(@"..\Steam")]
    [InlineData(@"C:\Steam\..\Windows")]
    [InlineData(@"C:\Steam\..\..\Users")]
    [InlineData("/opt/../etc")]
    [InlineData(" ")]
    [InlineData("")]
    public void TryNormalize_RejectsRelativeAndTraversalPaths(string rawPath)
    {
        Assert.False(SteamPathValidator.TryNormalize(rawPath, out _));
    }

    [Fact]
    public void TryNormalize_RejectsNullByteControlCharactersAndOverlongPaths()
    {
        Assert.False(SteamPathValidator.TryNormalize("C:\\Steam\0evil", out _));
        Assert.False(SteamPathValidator.TryNormalize("C:\\Steam\tLibrary", out _));
        Assert.False(SteamPathValidator.TryNormalize(@"C:\" + new string('a', SteamPathValidator.MaxPathLength), out _));
        Assert.False(SteamPathValidator.TryNormalize(null, out _));
    }

    [Fact]
    public void TryNormalize_AcceptsAndNormalizesAbsoluteWindowsUncAndUnixPaths()
    {
        Assert.True(SteamPathValidator.TryNormalize("C:/Program Files/Steam/", out var drivePath));
        Assert.Equal(@"C:\Program Files\Steam", drivePath);

        Assert.True(SteamPathValidator.TryNormalize(@"c:\Steam\\Library\.\Games\", out var mixedPath));
        Assert.Equal(@"C:\Steam\Library\Games", mixedPath);

        Assert.True(SteamPathValidator.TryNormalize(@"\\server\share\Steam\", out var uncPath));
        Assert.Equal(@"\\server\share\Steam", uncPath);

        Assert.True(SteamPathValidator.TryNormalize("/opt/steam/", out var unixPath));
        Assert.Equal("/opt/steam", unixPath);
    }

    [Fact]
    public void TryNormalize_RejectsIncompleteUncPaths()
    {
        Assert.False(SteamPathValidator.TryNormalize(@"\\server", out _));
        Assert.False(SteamPathValidator.TryNormalize("//server/share", out _));
    }

    [Fact]
    public void LibraryFoldersParser_DropsTraversalEntriesFromUntrustedVdf()
    {
        const string vdf = """
            "libraryfolders"
            {
                "0" { "path" "C:\\Steam\\..\\..\\Windows" }
                "1" { "path" "/etc/../root" }
                "2" { "path" "..\\outside" }
                "3" { "path" ".." }
            }
            """;

        Assert.Empty(LibraryFoldersParser.Parse(vdf));
    }

    [Fact]
    public void VdfParser_NeverExecutesOrEvaluatesContent()
    {
        // Script-like text is plain data. It must not run, and a malformed structure is rejected.
        const string vdf = """
            "libraryfolders"
            {
                "0" { "path" "os.execute('calc.exe')" }
            }
            """;

        var roots = VdfParser.Parse(vdf);
        var root = Assert.Single(roots);
        Assert.Equal("os.execute('calc.exe')", root.Children![0].Children![0].Value);
    }

    [Fact]
    public void AppPaths_RejectsRelativeRootAndAcceptsAbsoluteRoot()
    {
        Assert.Throws<ArgumentException>(() => AppPaths.Create("relative-folder"));
        Assert.Throws<ArgumentException>(() => AppPaths.Create(" "));

        using var temp = new TestDirectory();
        var paths = AppPaths.Create(temp.Path + Path.DirectorySeparatorChar);
        Assert.Equal(Path.GetFullPath(temp.Path), paths.RootDirectory);
        Assert.Equal(Path.Combine(paths.RootDirectory, "projectfree.db"), paths.DatabasePath);
    }
}

public sealed class SqliteInjectionTests
{
    [Fact]
    public async Task ParameterizedQueries_TreatSqlInjectionTextAsPlainData()
    {
        using var temp = new TestDirectory();
        var paths = AppPaths.Create(temp.Path);
        paths.EnsureCreated();
        var connectionFactory = new SqliteConnectionFactory(paths);
        var initializer = new DatabaseInitializer(paths, connectionFactory, NullLogger<DatabaseInitializer>.Instance);
        await initializer.InitializeAsync();

        var settings = new SqliteSettingsStore(connectionFactory);
        var operations = new SqliteOperationLogStore(connectionFactory);
        const string injectedKey = "x'); DROP TABLE settings;--";
        const string injectedValue = "'; DELETE FROM operations; --";
        const string injectedEvent = "evt'); DROP TABLE operations;--";

        await settings.SetAsync(injectedKey, injectedValue);
        await operations.AddAsync(OperationLevel.Info, injectedEvent, injectedValue);

        Assert.Equal(injectedValue, await settings.GetAsync(injectedKey));
        var record = Assert.Single(await operations.GetRecentAsync(10));
        Assert.Equal(injectedEvent, record.EventCode);
        Assert.Equal(injectedValue, record.Detail);

        await using var connection = await connectionFactory.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name IN ('settings', 'operations');";
        Assert.Equal(2L, (long)(await command.ExecuteScalarAsync() ?? 0L));
    }
}
