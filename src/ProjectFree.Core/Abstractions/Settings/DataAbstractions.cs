using ProjectFree.Domain.Operations;
using ProjectFree.Domain.Preferences;

namespace ProjectFree.Core.Abstractions.Settings;

/// <summary>Key/value persistence for non-sensitive application preferences.</summary>
public interface ISettingsStore
{
    Task<string?> GetAsync(string key, CancellationToken cancellationToken = default);

    Task SetAsync(string key, string value, CancellationToken cancellationToken = default);
}

/// <summary>Typed access to local user preferences. Values are validated before they are stored.</summary>
public interface IUserPreferencesService
{
    Task<UserPreferences> LoadAsync(CancellationToken cancellationToken = default);

    Task SaveThemeAsync(AppTheme theme, CancellationToken cancellationToken = default);

    Task SaveAccentAsync(string accentColorHex, CancellationToken cancellationToken = default);

    Task SaveLanguageAsync(string languageCode, CancellationToken cancellationToken = default);

    Task SaveLastSteamPathAsync(string? installPath, CancellationToken cancellationToken = default);
}

/// <summary>Location of the app's local, non-roamed data folder.</summary>
public interface IAppDataLocation
{
    string RootDirectory { get; }
}

/// <summary>Recent-operation history shown in the dashboard.</summary>
public interface IOperationLogStore
{
    Task AddAsync(
        OperationLevel level,
        string eventCode,
        string? detail = null,
        DateTimeOffset? timestampUtc = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<OperationRecord>> GetRecentAsync(int limit = 10, CancellationToken cancellationToken = default);
}
