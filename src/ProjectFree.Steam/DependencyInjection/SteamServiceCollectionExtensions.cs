using System.Net;
using Microsoft.Extensions.DependencyInjection;
using ProjectFree.Core.Abstractions.Steam;
using ProjectFree.Core.Abstractions.Store;
using ProjectFree.Steam.Detection;
using ProjectFree.Steam.Libraries;
using ProjectFree.Steam.Runtime;
using ProjectFree.Steam.Store;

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

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(_ => new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            AutomaticDecompression = DecompressionMethods.All,
            ConnectTimeout = TimeSpan.FromSeconds(5),
            PooledConnectionLifetime = TimeSpan.FromMinutes(5)
        });
        services.AddSingleton(provider => new HttpClient(
            provider.GetRequiredService<SocketsHttpHandler>(),
            disposeHandler: false)
        {
            BaseAddress = SteamStoreApiClient.BaseAddress,
            Timeout = Timeout.InfiniteTimeSpan
        });
        services.AddSingleton<IStoreGameApiClient, SteamStoreApiClient>();
        services.AddSingleton<IStoreGameService, StoreGameService>();
        return services;
    }
}
