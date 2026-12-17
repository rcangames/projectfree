using Microsoft.Extensions.DependencyInjection;
using ProjectFree.Core.Abstractions.Library;
using ProjectFree.Library.Manifests;
using ProjectFree.Library.Runtime;

namespace ProjectFree.Library.DependencyInjection;

public static class LibraryServiceCollectionExtensions
{
    /// <summary>Registers the local game library scanner and the Steam-based game launcher.</summary>
    public static IServiceCollection AddProjectFreeLibrary(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton<IGameLibraryService, GameLibraryService>();
        services.AddSingleton<IGameLauncher, SteamGameLauncher>();
        services.AddSingleton<IGameFileVerifier, GameFileVerifier>();
        return services;
    }
}
