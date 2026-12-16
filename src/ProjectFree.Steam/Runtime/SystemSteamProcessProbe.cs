using System.Diagnostics;
using Microsoft.Extensions.Logging;
using ProjectFree.Core.Abstractions.Steam;

namespace ProjectFree.Steam.Runtime;

/// <summary>Detects the running Steam client by its process name (steam.exe on Windows).</summary>
public sealed class SystemSteamProcessProbe(ILogger<SystemSteamProcessProbe> logger) : ISteamProcessProbe
{
    private readonly ILogger<SystemSteamProcessProbe> _logger =
        logger ?? throw new ArgumentNullException(nameof(logger));

    public bool IsSteamRunning()
    {
        Process[] processes;
        try
        {
            processes = Process.GetProcessesByName("steam");
        }
        catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException or System.ComponentModel.Win32Exception)
        {
            _logger.LogDebug(exception, "The Steam process list could not be read.");
            return false;
        }

        if (processes.Length == 0)
        {
            return false;
        }

        foreach (var process in processes)
        {
            process.Dispose();
        }

        return true;
    }
}
