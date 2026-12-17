using Microsoft.Extensions.Logging.Abstractions;
using ProjectFree.Core.Abstractions.Library;
using ProjectFree.Core.Localization;
using ProjectFree.Domain.Library;
using ProjectFree.Domain.Steam;
using ProjectFree.Library;
using ProjectFree.Library.Manifests;
using ProjectFree.Presentation.Services;
using ProjectFree.Presentation.ViewModels;

namespace ProjectFree.UnitTests;

public sealed class AppManifestParserTests
{
    [Theory]
    [InlineData("appmanifest_440.acf", 440u)]
    [InlineData("APPMANIFEST_620.ACF", 620u)]
    [InlineData("appmanifest_0.acf", 0u)]
    [InlineData("appmanifest_abc.acf", 0u)]
    [InlineData("appmanifest_440.txt", 0u)]
    [InlineData("other_440.acf", 0u)]
    public void TryGetAppIdFromFileName_AcceptsOnlyValidManifestNames(string fileName, uint expected)
    {
        var parsed = AppManifestParser.TryGetAppIdFromFileName(fileName, out var appId);

        if (expected == 0)
        {
            Assert.False(parsed);
        }
        else
        {
            Assert.True(parsed);
            Assert.Equal(expected, appId);
        }
    }

    [Fact]
    public void TryParse_ValidManifest_ReadsFieldsAndBuildsInstallDirectory()
    {
        const string content = """
            "AppState"
            {
                "appid"       "440"
                "name"        "Team Fortress 2"
                "installdir"  "Team Fortress 2"
                "SizeOnDisk"  "32212254720"
                "StateFlags"  "4"
                "LastUpdated" "1700000000"
                "UserConfig"  { "language" "turkish" }
            }
            """;

        var parsed = AppManifestParser.TryParse(content, 440, @"C:\Steam", out var game, out var error);

        Assert.True(parsed, error);
        var parsedGame = Assert.IsType<InstalledGame>(game);
        Assert.Equal(440u, parsedGame.AppId);
        Assert.Equal("Team Fortress 2", parsedGame.Name);
        Assert.Equal(@"C:\Steam", parsedGame.LibraryPath);
        Assert.Equal(Path.Combine(@"C:\Steam", "steamapps", "common", "Team Fortress 2"), parsedGame.InstallDirectory);
        Assert.Equal(32_212_254_720, parsedGame.SizeOnDiskBytes);
        Assert.Equal(GameInstallState.Installed, parsedGame.InstallState);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1_700_000_000), parsedGame.LastUpdatedUtc);
    }

    [Theory]
    [InlineData("6", GameInstallState.NeedsUpdate)]
    [InlineData("4", GameInstallState.Installed)]
    [InlineData("32", GameInstallState.Incomplete)]
    [InlineData("36", GameInstallState.Incomplete)]
    [InlineData("0", GameInstallState.Incomplete)]
    public void TryParse_StateFlags_MapToInstallState(string flags, GameInstallState expected)
    {
        var content = CreateManifest("440", "Game", "GameDir", flags: flags);

        var parsed = AppManifestParser.TryParse(content, 440, "/opt/steam", out var game, out var error);

        Assert.True(parsed, error);
        Assert.Equal(expected, game!.InstallState);
    }

    [Theory]
    [InlineData(@"..\Windows")]
    [InlineData("../outside")]
    [InlineData("sub/directory")]
    [InlineData(@"C:\Windows")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("bad:name")]
    [InlineData("")]
    public void TryParse_RejectsUnsafeInstallDirectories(string installDirectory)
    {
        var content = CreateManifest("440", "Game", installDirectory);

        var parsed = AppManifestParser.TryParse(content, 440, @"C:\Steam", out var game, out var error);

        Assert.False(parsed);
        Assert.Null(game);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Fact]
    public void TryParse_RejectsAppIdMismatchMissingNameAndBrokenVdf()
    {
        Assert.False(AppManifestParser.TryParse(
            CreateManifest("440", "Game", "GameDir"), 620, @"C:\Steam", out _, out var mismatchError));
        Assert.False(string.IsNullOrWhiteSpace(mismatchError));

        Assert.False(AppManifestParser.TryParse(
            CreateManifest("440", "   ", "GameDir"), 440, @"C:\Steam", out _, out _));

        Assert.False(AppManifestParser.TryParse(
            "\"AppState\" { \"appid\" \"440\"", 440, @"C:\Steam", out _, out _));

        Assert.False(AppManifestParser.TryParse(
            "\"Other\" { \"appid\" \"440\" }", 440, @"C:\Steam", out _, out _));

        Assert.False(AppManifestParser.TryParse(
            CreateManifest("440", "Game", "GameDir"), 440, "relative\\steam", out _, out _));
    }

    [Fact]
    public void TryParse_ClampsSizeAboveLongMaxAndTreatsInvalidValuesAsZero()
    {
        var clampedContent = CreateManifest("440", "Game", "GameDir", size: "9223372036854775808", updated: "not-a-number");
        Assert.True(AppManifestParser.TryParse(clampedContent, 440, "/opt/steam", out var clamped, out var clampedError), clampedError);
        Assert.Equal(long.MaxValue, clamped!.SizeOnDiskBytes);
        Assert.Null(clamped.LastUpdatedUtc);

        var overflowContent = CreateManifest("440", "Game", "GameDir", size: "99999999999999999999999");
        Assert.True(AppManifestParser.TryParse(overflowContent, 440, "/opt/steam", out var overflow, out var overflowError), overflowError);
        Assert.Equal(0, overflow!.SizeOnDiskBytes);
    }

    private static string CreateManifest(
        string appId,
        string name,
        string installDirectory,
        string size = "1024",
        string flags = "4",
        string updated = "1700000000")
    {
        return $$"""
            "AppState"
            {
                "appid"       "{{appId}}"
                "name"        "{{name}}"
                "installdir"  "{{installDirectory.Replace("\\", "\\\\")}}"
                "SizeOnDisk"  "{{size}}"
                "StateFlags"  "{{flags}}"
                "LastUpdated" "{{updated}}"
            }
            """;
    }
}

public sealed class GameLibraryServiceTests
{
    [Fact]
    public async Task ScanAsync_RealLibraries_ReadsValidManifestsAndSkipsInvalidOrDuplicateOnes()
    {
        using var temp = new TestDirectory();
        var firstLibrary = temp.CreateDirectory("Steam");
        var secondLibrary = temp.CreateDirectory("SteamLibrary2");
        var firstSteamApps = Path.Combine(firstLibrary, "steamapps");
        var secondSteamApps = Path.Combine(secondLibrary, "steamapps");
        Directory.CreateDirectory(firstSteamApps);
        Directory.CreateDirectory(secondSteamApps);
        Directory.CreateDirectory(Path.Combine(firstLibrary, "steamapps", "common", "Team Fortress 2"));
        Directory.CreateDirectory(Path.Combine(secondLibrary, "steamapps", "common", "Half-Life 2"));
        Directory.CreateDirectory(Path.Combine(firstLibrary, "steamapps", "common", "Portal 2"));
        await File.WriteAllTextAsync(
            Path.Combine(firstLibrary, "steamapps", "common", "Team Fortress 2", "readme.txt"),
            "game files");
        await File.WriteAllTextAsync(
            Path.Combine(secondLibrary, "steamapps", "common", "Half-Life 2", "readme.txt"),
            "game files");
        await File.WriteAllTextAsync(
            Path.Combine(firstLibrary, "steamapps", "common", "Portal 2", "readme.txt"),
            "game files");

        await File.WriteAllTextAsync(
            Path.Combine(firstSteamApps, "appmanifest_440.acf"),
            Manifest("440", "Team Fortress 2", "Team Fortress 2", "1073741824", "4"));
        await File.WriteAllTextAsync(
            Path.Combine(firstSteamApps, "appmanifest_620.acf"),
            Manifest("620", "Portal 2", "Portal 2", "12884901888", "6"));
        await File.WriteAllTextAsync(
            Path.Combine(firstSteamApps, "appmanifest_100.acf"),
            Manifest("100", "Broken", "../outside", "512", "4"));
        await File.WriteAllTextAsync(
            Path.Combine(firstSteamApps, "appmanifest_777.acf"),
            "\"AppState\" { \"appid\" \"777\" \"name\" \"No Install Dir\" }");
        await File.WriteAllTextAsync(
            Path.Combine(secondSteamApps, "appmanifest_440.acf"),
            Manifest("440", "Duplicate Team Fortress 2", "TF2Copy", "1073741824", "4"));
        await File.WriteAllTextAsync(
            Path.Combine(secondSteamApps, "appmanifest_730.acf"),
            Manifest("730", "Counter-Strike 2", "cs2", "53687091200", "36"));
        await File.WriteAllTextAsync(
            Path.Combine(secondSteamApps, "appmanifest_200.acf"),
            Manifest("200", "Half-Life 2", "Half-Life 2", "4294967296", "4"));

        var libraries = new[]
        {
            new SteamLibrary(Path.GetFullPath(firstLibrary), true, 4),
            new SteamLibrary(Path.Combine(temp.Path, "MissingLibrary"), false, 0),
            new SteamLibrary(Path.GetFullPath(secondLibrary), true, 3)
        };
        var service = new GameLibraryService(NullLogger<GameLibraryService>.Instance);

        var result = await service.ScanAsync(libraries);

        Assert.Equal(2, result.ScannedLibraries);
        Assert.Equal(0, result.UnreadableLibraries);
        Assert.Equal(3, result.SkippedManifests);

        var games = result.Games.OrderBy(game => game.AppId).ToArray();
        Assert.Equal(4, games.Length);
        Assert.Equal([200u, 440u, 620u, 730u], games.Select(game => game.AppId));
        Assert.Equal("Half-Life 2", games[0].Name);
        Assert.Equal("Team Fortress 2", games[1].Name);
        Assert.Equal("Portal 2", games[2].Name);
        Assert.Equal("Counter-Strike 2", games[3].Name);
        Assert.Equal(GameInstallState.Installed, games[0].InstallState);
        Assert.Equal(GameInstallState.Installed, games[1].InstallState);
        Assert.Equal(GameInstallState.NeedsUpdate, games[2].InstallState);
        Assert.Equal(GameInstallState.Incomplete, games[3].InstallState);
        Assert.Equal(Path.Combine(Path.GetFullPath(firstLibrary), "steamapps", "common", "Team Fortress 2"), games[1].InstallDirectory);
    }

    [Fact]
    public async Task ScanAsync_MissingOrEmptyInstallFolders_MarkGamesAsIncomplete()
    {
        using var temp = new TestDirectory();
        var library = temp.CreateDirectory("Steam");
        var steamApps = Path.Combine(library, "steamapps");
        Directory.CreateDirectory(steamApps);
        Directory.CreateDirectory(Path.Combine(steamApps, "common", "Empty Game"));
        Directory.CreateDirectory(Path.Combine(steamApps, "common", "Present Game"));
        await File.WriteAllTextAsync(Path.Combine(steamApps, "common", "Present Game", "data.bin"), "data");

        await File.WriteAllTextAsync(
            Path.Combine(steamApps, "appmanifest_10.acf"),
            Manifest("10", "Missing Game", "Missing Game", "1024", "4"));
        await File.WriteAllTextAsync(
            Path.Combine(steamApps, "appmanifest_20.acf"),
            Manifest("20", "Empty Game", "Empty Game", "1024", "4"));
        await File.WriteAllTextAsync(
            Path.Combine(steamApps, "appmanifest_30.acf"),
            Manifest("30", "Present Game", "Present Game", "1024", "4"));

        var service = new GameLibraryService(NullLogger<GameLibraryService>.Instance);

        var result = await service.ScanAsync([new SteamLibrary(Path.GetFullPath(library), true, 3)]);

        var games = result.Games.OrderBy(game => game.AppId).ToArray();
        Assert.Equal(3, games.Length);
        Assert.True(games[0].IsFolderMissing);
        Assert.Equal(GameInstallState.Incomplete, games[0].InstallState);
        Assert.True(games[1].IsFolderMissing);
        Assert.Equal(GameInstallState.Incomplete, games[1].InstallState);
        Assert.False(games[2].IsFolderMissing);
        Assert.Equal(GameInstallState.Installed, games[2].InstallState);
    }

    [Fact]
    public async Task ScanAsync_EmptyLibraryList_ReturnsEmptyResult()
    {
        var service = new GameLibraryService(NullLogger<GameLibraryService>.Instance);

        var result = await service.ScanAsync([]);

        Assert.Empty(result.Games);
        Assert.Equal(0, result.ScannedLibraries);
        Assert.Equal(0, result.SkippedManifests);
    }

    private static string Manifest(string appId, string name, string installDir, string size, string flags)
    {
        return $$"""
            "AppState"
            {
                "appid"       "{{appId}}"
                "name"        "{{name}}"
                "installdir"  "{{installDir}}"
                "SizeOnDisk"  "{{size}}"
                "StateFlags"  "{{flags}}"
                "LastUpdated" "1700000000"
            }
            """;
    }
}

public sealed class LibraryViewModelTests
{
    [Fact]
    public async Task InitializeAsync_WithFoundSteam_PopulatesGamesAndSummary()
    {
        var context = await CreateFoundContextAsync(
            CreateGame(620, "Portal 2", size: 12L * 1024 * 1024 * 1024, flags: GameStateFlags.FullyInstalled),
            CreateGame(440, "Team Fortress 2", size: 2L * 1024 * 1024 * 1024, flags: GameStateFlags.FullyInstalled),
            CreateGame(730, "Counter-Strike 2", size: 50L * 1024 * 1024 * 1024, flags: GameStateFlags.FilesMissing));
        context.LibraryService.Result = new GameLibraryScanResult(context.Games, 2, 0, 1);

        await context.ViewModel.InitializeAsync();

        Assert.True(context.ViewModel.HasScanned);
        Assert.False(context.ViewModel.IsSteamUnavailable);
        Assert.True(context.ViewModel.ShowLibraryContent);
        Assert.Equal(3, context.ViewModel.VisibleGames.Count);
        Assert.Equal("3 games", context.ViewModel.GamesCountText);
        Assert.Contains("GB", context.ViewModel.TotalSizeText);
        Assert.Equal("2 libraries scanned, 1 manifests skipped", context.ViewModel.ScanSummaryText);
        Assert.True(context.ViewModel.HasScanSummary);
        Assert.False(context.ViewModel.ShowEmptyState);
        Assert.Equal("Counter-Strike 2", context.ViewModel.VisibleGames[0].Name);
        Assert.Equal("Portal 2", context.ViewModel.VisibleGames[1].Name);
        Assert.Equal("Team Fortress 2", context.ViewModel.VisibleGames[2].Name);

        var first = context.ViewModel.VisibleGames[0];
        Assert.False(first.IsInstalled);
        Assert.True(first.NeedsAttention);
        Assert.Equal("Incomplete or damaged", first.InstallStateText);
        Assert.Contains("GB", first.SizeText);
        Assert.True(first.HasLastUpdated);
        Assert.Equal("AppID 730", first.AppIdText);
        Assert.True(context.ViewModel.VisibleGames[1].IsInstalled);
        Assert.Equal("Installed", context.ViewModel.VisibleGames[1].InstallStateText);
        Assert.Single(context.LibraryService.RequestedLibraries);
    }

    [Fact]
    public async Task SearchFilterAndSort_UpdateVisibleGames()
    {
        var context = await CreateFoundContextAsync(
            CreateGame(620, "Portal 2", size: 10L * 1024 * 1024 * 1024),
            CreateGame(440, "Team Fortress 2", size: 30L * 1024 * 1024 * 1024),
            CreateGame(730, "Counter-Strike 2", size: 20L * 1024 * 1024 * 1024, flags: GameStateFlags.UpdateRequired));
        context.LibraryService.Result = new GameLibraryScanResult(context.Games, 1, 0, 0);
        await context.ViewModel.InitializeAsync();

        context.ViewModel.SearchText = "portal";
        Assert.Single(context.ViewModel.VisibleGames);
        Assert.Equal("Portal 2", context.ViewModel.VisibleGames[0].Name);

        context.ViewModel.SearchText = "appid 730";
        Assert.Single(context.ViewModel.VisibleGames);
        Assert.Equal("Counter-Strike 2", context.ViewModel.VisibleGames[0].Name);

        context.ViewModel.SearchText = "  620 ";
        Assert.Single(context.ViewModel.VisibleGames);

        context.ViewModel.SearchText = "no-such-game";
        Assert.Empty(context.ViewModel.VisibleGames);
        Assert.True(context.ViewModel.ShowEmptyState);
        Assert.Equal("No games match your filters", context.ViewModel.EmptyTitleText);

        context.ViewModel.SearchText = string.Empty;
        context.ViewModel.SetFilterCommand.Execute("installed");
        Assert.Equal(GameLibraryFilter.Installed, context.ViewModel.Filter);
        Assert.Equal(2, context.ViewModel.VisibleGames.Count);
        Assert.True(context.ViewModel.FilterOptions.First(option => option.Key == "installed").IsSelected);
        Assert.False(context.ViewModel.FilterOptions.First(option => option.Key == "all").IsSelected);

        context.ViewModel.SetFilterCommand.Execute("attention");
        Assert.Single(context.ViewModel.VisibleGames);
        Assert.Equal("Counter-Strike 2", context.ViewModel.VisibleGames[0].Name);
        Assert.Equal("Update required", context.ViewModel.VisibleGames[0].InstallStateText);

        context.ViewModel.SetFilterCommand.Execute("all");
        context.ViewModel.SetSortCommand.Execute("name_desc");
        Assert.Equal("Team Fortress 2", context.ViewModel.VisibleGames[0].Name);

        context.ViewModel.SetSortCommand.Execute("size_desc");
        Assert.Equal("Team Fortress 2", context.ViewModel.VisibleGames[0].Name);
        Assert.Equal("Counter-Strike 2", context.ViewModel.VisibleGames[1].Name);
        Assert.Equal("Portal 2", context.ViewModel.VisibleGames[2].Name);

        context.ViewModel.SetFilterCommand.Execute("unknown");
        context.ViewModel.SetSortCommand.Execute("unknown");
        Assert.Equal(GameLibrarySort.SizeDescending, context.ViewModel.Sort);
    }

    [Fact]
    public async Task MissingInstallFolder_ShowsFolderMissingStateAndAttentionFilter()
    {
        var context = await CreateFoundContextAsync(
            CreateGame(440, "Team Fortress 2"),
            CreateGame(999, "Gone Game", folderMissing: true));
        context.LibraryService.Result = new GameLibraryScanResult(context.Games, 1, 0, 0);
        await context.ViewModel.InitializeAsync();

        var gone = context.ViewModel.VisibleGames.Single(game => game.AppId == 999);
        Assert.True(gone.IsFolderMissing);
        Assert.False(gone.IsInstalled);
        Assert.True(gone.NeedsAttention);
        Assert.Equal("Install folder missing", gone.InstallStateText);

        context.ViewModel.SetFilterCommand.Execute("attention");
        Assert.Single(context.ViewModel.VisibleGames);
        Assert.Equal(999u, context.ViewModel.VisibleGames[0].AppId);

        context.Localization.SetLanguage("tr");
        Assert.Equal("Kurulum klasörü eksik", context.ViewModel.VisibleGames[0].InstallStateText);
    }

    [Fact]
    public async Task LaunchGame_AsksForConfirmationAndHonorsTheAnswer()
    {
        var context = await CreateFoundContextAsync(CreateGame(440, "Team Fortress 2"));
        context.LibraryService.Result = new GameLibraryScanResult(context.Games, 1, 0, 0);
        await context.ViewModel.InitializeAsync();
        var item = Assert.Single(context.ViewModel.VisibleGames);

        context.Confirmation.Result = false;
        context.ViewModel.LaunchCommand.Execute(item);
        Assert.Empty(context.Launcher.LaunchedAppIds);
        Assert.Equal(1, context.Confirmation.Calls);
        Assert.Equal("Steam will be asked to start \"Team Fortress 2\".", context.Confirmation.LastMessage);

        context.Confirmation.Result = true;
        context.ViewModel.LaunchCommand.Execute(item);
        Assert.Equal([440u], context.Launcher.LaunchedAppIds);
        Assert.True(context.ViewModel.HasStatusMessage);
        Assert.False(context.ViewModel.IsStatusError);
        Assert.Equal("Steam was asked to start the game.", context.ViewModel.StatusMessage);
    }

    [Fact]
    public async Task OpenFolder_AsksForConfirmationAndReportsFailureWithoutThrowing()
    {
        var context = await CreateFoundContextAsync(CreateGame(620, "Portal 2"));
        context.LibraryService.Result = new GameLibraryScanResult(context.Games, 1, 0, 0);
        await context.ViewModel.InitializeAsync();
        var item = Assert.Single(context.ViewModel.VisibleGames);

        context.ViewModel.OpenFolderCommand.Execute(item);
        Assert.Single(context.Launcher.OpenedGames);
        Assert.Equal("The install folder was opened.", context.ViewModel.StatusMessage);

        context.Launcher.OpenFolderException = new DirectoryNotFoundException("gone");
        context.ViewModel.OpenFolderCommand.Execute(item);
        Assert.True(context.ViewModel.HasStatusMessage);
        Assert.True(context.ViewModel.IsStatusError);
        Assert.Equal("The action could not be completed. Details were written to the log file.", context.ViewModel.StatusMessage);
    }

    [Fact]
    public async Task SteamNotFound_ShowsUnavailableStateAndDoesNotScan()
    {
        var localization = CreateLocalization("en");
        var preferences = new FakeUserPreferencesService();
        var detection = FakeSteamDetectionService.Returning(SteamDetectionResult.NotFound());
        var steam = new SteamStatusViewModel(
            detection,
            preferences,
            localization,
            NullLogger<SteamStatusViewModel>.Instance);
        await steam.RefreshAsync();
        var libraryService = new FakeGameLibraryService();
        var viewModel = new LibraryViewModel(
            steam,
            libraryService,
            new FakeGameLauncher(),
            new FakeGameFileVerifier(),
            new FakeConfirmationService(),
            localization,
            NullLogger<LibraryViewModel>.Instance);

        await viewModel.InitializeAsync();

        Assert.True(viewModel.IsSteamUnavailable);
        Assert.False(viewModel.ShowLibraryContent);
        Assert.False(viewModel.ShowEmptyState);
        Assert.Empty(viewModel.VisibleGames);
        Assert.Equal("Steam installation not found", viewModel.SteamUnavailableTitle);
        Assert.Equal(localization["Library_SteamMissing_Desc"], viewModel.SteamUnavailableDescription);
        Assert.Equal(0, libraryService.ScanCalls);
    }

    [Fact]
    public async Task EmptyLibrary_ShowsEmptyStateWithLocalizedTexts()
    {
        var context = await CreateFoundContextAsync();
        context.LibraryService.Result = new GameLibraryScanResult([], 1, 0, 0);

        await context.ViewModel.InitializeAsync();

        Assert.True(context.ViewModel.ShowEmptyState);
        Assert.False(context.ViewModel.HasVisibleGames);
        Assert.Equal("No installed games found", context.ViewModel.EmptyTitleText);
        Assert.Equal("No appmanifest files were found in the accessible Steam libraries.", context.ViewModel.EmptyDescriptionText);
        Assert.Equal("0 games", context.ViewModel.GamesCountText);
    }

    [Fact]
    public async Task RefreshCommand_RunsSteamDetectionAgainAndRescans()
    {
        var context = await CreateFoundContextAsync(CreateGame(440, "Team Fortress 2"));
        context.LibraryService.Result = new GameLibraryScanResult(context.Games, 1, 0, 0);

        await context.ViewModel.RefreshCommand.ExecuteAsync();

        Assert.Equal(2, context.Detection.CallCount);
        Assert.Single(context.ViewModel.VisibleGames);
        Assert.Equal("1 libraries scanned, 0 manifests skipped", context.ViewModel.ScanSummaryText);
    }

    [Fact]
    public async Task LanguageChange_RefreshesTextsAndOptionLabels()
    {
        var context = await CreateFoundContextAsync(
            CreateGame(440, "Team Fortress 2", size: 2L * 1024 * 1024 * 1024, flags: GameStateFlags.UpdateRequired));
        context.LibraryService.Result = new GameLibraryScanResult(context.Games, 1, 0, 0);
        await context.ViewModel.InitializeAsync();

        context.Localization.SetLanguage("tr");

        Assert.Equal("1 oyun", context.ViewModel.GamesCountText);
        Assert.Equal("Tümü", context.ViewModel.FilterOptions[0].Label);
        Assert.Equal("Kurulum durumu", context.Localization["Library_Filter_Label"]);
        Assert.Equal("Güncelleme gerekli", context.ViewModel.VisibleGames[0].InstallStateText);
        Assert.Equal("Ad A–Z", context.ViewModel.SortOptions[0].Label);
        Assert.Equal("Kurulu", context.ViewModel.FilterOptions[1].Label);
    }

    [Fact]
    public async Task VerifyCommand_ShowsVerifiedIssuesAndFailureStates()
    {
        var context = await CreateFoundContextAsync(CreateGame(440, "Team Fortress 2"));
        context.LibraryService.Result = new GameLibraryScanResult(context.Games, 1, 0, 0);
        await context.ViewModel.InitializeAsync();
        var item = Assert.Single(context.ViewModel.VisibleGames);

        context.FileVerifier.Result = new GameFileVerificationResult(
            GameFileVerificationStatus.Verified,
            GameFileVerificationReason.None,
            2,
            0,
            0,
            0,
            1,
            [],
            [],
            0);

        await context.ViewModel.VerifyCommand.ExecuteAsync(item);

        Assert.Equal([440u], context.FileVerifier.VerifiedGames.Select(game => game.AppId));
        Assert.True(item.HasVerification);
        Assert.True(item.VerificationIsOk);
        Assert.False(item.VerificationHasIssues);
        Assert.False(item.IsVerifying);
        Assert.Equal("No missing or damaged files", item.VerificationTitleText);
        Assert.Equal("Checked: 2 · Missing: 0 · Damaged: 0 · Skipped: 0 · Unchecked depots: 0", item.VerificationSummaryText);
        Assert.False(item.HasVerificationDetail);
        Assert.Equal("Verify files", item.VerifyButtonText);

        context.FileVerifier.Result = new GameFileVerificationResult(
            GameFileVerificationStatus.IssuesFound,
            GameFileVerificationReason.None,
            1,
            1,
            1,
            0,
            1,
            [],
            [
                new GameFileIssue(100, "bin/missing.dat", GameFileIssueKind.Missing, 10, null),
                new GameFileIssue(100, "data/changed.txt", GameFileIssueKind.ContentMismatch, 5, 5)
            ],
            2);

        await context.ViewModel.VerifyCommand.ExecuteAsync(item);

        Assert.True(item.HasVerification);
        Assert.False(item.VerificationIsOk);
        Assert.True(item.VerificationHasIssues);
        Assert.Equal("Missing or damaged files found", item.VerificationTitleText);
        Assert.Equal("Checked: 3 · Missing: 1 · Damaged: 1 · Skipped: 0 · Unchecked depots: 0", item.VerificationSummaryText);
        Assert.True(item.HasVerificationDetail);
        Assert.Contains("bin/missing.dat: missing", item.VerificationDetailText);
        Assert.Contains("data/changed.txt: content differs", item.VerificationDetailText);

        context.Localization.SetLanguage("tr");
        var translated = Assert.Single(context.ViewModel.VisibleGames);
        Assert.Equal("Eksik veya hasarlı dosya bulundu", translated.VerificationTitleText);
        Assert.Contains("eksik", translated.VerificationDetailText);
        Assert.Equal("Dosyaları doğrula", translated.VerifyButtonText);

        context.Localization.SetLanguage("en");
        var current = Assert.Single(context.ViewModel.VisibleGames);
        context.FileVerifier.Exception = new IOException("disk error");
        await context.ViewModel.VerifyCommand.ExecuteAsync(current);

        Assert.True(context.ViewModel.HasStatusMessage);
        Assert.True(context.ViewModel.IsStatusError);
        Assert.Equal("The files could not be verified. Details were written to the log file.", context.ViewModel.StatusMessage);
        Assert.False(current.IsVerifying);
    }

    [Fact]
    public async Task VerifyCommand_NotVerifiable_ShowsReasonAndDepotProblems()
    {
        var context = await CreateFoundContextAsync(CreateGame(620, "Portal 2"));
        context.LibraryService.Result = new GameLibraryScanResult(context.Games, 1, 0, 0);
        await context.ViewModel.InitializeAsync();
        var item = Assert.Single(context.ViewModel.VisibleGames);

        context.FileVerifier.Result = new GameFileVerificationResult(
            GameFileVerificationStatus.NotVerifiable,
            GameFileVerificationReason.NoManifestAvailable,
            0,
            0,
            0,
            0,
            0,
            [
                new UnverifiedDepot(100, 111, DepotVerificationProblem.ManifestMissing),
                new UnverifiedDepot(200, 222, DepotVerificationProblem.ManifestEncrypted)
            ],
            [],
            0);

        await context.ViewModel.VerifyCommand.ExecuteAsync(item);

        Assert.True(item.HasVerification);
        Assert.False(item.VerificationIsOk);
        Assert.False(item.VerificationHasIssues);
        Assert.True(item.VerificationIsWarning);
        Assert.Equal("Files could not be verified", item.VerificationTitleText);
        Assert.False(item.HasVerificationSummary);
        Assert.True(item.HasVerificationDetail);
        Assert.Contains("No usable depot manifest was found in steamapps/depotcache.", item.VerificationDetailText);
        Assert.Contains("Depot 100: manifest file missing", item.VerificationDetailText);
        Assert.Contains("Depot 200: file names are encrypted", item.VerificationDetailText);
    }

    [Fact]
    public async Task ScanFailure_ShowsErrorStatusAndEmptyList()
    {
        var context = await CreateFoundContextAsync();
        context.LibraryService.Exception = new IOException("disk error");

        await context.ViewModel.InitializeAsync();

        Assert.Empty(context.ViewModel.VisibleGames);
        Assert.True(context.ViewModel.HasScanned);
        Assert.True(context.ViewModel.IsStatusError);
        Assert.Equal("The game library could not be scanned. Details were written to the log file.", context.ViewModel.StatusMessage);
    }

    private static InstalledGame CreateGame(
        uint appId,
        string name,
        long size = 1024,
        uint flags = GameStateFlags.FullyInstalled,
        bool folderMissing = false)
    {
        return new InstalledGame(
            appId,
            name,
            "/opt/steam",
            $"/opt/steam/steamapps/common/{name}",
            size,
            flags,
            DateTimeOffset.FromUnixTimeSeconds(1_700_000_000))
        {
            IsFolderMissing = folderMissing
        };
    }

    private static LocalizationService CreateLocalization(string languageCode)
    {
        var localization = new LocalizationService();
        localization.SetLanguage(languageCode);
        return localization;
    }

    private static async Task<LibraryContext> CreateFoundContextAsync(params InstalledGame[] games)
    {
        var localization = CreateLocalization("en");
        var preferences = new FakeUserPreferencesService();
        var installation = new SteamInstallation(
            "/opt/steam",
            "/opt/steam/steam.exe",
            true,
            [new SteamLibrary("/opt/steam", true, games.Length)],
            "environment",
            DateTimeOffset.UtcNow);
        var detection = FakeSteamDetectionService.Returning(SteamDetectionResult.Found(installation));
        var steam = new SteamStatusViewModel(
            detection,
            preferences,
            localization,
            NullLogger<SteamStatusViewModel>.Instance);
        await steam.RefreshAsync();
        var libraryService = new FakeGameLibraryService();
        var launcher = new FakeGameLauncher();
        var fileVerifier = new FakeGameFileVerifier();
        var confirmation = new FakeConfirmationService();
        var viewModel = new LibraryViewModel(
            steam,
            libraryService,
            launcher,
            fileVerifier,
            confirmation,
            localization,
            NullLogger<LibraryViewModel>.Instance);
        return new LibraryContext(viewModel, detection, libraryService, launcher, fileVerifier, confirmation, localization, games);
    }

    private sealed record LibraryContext(
        LibraryViewModel ViewModel,
        FakeSteamDetectionService Detection,
        FakeGameLibraryService LibraryService,
        FakeGameLauncher Launcher,
        FakeGameFileVerifier FileVerifier,
        FakeConfirmationService Confirmation,
        LocalizationService Localization,
        IReadOnlyList<InstalledGame> Games);
}

internal sealed class FakeGameLibraryService : IGameLibraryService
{
    public GameLibraryScanResult Result { get; set; } = new([], 0, 0, 0);

    public Exception? Exception { get; set; }

    public int ScanCalls { get; private set; }

    public List<IReadOnlyList<SteamLibrary>> RequestedLibraries { get; } = [];

    public Task<GameLibraryScanResult> ScanAsync(
        IReadOnlyList<SteamLibrary> libraries,
        CancellationToken cancellationToken = default)
    {
        ScanCalls++;
        RequestedLibraries.Add(libraries);
        if (Exception is not null)
        {
            return Task.FromException<GameLibraryScanResult>(Exception);
        }

        return Task.FromResult(Result);
    }
}

internal sealed class FakeGameFileVerifier : IGameFileVerifier
{
    public GameFileVerificationResult Result { get; set; } = GameFileVerificationResult.NotVerifiable(GameFileVerificationReason.NoInstalledDepots);

    public Exception? Exception { get; set; }

    public List<InstalledGame> VerifiedGames { get; } = [];

    public Task<GameFileVerificationResult> VerifyAsync(
        InstalledGame game,
        CancellationToken cancellationToken = default)
    {
        VerifiedGames.Add(game);
        if (Exception is not null)
        {
            return Task.FromException<GameFileVerificationResult>(Exception);
        }

        return Task.FromResult(Result);
    }
}

internal sealed class FakeGameLauncher : IGameLauncher
{
    public List<uint> LaunchedAppIds { get; } = [];

    public List<InstalledGame> OpenedGames { get; } = [];

    public Exception? LaunchException { get; set; }

    public Exception? OpenFolderException { get; set; }

    public void LaunchGame(uint appId)
    {
        if (LaunchException is not null)
        {
            throw LaunchException;
        }

        LaunchedAppIds.Add(appId);
    }

    public void OpenFolder(InstalledGame game)
    {
        if (OpenFolderException is not null)
        {
            throw OpenFolderException;
        }

        OpenedGames.Add(game);
    }
}

internal sealed class FakeConfirmationService : IConfirmationService
{
    public bool Result { get; set; } = true;

    public int Calls { get; private set; }

    public string LastTitle { get; private set; } = string.Empty;

    public string LastMessage { get; private set; } = string.Empty;

    public bool Confirm(string title, string message)
    {
        Calls++;
        LastTitle = title;
        LastMessage = message;
        return Result;
    }
}
