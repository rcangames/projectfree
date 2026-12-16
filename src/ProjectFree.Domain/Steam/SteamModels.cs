namespace ProjectFree.Domain.Steam;

/// <summary>High-level result state of a Steam detection run.</summary>
public enum SteamDetectionState
{
    Found,
    NotFound,
    Error
}

/// <summary>Classified detection failures. Values map to localized UI messages.</summary>
public enum SteamDetectionError
{
    None,
    NotFound,
    AccessDenied,
    InvalidInstallation,
    Unexpected
}

/// <summary>A Steam library folder found through libraryfolders.vdf or the install folder.</summary>
/// <param name="Path">Absolute folder path as reported by Steam.</param>
/// <param name="IsAccessible">True when the steamapps folder exists and can be read.</param>
/// <param name="ListedAppCount">Number of AppIDs listed in the VDF "apps" block. Zero when unknown.</param>
public sealed record SteamLibrary(string Path, bool IsAccessible, int ListedAppCount);

/// <summary>Detected local Steam installation with its library folders.</summary>
public sealed record SteamInstallation(
    string InstallPath,
    string ExecutablePath,
    bool IsRunning,
    IReadOnlyList<SteamLibrary> Libraries,
    string Source,
    DateTimeOffset DetectedAtUtc);

/// <summary>Result of a detection run. The result never contains credentials or tokens.</summary>
public sealed record SteamDetectionResult
{
    private SteamDetectionResult(
        SteamDetectionState state,
        SteamInstallation? installation,
        SteamDetectionError errorCode,
        string? errorDetail)
    {
        State = state;
        Installation = installation;
        ErrorCode = errorCode;
        ErrorDetail = errorDetail;
    }

    public SteamDetectionState State { get; }

    public SteamInstallation? Installation { get; }

    public SteamDetectionError ErrorCode { get; }

    /// <summary>Technical detail for logs. Not shown directly in the UI.</summary>
    public string? ErrorDetail { get; }

    public static SteamDetectionResult Found(SteamInstallation installation)
    {
        ArgumentNullException.ThrowIfNull(installation);
        return new SteamDetectionResult(
            SteamDetectionState.Found, installation, SteamDetectionError.None, null);
    }

    public static SteamDetectionResult NotFound()
    {
        return new SteamDetectionResult(
            SteamDetectionState.NotFound, null, SteamDetectionError.NotFound, null);
    }

    public static SteamDetectionResult Error(SteamDetectionError errorCode, string? detail)
    {
        if (errorCode is SteamDetectionError.None or SteamDetectionError.NotFound)
        {
            throw new ArgumentOutOfRangeException(nameof(errorCode), "An error result needs an error code.");
        }

        return new SteamDetectionResult(SteamDetectionState.Error, null, errorCode, detail);
    }
}
