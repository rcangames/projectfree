using Microsoft.Extensions.DependencyInjection;
using ProjectFree.Core.Abstractions.Settings;
using ProjectFree.Core.Abstractions.Store;
using ProjectFree.Infrastructure.Paths;
using ProjectFree.Infrastructure.Persistence;

namespace ProjectFree.Infrastructure.DependencyInjection;

public static class InfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddProjectFreeInfrastructure(this IServiceCollection services, AppPaths paths)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(paths);

        services.AddSingleton(paths);
        services.AddSingleton<IAppDataLocation>(paths);
        services.AddSingleton<SqliteConnectionFactory>();
        services.AddSingleton<DatabaseInitializer>();
        services.AddSingleton<ISettingsStore, SqliteSettingsStore>();
        services.AddSingleton<IOperationLogStore, SqliteOperationLogStore>();
        services.AddSingleton<IStoreGameCache, SqliteStoreGameCache>();
        return services;
    }
}
