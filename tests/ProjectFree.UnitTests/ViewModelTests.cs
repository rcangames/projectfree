using Microsoft.Extensions.Logging.Abstractions;
using ProjectFree.Core.Abstractions.Settings;
using ProjectFree.Core.Abstractions.Steam;
using ProjectFree.Core.Localization;
using ProjectFree.Domain.Operations;
using ProjectFree.Domain.Preferences;
using ProjectFree.Domain.Steam;
using ProjectFree.Presentation.Services;
using ProjectFree.Presentation.ViewModels;

namespace ProjectFree.UnitTests;

public sealed class SteamStatusViewModelTests
{
    [Fact]
    public async Task RefreshAsync_Found_PopulatesInstallationLibrariesAndSavesPath()
    {
        var localization = CreateLocalization("en");
        var preferences = new FakeUserPreferencesService();
        var libraries = new[]
        {
            new SteamLibrary(@"C:\Steam", true, 3),
            new SteamLibrary(@"D:\SteamLibrary", false, 0)
        };
        var detection = FakeSteamDetectionService.Returning(
            SteamDetectionResult.Found(CreateInstallation(@"C:\Steam", isRunning: true, libraries)));
        var viewModel = CreateSteamViewModel(detection, preferences, localization);
        var completedCount = 0;
        viewModel.DetectionCompleted += (_, _) => completedCount++;

        await viewModel.RefreshAsync();

        Assert.Equal(SteamUiState.Found, viewModel.State);
        Assert.True(viewModel.IsFound);
        Assert.False(viewModel.IsChecking);
        Assert.False(viewModel.IsNotFound);
        Assert.False(viewModel.HasError);
        Assert.True(viewModel.HasInstallation);
        Assert.Equal("Steam installation found", viewModel.StatusTitle);
        Assert.Equal(localization["Steam_Status_Found_Desc"], viewModel.StatusDescription);
        Assert.Equal(@"C:\Steam", viewModel.InstallationPath);
        Assert.Equal(Path.Combine(@"C:\Steam", "steam.exe"), viewModel.ExecutablePath);
        Assert.Equal("Windows Registry", viewModel.SourceText);
        Assert.True(viewModel.IsSteamRunning);
        Assert.Equal("Running", viewModel.RunningText);
        Assert.Equal("Running", viewModel.DashboardClientText);
        Assert.Equal(@"C:\Steam", viewModel.InstallationPathText);
        Assert.Equal("2 folders", viewModel.LibrariesCountText);
        Assert.Equal("2 folders", viewModel.LibrariesSummaryText);
        Assert.NotEqual("Not checked yet", viewModel.LastCheckText);
        Assert.True(viewModel.HasLibraries);
        Assert.False(viewModel.HasNoLibraries);
        Assert.Equal(1, completedCount);

        Assert.Equal(2, viewModel.Libraries.Count);
        Assert.True(viewModel.Libraries[0].IsAccessible);
        Assert.Equal("Accessible", viewModel.Libraries[0].AccessStatus);
        Assert.Equal(string.Empty, viewModel.Libraries[0].AccessNote);
        Assert.False(viewModel.Libraries[0].HasAccessNote);
        Assert.Equal("3 listed apps", viewModel.Libraries[0].ListedAppCountText);

        Assert.False(viewModel.Libraries[1].IsAccessible);
        Assert.Equal("Unavailable", viewModel.Libraries[1].AccessStatus);
        Assert.True(viewModel.Libraries[1].HasAccessNote);
        Assert.Equal(localization["Steam_Library_PathMissing"], viewModel.Libraries[1].AccessNote);
        Assert.False(viewModel.Libraries[1].HasListedApps);

        Assert.Null(Assert.Single(detection.PreferredPaths));
        Assert.Equal(@"C:\Steam", preferences.Preferences.LastSteamPath);
        Assert.Contains(@"steamPath:C:\Steam", preferences.Calls);
    }

    [Fact]
    public async Task RefreshAsync_NotFound_AfterFound_ClearsInstallationAndUsesFallbackTexts()
    {
        var localization = CreateLocalization("en");
        var preferences = new FakeUserPreferencesService();
        var detection = FakeSteamDetectionService.Returning(
            SteamDetectionResult.Found(CreateInstallation(@"C:\Steam")),
            SteamDetectionResult.NotFound());
        var viewModel = CreateSteamViewModel(detection, preferences, localization);

        await viewModel.RefreshAsync();
        await viewModel.RefreshAsync();

        Assert.Equal(SteamUiState.NotFound, viewModel.State);
        Assert.True(viewModel.IsNotFound);
        Assert.False(viewModel.IsFound);
        Assert.False(viewModel.HasInstallation);
        Assert.Empty(viewModel.Libraries);
        Assert.False(viewModel.HasLibraries);
        Assert.False(viewModel.HasNoLibraries);
        Assert.Equal(string.Empty, viewModel.InstallationPath);
        Assert.Equal(string.Empty, viewModel.ExecutablePath);
        Assert.Equal("Not detected yet", viewModel.InstallationPathText);
        Assert.Equal("Not detected yet", viewModel.LibrariesSummaryText);
        Assert.Equal("Not detected yet", viewModel.DashboardClientText);
        Assert.Equal("Unknown", viewModel.SourceText);
        Assert.Equal("Steam installation not found", viewModel.StatusTitle);
        Assert.Equal(localization["Steam_Status_NotFound_Desc"], viewModel.StatusDescription);
        Assert.NotEqual("Not checked yet", viewModel.LastCheckText);
        Assert.Single(preferences.Calls, call => call.StartsWith("steamPath:", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(SteamDetectionError.AccessDenied, "Steam_Status_Error_AccessDenied")]
    [InlineData(SteamDetectionError.InvalidInstallation, "Steam_Status_Error_Invalid")]
    [InlineData(SteamDetectionError.Unexpected, "Steam_Status_Error_Unexpected")]
    public async Task RefreshAsync_ErrorResult_ShowsTheMatchingMessage(
        SteamDetectionError errorCode,
        string expectedDescriptionKey)
    {
        var localization = CreateLocalization("en");
        var preferences = new FakeUserPreferencesService();
        var detection = FakeSteamDetectionService.Returning(
            SteamDetectionResult.Error(errorCode, "technical detail"));
        var viewModel = CreateSteamViewModel(detection, preferences, localization);

        await viewModel.RefreshAsync();

        Assert.Equal(SteamUiState.Error, viewModel.State);
        Assert.True(viewModel.HasError);
        Assert.False(viewModel.IsFound);
        Assert.False(viewModel.IsNotFound);
        Assert.False(viewModel.HasInstallation);
        Assert.Empty(viewModel.Libraries);
        Assert.Equal("Steam could not be detected", viewModel.StatusTitle);
        Assert.Equal(localization[expectedDescriptionKey], viewModel.StatusDescription);
    }

    [Fact]
    public async Task RefreshAsync_DetectionThrows_UnexpectedErrorIsShownWithoutThrowing()
    {
        var localization = CreateLocalization("en");
        var preferences = new FakeUserPreferencesService();
        var detection = new FakeSteamDetectionService((_, _) => throw new InvalidOperationException("boom"));
        var viewModel = CreateSteamViewModel(detection, preferences, localization);
        var completedCount = 0;
        viewModel.DetectionCompleted += (_, _) => completedCount++;

        await viewModel.RefreshAsync();

        Assert.Equal(SteamUiState.Error, viewModel.State);
        Assert.True(viewModel.HasError);
        Assert.Equal(localization["Steam_Status_Error_Unexpected"], viewModel.StatusDescription);
        Assert.False(viewModel.HasInstallation);
        Assert.NotEqual("Not checked yet", viewModel.LastCheckText);
        Assert.Equal(1, completedCount);
    }

    [Fact]
    public async Task RefreshAsync_SaveLastPathFails_DoesNotHideSuccessfulDetection()
    {
        var localization = CreateLocalization("en");
        var preferences = new FakeUserPreferencesService
        {
            LastSteamPathException = new IOException("read-only settings store")
        };
        var detection = FakeSteamDetectionService.Returning(
            SteamDetectionResult.Found(CreateInstallation(@"C:\Steam")));
        var viewModel = CreateSteamViewModel(detection, preferences, localization);

        await viewModel.RefreshAsync();

        Assert.Equal(SteamUiState.Found, viewModel.State);
        Assert.Equal(@"C:\Steam", viewModel.InstallationPath);
        Assert.Null(preferences.Preferences.LastSteamPath);
    }

    [Fact]
    public async Task RefreshAsync_UsesSavedPathAndLanguageChangeRefreshesAllTexts()
    {
        var localization = CreateLocalization("en");
        var preferences = new FakeUserPreferencesService
        {
            Preferences = new UserPreferences(AppTheme.Dark, UserPreferences.DefaultDarkAccent, "en", @"E:\SteamAlt")
        };
        var libraries = new[] { new SteamLibrary(@"E:\SteamAlt", false, 1) };
        var detection = FakeSteamDetectionService.Returning(
            SteamDetectionResult.Found(CreateInstallation(@"E:\SteamAlt", isRunning: true, libraries)));
        var viewModel = CreateSteamViewModel(detection, preferences, localization);
        await viewModel.RefreshAsync();

        Assert.Equal(@"E:\SteamAlt", Assert.Single(detection.PreferredPaths));
        Assert.DoesNotContain(preferences.Calls, call => call.StartsWith("steamPath:", StringComparison.Ordinal));

        var changedProperties = new List<string?>();
        viewModel.PropertyChanged += (_, args) => changedProperties.Add(args.PropertyName);
        localization.SetLanguage("tr");

        Assert.Equal("Steam kurulumu bulundu", viewModel.StatusTitle);
        Assert.Equal(localization["Steam_Status_Found_Desc"], viewModel.StatusDescription);
        Assert.Equal("Windows Kayıt Defteri", viewModel.SourceText);
        Assert.Equal("Çalışıyor", viewModel.RunningText);
        Assert.Equal("Çalışıyor", viewModel.DashboardClientText);
        Assert.Equal("1 klasör", viewModel.LibrariesCountText);
        Assert.Equal("1 klasör", viewModel.LibrariesSummaryText);
        Assert.Equal("Erişilemiyor", viewModel.Libraries[0].AccessStatus);
        Assert.Equal(localization["Steam_Library_PathMissing"], viewModel.Libraries[0].AccessNote);
        Assert.Equal("1 kayıtlı uygulama", viewModel.Libraries[0].ListedAppCountText);
        Assert.Contains(nameof(SteamStatusViewModel.StatusTitle), changedProperties);
        Assert.Contains(nameof(SteamStatusViewModel.StatusDescription), changedProperties);
        Assert.Contains(nameof(SteamStatusViewModel.SourceText), changedProperties);
        Assert.Contains(nameof(SteamStatusViewModel.RunningText), changedProperties);
        Assert.Contains(nameof(SteamStatusViewModel.DashboardClientText), changedProperties);
        Assert.Contains(nameof(SteamStatusViewModel.LastCheckText), changedProperties);
        Assert.Contains(nameof(SteamStatusViewModel.LibrariesCountText), changedProperties);
    }

    [Fact]
    public async Task RefreshAsync_NoLibraries_ReportsEmptyLibraryState()
    {
        var localization = CreateLocalization("en");
        var preferences = new FakeUserPreferencesService();
        var detection = FakeSteamDetectionService.Returning(
            SteamDetectionResult.Found(CreateInstallation(@"C:\Steam", libraries: [])));
        var viewModel = CreateSteamViewModel(detection, preferences, localization);

        await viewModel.RefreshAsync();

        Assert.Equal(SteamUiState.Found, viewModel.State);
        Assert.Empty(viewModel.Libraries);
        Assert.True(viewModel.HasNoLibraries);
        Assert.False(viewModel.HasLibraries);
        Assert.Equal("0 folders", viewModel.LibrariesCountText);
        Assert.Equal("0 folders", viewModel.LibrariesSummaryText);
    }

    [Fact]
    public async Task RefreshCommand_ShowsCheckingState_DisablesItselfAndIgnoresReentry()
    {
        var localization = CreateLocalization("en");
        var preferences = new FakeUserPreferencesService();
        var completion = new TaskCompletionSource<SteamDetectionResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var detection = new FakeSteamDetectionService((_, _) => completion.Task);
        var viewModel = CreateSteamViewModel(detection, preferences, localization);

        var firstRun = viewModel.RefreshCommand.ExecuteAsync();
        Assert.Equal(SteamUiState.Checking, viewModel.State);
        Assert.True(viewModel.IsChecking);
        Assert.False(viewModel.IsFound);
        Assert.Equal("Checking for Steam…", viewModel.StatusTitle);
        Assert.False(viewModel.RefreshCommand.CanExecute(null));

        await viewModel.RefreshCommand.ExecuteAsync();
        Assert.Equal(1, detection.CallCount);

        completion.SetResult(SteamDetectionResult.NotFound());
        await firstRun;

        Assert.Equal(SteamUiState.NotFound, viewModel.State);
        Assert.True(viewModel.RefreshCommand.CanExecute(null));
    }

    private static LocalizationService CreateLocalization(string languageCode)
    {
        var localization = new LocalizationService();
        localization.SetLanguage(languageCode);
        return localization;
    }

    private static SteamInstallation CreateInstallation(
        string installPath,
        bool isRunning = true,
        IReadOnlyList<SteamLibrary>? libraries = null)
    {
        return new SteamInstallation(
            installPath,
            Path.Combine(installPath, "steam.exe"),
            isRunning,
            libraries ?? [new SteamLibrary(installPath, true, 2)],
            "registry",
            new DateTimeOffset(2026, 12, 15, 12, 0, 0, TimeSpan.Zero));
    }

    private static SteamStatusViewModel CreateSteamViewModel(
        ISteamDetectionService detection,
        IUserPreferencesService preferences,
        ProjectFree.Core.Abstractions.Localization.ILocalizationService localization)
    {
        return new SteamStatusViewModel(
            detection,
            preferences,
            localization,
            NullLogger<SteamStatusViewModel>.Instance);
    }
}

public sealed class SettingsViewModelTests
{
    [Fact]
    public void ApplyPreferences_SelectsStoredThemeAccentAndLanguage()
    {
        var context = CreateSettings(new UserPreferences(AppTheme.Light, "#8B5CF6", "en", null));

        Assert.True(context.ViewModel.IsLightTheme);
        Assert.False(context.ViewModel.IsDarkTheme);
        Assert.Equal("#8B5CF6", context.ViewModel.SelectedAccentHex);
        Assert.Equal("#8B5CF6", context.ViewModel.CustomAccentHex);
        Assert.Equal(1, context.ViewModel.AccentOptions.Count(option => option.IsSelected));
        Assert.Equal("#8B5CF6", context.ViewModel.AccentOptions.First(option => option.IsSelected).Hex);
        Assert.True(context.ViewModel.Languages.First(language => language.Code == "en").IsSelected);
        Assert.False(context.ViewModel.Languages.First(language => language.Code == "tr").IsSelected);
        Assert.False(context.ViewModel.HasStatusMessage);
        Assert.False(context.ViewModel.IsStatusError);
        Assert.False(context.ViewModel.HasCustomAccentError);
        Assert.Equal(context.DataLocation.RootDirectory, context.ViewModel.DataDirectory);
        Assert.Empty(context.Theme.Calls);
    }

    [Fact]
    public async Task SetThemeCommand_AppliesThemeSavesItAndRecordsOperation()
    {
        var context = CreateSettings();

        await context.ViewModel.SetThemeCommand.ExecuteAsync("Light");

        Assert.True(context.ViewModel.IsLightTheme);
        Assert.False(context.ViewModel.IsDarkTheme);
        Assert.Equal((AppTheme.Light, "#22D3EE"), Assert.Single(context.Theme.Calls));
        Assert.Equal(AppTheme.Light, context.Preferences.Preferences.Theme);
        Assert.Contains("theme:Light", context.Preferences.Calls);
        var operation = Assert.Single(context.Operations.Records);
        Assert.Equal(OperationLevel.Info, operation.Level);
        Assert.Equal(OperationEvents.SettingsChanged, operation.EventCode);
        Assert.Equal("theme", operation.Detail);
        Assert.True(context.ViewModel.HasStatusMessage);
        Assert.False(context.ViewModel.IsStatusError);
        Assert.Equal("Setting saved.", context.ViewModel.StatusMessage);
    }

    [Fact]
    public async Task SetThemeCommand_WhenSaveFails_RevertsThemeAndShowsError()
    {
        var context = CreateSettings();
        context.Preferences.ThemeSaveException = new IOException("disk full");

        await context.ViewModel.SetThemeCommand.ExecuteAsync("Light");

        Assert.True(context.ViewModel.IsDarkTheme);
        Assert.False(context.ViewModel.IsLightTheme);
        Assert.Equal(2, context.Theme.Calls.Count);
        Assert.Equal((AppTheme.Light, "#22D3EE"), context.Theme.Calls[0]);
        Assert.Equal((AppTheme.Dark, "#22D3EE"), context.Theme.Calls[1]);
        Assert.Equal(AppTheme.Dark, context.Preferences.Preferences.Theme);
        Assert.Empty(context.Operations.Records);
        Assert.True(context.ViewModel.HasStatusMessage);
        Assert.True(context.ViewModel.IsStatusError);
        Assert.Equal("The setting could not be saved. Details were written to the log file.", context.ViewModel.StatusMessage);
    }

    [Fact]
    public async Task SetThemeCommand_UnknownParameter_IsIgnored()
    {
        var context = CreateSettings();

        await context.ViewModel.SetThemeCommand.ExecuteAsync("Neon");

        Assert.True(context.ViewModel.IsDarkTheme);
        Assert.Empty(context.Theme.Calls);
        Assert.Empty(context.Preferences.Calls);
        Assert.Empty(context.Operations.Records);
    }

    [Fact]
    public async Task ApplyAccentCommand_AppliesPresetSavesAndSelectsIt()
    {
        var context = CreateSettings();

        await context.ViewModel.ApplyAccentCommand.ExecuteAsync("#34D399");

        Assert.Equal("#34D399", context.ViewModel.SelectedAccentHex);
        Assert.Equal("#34D399", context.ViewModel.CustomAccentHex);
        Assert.Equal(1, context.ViewModel.AccentOptions.Count(option => option.IsSelected));
        Assert.Equal("#34D399", context.ViewModel.AccentOptions.First(option => option.IsSelected).Hex);
        Assert.Equal((AppTheme.Dark, "#34D399"), Assert.Single(context.Theme.Calls));
        Assert.Equal("#34D399", context.Preferences.Preferences.AccentColorHex);
        Assert.Contains("accent:#34D399", context.Preferences.Calls);
        var operation = Assert.Single(context.Operations.Records);
        Assert.Equal("accent", operation.Detail);
        Assert.False(context.ViewModel.IsStatusError);
        Assert.Equal("Setting saved.", context.ViewModel.StatusMessage);
    }

    [Fact]
    public async Task ApplyCustomAccentCommand_InvalidThenValidHex_ValidatesBeforeSaving()
    {
        var context = CreateSettings();
        context.ViewModel.CustomAccentHex = "#12XY";

        await context.ViewModel.ApplyCustomAccentCommand.ExecuteAsync();

        Assert.True(context.ViewModel.HasCustomAccentError);
        Assert.Equal("Enter a valid HEX code. Example: #22D3EE", context.ViewModel.CustomAccentError);
        Assert.Empty(context.Theme.Calls);
        Assert.Empty(context.Preferences.Calls);
        Assert.Empty(context.Operations.Records);
        Assert.False(context.ViewModel.HasStatusMessage);

        context.ViewModel.CustomAccentHex = "8b5cf6";
        Assert.False(context.ViewModel.HasCustomAccentError);
        Assert.Equal(string.Empty, context.ViewModel.CustomAccentError);

        await context.ViewModel.ApplyCustomAccentCommand.ExecuteAsync();

        Assert.Equal("#8B5CF6", context.ViewModel.SelectedAccentHex);
        Assert.Equal("#8B5CF6", context.ViewModel.CustomAccentHex);
        Assert.Equal((AppTheme.Dark, "#8B5CF6"), Assert.Single(context.Theme.Calls));
        Assert.Equal("#8B5CF6", context.Preferences.Preferences.AccentColorHex);
        Assert.Contains("accent:#8B5CF6", context.Preferences.Calls);
        Assert.Equal("accent", Assert.Single(context.Operations.Records).Detail);
    }

    [Fact]
    public async Task ApplyAccentCommand_WhenSameColorIsSelected_DoesNotSaveAgain()
    {
        var context = CreateSettings();

        await context.ViewModel.ApplyAccentCommand.ExecuteAsync("#22D3EE");

        Assert.Empty(context.Theme.Calls);
        Assert.Empty(context.Preferences.Calls);
        Assert.Empty(context.Operations.Records);
        Assert.False(context.ViewModel.IsStatusError);
        Assert.Equal("Setting saved.", context.ViewModel.StatusMessage);
    }

    [Fact]
    public async Task ApplyAccentCommand_WhenSaveFails_RevertsColorSelectionAndTheme()
    {
        var context = CreateSettings();
        context.Preferences.AccentSaveException = new UnauthorizedAccessException("read-only");

        await context.ViewModel.ApplyAccentCommand.ExecuteAsync("#FB7185");

        Assert.Equal("#22D3EE", context.ViewModel.SelectedAccentHex);
        Assert.Equal("#22D3EE", context.ViewModel.CustomAccentHex);
        Assert.True(context.ViewModel.AccentOptions.First(option => option.Hex == "#22D3EE").IsSelected);
        Assert.False(context.ViewModel.AccentOptions.First(option => option.Hex == "#FB7185").IsSelected);
        Assert.Equal(2, context.Theme.Calls.Count);
        Assert.Equal((AppTheme.Dark, "#FB7185"), context.Theme.Calls[0]);
        Assert.Equal((AppTheme.Dark, "#22D3EE"), context.Theme.Calls[1]);
        Assert.Equal("#22D3EE", context.Preferences.Preferences.AccentColorHex);
        Assert.Empty(context.Operations.Records);
        Assert.True(context.ViewModel.IsStatusError);
    }

    [Fact]
    public async Task SetLanguageCommand_ChangesLanguageImmediatelyAndPersistsIt()
    {
        var context = CreateSettings(new UserPreferences(AppTheme.Dark, "#22D3EE", "tr", null));

        await context.ViewModel.SetLanguageCommand.ExecuteAsync("en");

        Assert.Equal("en-US", context.Localization.CurrentCulture.Name);
        Assert.True(context.ViewModel.Languages.First(language => language.Code == "en").IsSelected);
        Assert.False(context.ViewModel.Languages.First(language => language.Code == "tr").IsSelected);
        Assert.Equal("en", context.Preferences.Preferences.LanguageCode);
        Assert.Contains("language:en", context.Preferences.Calls);
        Assert.Equal("language", Assert.Single(context.Operations.Records).Detail);
        Assert.Equal("Setting saved.", context.ViewModel.StatusMessage);
        Assert.Equal("Ocean", context.ViewModel.AccentOptions.First(option => option.Hex == "#22D3EE").Name);

        await context.ViewModel.SetLanguageCommand.ExecuteAsync("en");

        Assert.Single(context.Operations.Records);
        Assert.Single(context.Preferences.Calls, call => call.StartsWith("language:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task LanguageChange_RefreshesOptionNamesValidationAndStatusMessages()
    {
        var context = CreateSettings();
        context.ViewModel.CustomAccentHex = "bad";
        await context.ViewModel.ApplyCustomAccentCommand.ExecuteAsync();
        Assert.True(context.ViewModel.HasCustomAccentError);

        await context.ViewModel.SetLanguageCommand.ExecuteAsync("tr");

        Assert.Equal("tr-TR", context.Localization.CurrentCulture.Name);
        Assert.Equal("Okyanus", context.ViewModel.AccentOptions.First(option => option.Hex == "#22D3EE").Name);
        Assert.Equal("Menekşe", context.ViewModel.AccentOptions.First(option => option.Hex == "#8B5CF6").Name);
        Assert.Equal("Türkçe", context.ViewModel.Languages.First(language => language.Code == "tr").Label);
        Assert.Equal("English", context.ViewModel.Languages.First(language => language.Code == "en").Label);
        Assert.True(context.ViewModel.HasCustomAccentError);
        Assert.Equal("Geçerli bir HEX kodu girin. Örnek: #22D3EE", context.ViewModel.CustomAccentError);
        Assert.Equal("Ayar kaydedildi.", context.ViewModel.StatusMessage);
        Assert.False(context.ViewModel.IsStatusError);
    }

    [Fact]
    public async Task SetLanguageCommand_WhenSaveFails_LeavesLanguageUnchangedAndShowsError()
    {
        var context = CreateSettings();
        context.Preferences.LanguageSaveException = new IOException("read-only");

        await context.ViewModel.SetLanguageCommand.ExecuteAsync("tr");

        Assert.Equal("en-US", context.Localization.CurrentCulture.Name);
        Assert.Equal("en", context.Preferences.Preferences.LanguageCode);
        Assert.Empty(context.Operations.Records);
        Assert.True(context.ViewModel.IsStatusError);
        Assert.Equal("The setting could not be saved. Details were written to the log file.", context.ViewModel.StatusMessage);
    }

    private static SettingsContext CreateSettings(UserPreferences? preferences = null)
    {
        var localization = new LocalizationService();
        localization.SetLanguage("en");
        var preferencesService = new FakeUserPreferencesService
        {
            Preferences = preferences ?? new UserPreferences(AppTheme.Dark, UserPreferences.DefaultDarkAccent, "en", null)
        };
        var theme = new RecordingThemeService();
        var operations = new RecordingOperationLogStore();
        var dataLocation = new FakeAppDataLocation();
        var viewModel = new SettingsViewModel(
            preferencesService,
            theme,
            localization,
            operations,
            dataLocation,
            NullLogger<SettingsViewModel>.Instance);
        viewModel.ApplyPreferences(preferencesService.Preferences);

        return new SettingsContext(viewModel, preferencesService, theme, operations, localization, dataLocation);
    }

    private sealed record SettingsContext(
        SettingsViewModel ViewModel,
        FakeUserPreferencesService Preferences,
        RecordingThemeService Theme,
        RecordingOperationLogStore Operations,
        LocalizationService Localization,
        FakeAppDataLocation DataLocation);
}

internal sealed class FakeSteamDetectionService : ISteamDetectionService
{
    private readonly Queue<Func<string?, CancellationToken, Task<SteamDetectionResult>>> _handlers = new();

    public FakeSteamDetectionService(params SteamDetectionResult[] results)
        : this(results.Select(result =>
            (Func<string?, CancellationToken, Task<SteamDetectionResult>>)((_, _) => Task.FromResult(result))).ToArray())
    {
    }

    public FakeSteamDetectionService(params Func<string?, CancellationToken, Task<SteamDetectionResult>>[] handlers)
    {
        foreach (var handler in handlers)
        {
            _handlers.Enqueue(handler);
        }
    }

    public List<string?> PreferredPaths { get; } = [];

    public int CallCount { get; private set; }

    public static FakeSteamDetectionService Returning(params SteamDetectionResult[] results)
    {
        return new FakeSteamDetectionService(results);
    }

    public Task<SteamDetectionResult> DetectAsync(string? preferredPath = null, CancellationToken cancellationToken = default)
    {
        CallCount++;
        PreferredPaths.Add(preferredPath);
        if (_handlers.Count == 0)
        {
            throw new InvalidOperationException("No detection result was configured.");
        }

        var handler = _handlers.Count > 1 ? _handlers.Dequeue() : _handlers.Peek();
        return handler(preferredPath, cancellationToken);
    }
}

internal sealed class FakeUserPreferencesService : IUserPreferencesService
{
    public UserPreferences Preferences { get; set; } = UserPreferences.Defaults();

    public List<string> Calls { get; } = [];

    public Exception? ThemeSaveException { get; set; }

    public Exception? AccentSaveException { get; set; }

    public Exception? LanguageSaveException { get; set; }

    public Exception? LastSteamPathException { get; set; }

    public Task<UserPreferences> LoadAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(Preferences);
    }

    public Task SaveThemeAsync(AppTheme theme, CancellationToken cancellationToken = default)
    {
        Calls.Add($"theme:{theme}");
        if (ThemeSaveException is not null)
        {
            return Task.FromException(ThemeSaveException);
        }

        Preferences = Preferences with { Theme = theme };
        return Task.CompletedTask;
    }

    public Task SaveAccentAsync(string accentColorHex, CancellationToken cancellationToken = default)
    {
        Calls.Add($"accent:{accentColorHex}");
        if (AccentSaveException is not null)
        {
            return Task.FromException(AccentSaveException);
        }

        Preferences = Preferences with { AccentColorHex = accentColorHex };
        return Task.CompletedTask;
    }

    public Task SaveLanguageAsync(string languageCode, CancellationToken cancellationToken = default)
    {
        Calls.Add($"language:{languageCode}");
        if (LanguageSaveException is not null)
        {
            return Task.FromException(LanguageSaveException);
        }

        Preferences = Preferences with { LanguageCode = languageCode };
        return Task.CompletedTask;
    }

    public Task SaveLastSteamPathAsync(string? installPath, CancellationToken cancellationToken = default)
    {
        Calls.Add($"steamPath:{installPath}");
        if (LastSteamPathException is not null)
        {
            return Task.FromException(LastSteamPathException);
        }

        Preferences = Preferences with { LastSteamPath = installPath };
        return Task.CompletedTask;
    }
}

internal sealed class RecordingThemeService : IThemeService
{
    public List<(AppTheme Theme, string AccentColorHex)> Calls { get; } = [];

    public void Apply(AppTheme theme, string accentColorHex)
    {
        Calls.Add((theme, accentColorHex));
    }
}

internal sealed class RecordingOperationLogStore : IOperationLogStore
{
    public List<OperationRecord> Records { get; } = [];

    public Task AddAsync(
        OperationLevel level,
        string eventCode,
        string? detail = null,
        DateTimeOffset? timestampUtc = null,
        CancellationToken cancellationToken = default)
    {
        Records.Add(new OperationRecord(
            Records.Count + 1,
            timestampUtc ?? DateTimeOffset.UtcNow,
            level,
            eventCode,
            detail ?? string.Empty));
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<OperationRecord>> GetRecentAsync(int limit = 10, CancellationToken cancellationToken = default)
    {
        return Task.FromResult<IReadOnlyList<OperationRecord>>(Records.TakeLast(limit).Reverse().ToArray());
    }
}

internal sealed class FakeAppDataLocation : IAppDataLocation
{
    public string RootDirectory { get; } = Path.Combine(Path.GetTempPath(), "ProjectFreeViewModelTests");
}
