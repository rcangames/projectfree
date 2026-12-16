namespace ProjectFree.Domain.Operations;

/// <summary>Severity of a recorded local operation.</summary>
public enum OperationLevel
{
    Info,
    Warning,
    Error
}

/// <summary>A local, user-facing operation entry. Secrets must never be stored here.</summary>
public sealed record OperationRecord(
    long Id,
    DateTimeOffset TimestampUtc,
    OperationLevel Level,
    string EventCode,
    string Detail);

/// <summary>Stable event codes stored in the operations table and mapped to localized UI text.</summary>
public static class OperationEvents
{
    public const string AppStarted = "app.started";
    public const string AppStopped = "app.stopped";
    public const string SteamFound = "steam.detection.found";
    public const string SteamNotFound = "steam.detection.not_found";
    public const string SteamError = "steam.detection.error";
    public const string SettingsChanged = "settings.changed";
}
