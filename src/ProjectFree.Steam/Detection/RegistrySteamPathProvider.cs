using System.Runtime.Versioning;
using System.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using ProjectFree.Core.Abstractions.Steam;

namespace ProjectFree.Steam.Detection;

/// <summary>
/// Reads the current user's SteamPath value and the machine-wide InstallPath values.
/// Read-only access. The registry is only available, and only queried, on Windows.
/// </summary>
public sealed class RegistrySteamPathProvider(ILogger<RegistrySteamPathProvider> logger) : ISteamInstallPathProvider
{
    private const string SteamRegistryKey = @"Software\Valve\Steam";
    private const string SteamWow64RegistryKey = @"Software\WOW6432Node\Valve\Steam";

    private readonly ILogger<RegistrySteamPathProvider> _logger =
        logger ?? throw new ArgumentNullException(nameof(logger));

    public string Source => "registry";

    public IReadOnlyList<string> GetCandidatePaths()
    {
        if (!OperatingSystem.IsWindows())
        {
            return [];
        }

        return ReadWindowsCandidates();
    }

    [SupportedOSPlatform("windows")]
    private IReadOnlyList<string> ReadWindowsCandidates()
    {
        var candidates = new List<string>(3);

        TryRead(RegistryHive.CurrentUser, RegistryView.Default, SteamRegistryKey, "SteamPath", candidates);
        TryRead(RegistryHive.LocalMachine, RegistryView.Registry64, SteamWow64RegistryKey, "InstallPath", candidates);
        TryRead(RegistryHive.LocalMachine, RegistryView.Registry32, SteamWow64RegistryKey, "InstallPath", candidates);
        TryRead(RegistryHive.LocalMachine, RegistryView.Registry64, SteamRegistryKey, "InstallPath", candidates);
        return candidates;
    }

    [SupportedOSPlatform("windows")]
    private void TryRead(
        RegistryHive hive,
        RegistryView view,
        string subKey,
        string valueName,
        ICollection<string> results)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var key = baseKey.OpenSubKey(subKey, writable: false);
            if (key?.GetValue(valueName) is string value && !string.IsNullOrWhiteSpace(value))
            {
                results.Add(value);
            }
        }
        catch (Exception exception) when (exception is SecurityException or UnauthorizedAccessException or IOException)
        {
            _logger.LogDebug(exception, "A Steam registry location could not be read from {RegistryHive}.", hive);
        }
    }
}
