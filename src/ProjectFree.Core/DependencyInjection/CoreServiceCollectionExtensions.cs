using Microsoft.Extensions.DependencyInjection;
using ProjectFree.Core.Abstractions.Localization;
using ProjectFree.Core.Abstractions.Settings;
using ProjectFree.Core.Localization;
using ProjectFree.Core.Services;

namespace ProjectFree.Core.DependencyInjection;

public static class CoreServiceCollectionExtensions
{
    /// <summary>
    /// Registers cross-cutting Core services. Set <see cref="LocalizationService.Current"/>
    /// before calling this method so XAML bindings and injected views share one instance.
    /// </summary>
    public static IServiceCollection AddProjectFreeCore(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        var localization = LocalizationService.Current;
        services.AddSingleton(localization);
        services.AddSingleton<ILocalizationService>(localization);
        services.AddSingleton<IUserPreferencesService, UserPreferencesService>();
        return services;
    }
}
