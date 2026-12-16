using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ProjectFree.Core.Abstractions.Settings;
using ProjectFree.Core.DependencyInjection;
using ProjectFree.Core.Localization;
using ProjectFree.Domain.Operations;
using ProjectFree.Infrastructure.DependencyInjection;
using ProjectFree.Infrastructure.Logging;
using ProjectFree.Infrastructure.Paths;
using ProjectFree.Infrastructure.Persistence;
using ProjectFree.Library.DependencyInjection;
using ProjectFree.Presentation.Services;
using ProjectFree.Presentation.ViewModels;
using ProjectFree.Steam.DependencyInjection;
using ProjectFree.UI.Services;
using ProjectFree.UI.Views;

namespace ProjectFree.App;

public partial class App : Application
{
    private ServiceProvider? _services;
    private ILogger<App>? _logger;
    private bool _isShowingError;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        LocalizationService.Current = new LocalizationService();

        try
        {
            var paths = AppPaths.CreateDefault();
            paths.EnsureCreated();

            var fileLogger = new FileLoggerProvider(paths.LogsDirectory, LogLevel.Information, retentionDays: 7);

            var services = new ServiceCollection();
            services.AddLogging(builder =>
            {
                builder.SetMinimumLevel(LogLevel.Information);
                builder.AddProvider(fileLogger);
            });
            services
                .AddProjectFreeInfrastructure(paths)
                .AddProjectFreeSteam()
                .AddProjectFreeLibrary()
                .AddProjectFreeCore();
            services.AddSingleton<IThemeService, ThemeService>();
            services.AddSingleton<IConfirmationService, DialogConfirmationService>();
            services.AddSingleton<SteamStatusViewModel>();
            services.AddSingleton<DashboardViewModel>();
            services.AddSingleton<StoreSearchViewModel>();
            services.AddSingleton<LibraryViewModel>();
            services.AddSingleton<SettingsViewModel>();
            services.AddSingleton<MainViewModel>();
            services.AddSingleton<MainWindow>();

            _services = services.BuildServiceProvider();
            _logger = _services.GetRequiredService<ILogger<App>>();
            HookExceptionHandlers();

            var databaseInitializer = _services.GetRequiredService<DatabaseInitializer>();
            await databaseInitializer.InitializeAsync();

            var preferencesService = _services.GetRequiredService<IUserPreferencesService>();
            var preferences = await preferencesService.LoadAsync();

            LocalizationService.Current.SetLanguage(preferences.LanguageCode);
            _services.GetRequiredService<IThemeService>().Apply(preferences.Theme, preferences.AccentColorHex);

            var version = typeof(App).Assembly.GetName().Version?.ToString(3) ?? "0.1.0";
            _logger.LogInformation(
                "Project Free {AppVersion} starting. OS={OSVersion}",
                version,
                Environment.OSVersion.VersionString);

            var operations = _services.GetRequiredService<IOperationLogStore>();
            try
            {
                await operations.AddAsync(OperationLevel.Info, OperationEvents.AppStarted);
            }
            catch (Exception exception)
            {
                // The operation history is helpful, but it is not required to start the app.
                _logger.LogWarning(exception, "The startup operation could not be recorded.");
            }

            var window = _services.GetRequiredService<MainWindow>();
            var mainViewModel = _services.GetRequiredService<MainViewModel>();
            window.DataContext = mainViewModel;
            MainWindow = window;
            window.Show();

            try
            {
                await mainViewModel.InitializeAsync(preferences);
            }
            catch (Exception exception)
            {
                // The shell is already visible; report the failure without terminating the app.
                _logger.LogError(exception, "Initial page data could not be loaded.");
            }

            _logger.LogInformation("Application startup completed.");
        }
        catch (Exception exception)
        {
            _logger?.LogCritical(exception, "Application startup failed.");
            ShowMessage(
                LocalizationService.Current["App_Fatal_Title"],
                LocalizationService.Current["App_Fatal_Message"]);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _logger?.LogInformation("Application exiting with code {ExitCode}.", e.ApplicationExitCode);
        _services?.Dispose();
        _services = null;
        base.OnExit(e);
    }

    private void HookExceptionHandlers()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _logger?.LogCritical(e.Exception, "An unhandled UI exception occurred.");
        e.Handled = true;

        if (_isShowingError)
        {
            return;
        }

        _isShowingError = true;
        try
        {
            ShowMessage(
                LocalizationService.Current["App_Fatal_Title"],
                LocalizationService.Current["App_Unhandled_Message"]);
        }
        finally
        {
            _isShowingError = false;
        }
    }

    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        _logger?.LogCritical(e.ExceptionObject as Exception, "An unhandled application-domain exception occurred.");
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        _logger?.LogError(e.Exception, "An unobserved task exception occurred.");
        e.SetObserved();
    }

    private static void ShowMessage(string caption, string message)
    {
        MessageBox.Show(message, caption, MessageBoxButton.OK, MessageBoxImage.Error);
    }
}
