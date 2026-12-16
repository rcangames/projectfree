using Microsoft.Extensions.DependencyInjection;
using ProjectFree.Core.Abstractions.Steam;
using ProjectFree.Steam.Detection;
using ProjectFree.Steam.Libraries;
using ProjectFree.Steam.Runtime;

namespace ProjectFree.Steam.DependencyInjection;

public static class SteamServiceCollectionExtensions
{
    /// <summary>
    /// Registers Steam detection. Providers are resolved in order: environment override,
    /// Windows registry, then standard installation folders. A saved path is tried before these.
    /// </summary>
    public static IServiceCollection AddProjectFreeSteam(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton<ISteamInstallPathProvider, EnvironmentSteamPathProvider>();
        services.AddSingleton<ISteamInstallPathProvider, RegistrySteamPathProvider>();
        services.AddSingleton<ISteamInstallPathProvider, DefaultPathSteamPathProvider>();
        services.AddSingleton<ISteamInstallationLocator, CompositeSteamInstallationLocator>();
        services.AddSingleton<ISteamLibraryReader, SteamLibraryReader>();
        services.AddSingleton<ISteamProcessProbe, SystemSteamProcessProbe>();
        services.AddSingleton<ISteamDetectionService, SteamDetectionService>();
        return services;
    }
}
