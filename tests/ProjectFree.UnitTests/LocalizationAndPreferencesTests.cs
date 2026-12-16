using System.Collections;
using System.Globalization;
using System.Resources;
using System.Text.RegularExpressions;
using ProjectFree.Core.Abstractions.Settings;
using ProjectFree.Core.Localization;
using ProjectFree.Core.Services;
using ProjectFree.Domain.Preferences;

namespace ProjectFree.UnitTests;

public sealed class LocalizationServiceTests
{
    private const string ResourceBaseName = "ProjectFree.Core.Resources.Strings";

    [Fact]
    public void Resources_EnglishAndTurkish_HaveTheSameKeys()
    {
        var manager = new ResourceManager(ResourceBaseName, typeof(LocalizationService).Assembly);
        var english = manager.GetResourceSet(CultureInfo.GetCultureInfo("en-US"), createIfNotExists: true, tryParents: true)
            ?? throw new InvalidOperationException("English resources were not found.");
        var turkish = manager.GetResourceSet(CultureInfo.GetCultureInfo("tr-TR"), createIfNotExists: true, tryParents: true)
            ?? throw new InvalidOperationException("Turkish resources were not found.");

        var englishKeys = english.Cast<DictionaryEntry>().Select(entry => (string)entry.Key).OrderBy(key => key, StringComparer.Ordinal).ToArray();
        var turkishKeys = turkish.Cast<DictionaryEntry>().Select(entry => (string)entry.Key).OrderBy(key => key, StringComparer.Ordinal).ToArray();

        Assert.NotEmpty(englishKeys);
        Assert.Equal(englishKeys, turkishKeys);
    }

    [Fact]
    public void XamlLocKeys_AllExistInResources()
    {
        var manager = new ResourceManager(ResourceBaseName, typeof(LocalizationService).Assembly);
        var english = manager.GetResourceSet(CultureInfo.GetCultureInfo("en-US"), createIfNotExists: true, tryParents: true)
            ?? throw new InvalidOperationException("English resources were not found.");
        var keys = english.Cast<DictionaryEntry>().Select(entry => (string)entry.Key).ToHashSet(StringComparer.Ordinal);

        var root = FindRepositoryRoot();
        var xamlFiles = Directory.EnumerateFiles(
            Path.Combine(root, "src", "ProjectFree.UI"),
            "*.xaml",
            SearchOption.AllDirectories);
        var pattern = new Regex(@"\{loc:Loc\s+([A-Za-z0-9_]+)\}", RegexOptions.CultureInvariant);
        var referencedKeys = new List<string>();

        foreach (var file in xamlFiles)
        {
            referencedKeys.AddRange(pattern.Matches(File.ReadAllText(file)).Select(match => match.Groups[1].Value));
        }

        Assert.NotEmpty(referencedKeys);
        var missing = referencedKeys.Where(key => !keys.Contains(key)).Distinct(StringComparer.Ordinal).ToArray();
        Assert.Empty(missing);
    }

    [Fact]
    public void SetLanguage_ChangesIndexerValuesAndRaisesNotifications()
    {
        var service = new LocalizationService();
        service.SetLanguage("en");
        Assert.Equal("Dashboard", service["Shell_Nav_Dashboard"]);

        var changedProperties = new List<string?>();
        var languageChanges = 0;
        service.PropertyChanged += (_, args) => changedProperties.Add(args.PropertyName);
        service.LanguageChanged += (_, _) => languageChanges++;

        service.SetLanguage("tr");

        Assert.Equal("Kontrol Paneli", service["Shell_Nav_Dashboard"]);
        Assert.Equal(1, languageChanges);
        Assert.Contains("Item[]", changedProperties);
        Assert.Equal("tr-TR", service.CurrentCulture.Name);
    }

    [Fact]
    public void SetLanguage_SameLanguage_RaisesNoNotifications()
    {
        var service = new LocalizationService();
        service.SetLanguage("tr");
        var notifications = 0;
        service.LanguageChanged += (_, _) => notifications++;

        service.SetLanguage("TR");

        Assert.Equal(0, notifications);
    }

    [Fact]
    public void SetLanguage_UnsupportedCode_Throws()
    {
        var service = new LocalizationService();
        Assert.Throws<ArgumentException>(() => service.SetLanguage("de"));
    }

    [Fact]
    public void Format_UsesTheSelectedCulture()
    {
        var service = new LocalizationService();

        service.SetLanguage("en");
        Assert.Equal("3 listed apps", service.Format("Steam_Library_Apps", 3));

        service.SetLanguage("tr");
        Assert.Equal("3 kayıtlı uygulama", service.Format("Steam_Library_Apps", 3));
    }

    [Fact]
    public void Indexer_MissingKey_ReturnsTheKey()
    {
        var service = new LocalizationService();
        Assert.Equal("Missing_Key_For_Test", service["Missing_Key_For_Test"]);
        Assert.Equal(string.Empty, service[string.Empty]);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "ProjectFree.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("Repository root with ProjectFree.sln was not found.");
    }
}

public sealed class UserPreferencesServiceTests
{
    [Fact]
    public async Task LoadAsync_EmptyStore_ReturnsSafeDefaults()
    {
        var store = new MemorySettingsStore();
        var service = new UserPreferencesService(store);

        var preferences = await service.LoadAsync();

        Assert.Equal(AppTheme.Dark, preferences.Theme);
        Assert.Equal(UserPreferences.DefaultDarkAccent, preferences.AccentColorHex);
        Assert.Equal(SupportedLanguages.DefaultCode(), preferences.LanguageCode);
        Assert.Null(preferences.LastSteamPath);
    }

    [Fact]
    public async Task LoadAsync_ValidStoredValues_AreNormalized()
    {
        var store = new MemorySettingsStore();
        store.Values[UserPreferencesService.ThemeKey] = "light";
        store.Values[UserPreferencesService.AccentKey] = "#a1b2c3";
        store.Values[UserPreferencesService.LanguageKey] = "TR";
        var steamPath = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "ProjectFreeSteamTest"));
        store.Values[UserPreferencesService.LastSteamPathKey] = steamPath + Path.DirectorySeparatorChar;
        var service = new UserPreferencesService(store);

        var preferences = await service.LoadAsync();

        Assert.Equal(AppTheme.Light, preferences.Theme);
        Assert.Equal("#A1B2C3", preferences.AccentColorHex);
        Assert.Equal("tr", preferences.LanguageCode);
        Assert.Equal(Path.TrimEndingDirectorySeparator(steamPath), preferences.LastSteamPath);
    }

    [Fact]
    public async Task LoadAsync_InvalidStoredValues_FallBackToDefaults()
    {
        var store = new MemorySettingsStore();
        store.Values[UserPreferencesService.ThemeKey] = "neon";
        store.Values[UserPreferencesService.AccentKey] = "red";
        store.Values[UserPreferencesService.LanguageKey] = "de";
        store.Values[UserPreferencesService.LastSteamPathKey] = "relative\\Steam";
        var service = new UserPreferencesService(store);

        var preferences = await service.LoadAsync();

        Assert.Equal(AppTheme.Dark, preferences.Theme);
        Assert.Equal(UserPreferences.DefaultDarkAccent, preferences.AccentColorHex);
        Assert.Equal(SupportedLanguages.DefaultCode(), preferences.LanguageCode);
        Assert.Null(preferences.LastSteamPath);
    }

    [Fact]
    public async Task SaveAccentAsync_InvalidValue_ThrowsAndDoesNotWrite()
    {
        var store = new MemorySettingsStore();
        var service = new UserPreferencesService(store);

        await Assert.ThrowsAsync<ArgumentException>(() => service.SaveAccentAsync("#12"));
        Assert.Empty(store.Values);
    }

    [Fact]
    public async Task SaveAccentAsync_ValidValue_IsUppercased()
    {
        var store = new MemorySettingsStore();
        var service = new UserPreferencesService(store);

        await service.SaveAccentAsync("8b5cf6");

        Assert.Equal("#8B5CF6", store.Values[UserPreferencesService.AccentKey]);
    }

    [Fact]
    public async Task SaveLanguageAsync_UnsupportedValue_Throws()
    {
        var store = new MemorySettingsStore();
        var service = new UserPreferencesService(store);

        await Assert.ThrowsAsync<ArgumentException>(() => service.SaveLanguageAsync("fr"));
        Assert.Empty(store.Values);
    }

    [Fact]
    public async Task SaveLastSteamPathAsync_RelativeOrTraversalPath_Throws()
    {
        var store = new MemorySettingsStore();
        var service = new UserPreferencesService(store);

        await Assert.ThrowsAsync<ArgumentException>(() => service.SaveLastSteamPathAsync("Steam"));
        await Assert.ThrowsAsync<ArgumentException>(
            () => service.SaveLastSteamPathAsync(Path.Combine(Path.GetTempPath(), "..", "Steam")));
        Assert.Empty(store.Values);
    }

    [Fact]
    public async Task SaveThemeAsync_StoresEnumNameForStablePersistence()
    {
        var store = new MemorySettingsStore();
        var service = new UserPreferencesService(store);

        await service.SaveThemeAsync(AppTheme.Light);

        Assert.Equal("light", store.Values[UserPreferencesService.ThemeKey]);
    }

    private sealed class MemorySettingsStore : ISettingsStore
    {
        public Dictionary<string, string> Values { get; } = new(StringComparer.Ordinal);

        public Task<string?> GetAsync(string key, CancellationToken cancellationToken = default)
        {
            Values.TryGetValue(key, out var value);
            return Task.FromResult(value);
        }

        public Task SetAsync(string key, string value, CancellationToken cancellationToken = default)
        {
            Values[key] = value;
            return Task.CompletedTask;
        }
    }
}
