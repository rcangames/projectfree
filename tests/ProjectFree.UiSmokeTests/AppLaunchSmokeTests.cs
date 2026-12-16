using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Automation;

namespace ProjectFree.UiSmokeTests;

/// <summary>
/// Windows-only end-to-end smoke test. It starts the real ProjectFree.exe in an isolated
/// data folder, waits for the WPF main window and drives the sidebar through UI Automation.
/// It verifies that XAML loads, resources resolve and every main page can be opened.
/// </summary>
public sealed class AppLaunchSmokeTests
{
    private static readonly (string NavigationId, string TurkishTitle, string EnglishTitle)[] Pages =
    [
        ("steam", "Steam Algılama", "Steam Detection"),
        ("search", "Oyun Arama", "Game Search"),
        ("library", "Oyun Kütüphanesi", "Game Library"),
        ("downloads", "İndirme Yöneticisi", "Download Manager"),
        ("backups", "Yedekleme Yöneticisi", "Backup Manager"),
        ("settings", "Ayarlar", "Settings"),
        ("logs", "Kayıtlar ve Hata Raporları", "Logs and Error Reports"),
        ("about", "Project Free Hakkında", "About Project Free"),
        ("dashboard", "Kontrol Paneli", "Dashboard")
    ];

    [Fact]
    public async Task App_Starts_DetectsSimulatedSteam_AndNavigatesAllMainPages()
    {
        Assert.True(OperatingSystem.IsWindows(), "The UI smoke test requires Windows and the WPF runtime.");

        var executablePath = ResolveAppExecutable();
        using var dataDirectory = new SmokeDataDirectory();
        var fakeSteamDirectory = dataDirectory.CreateFakeSteamInstall();
        using var process = StartApp(executablePath, dataDirectory.Path, fakeSteamDirectory);
        AutomationElement? window = null;

        try
        {
            window = await WaitForMainWindowAsync(process, TimeSpan.FromSeconds(60));
            var pageTitle = await WaitForElementAsync(window, "PageTitleText", TimeSpan.FromSeconds(15));
            var initialTitle = await WaitForNameAsync(
                pageTitle,
                name => name is "Kontrol Paneli" or "Dashboard",
                TimeSpan.FromSeconds(15),
                "initial dashboard title");
            var useTurkish = initialTitle == "Kontrol Paneli";

            foreach (var page in Pages)
            {
                var navigationButton = await WaitForElementAsync(
                    window,
                    page.NavigationId,
                    TimeSpan.FromSeconds(10));
                Invoke(navigationButton, page.NavigationId);

                var expectedTitle = useTurkish ? page.TurkishTitle : page.EnglishTitle;
                await WaitForNameAsync(
                    pageTitle,
                    name => name == expectedTitle,
                    TimeSpan.FromSeconds(10),
                    $"page title after selecting '{page.NavigationId}'");

                if (page.NavigationId == "steam")
                {
                    var statusTitle = await WaitForElementAsync(window, "SteamStatusTitleText", TimeSpan.FromSeconds(10));
                    var expectedStatus = useTurkish ? "Steam kurulumu bulundu" : "Steam installation found";
                    await WaitForNameAsync(
                        statusTitle,
                        name => name == expectedStatus,
                        TimeSpan.FromSeconds(30),
                        "Steam detection status from the simulated installation");
                }

                if (page.NavigationId == "search")
                {
                    var idleTitle = await WaitForElementAsync(window, "StoreIdleTitleText", TimeSpan.FromSeconds(10));
                    var expectedIdleTitle = useTurkish
                        ? "Başlamak için bir AppID girin"
                        : "Enter an AppID to start";
                    await WaitForNameAsync(
                        idleTitle,
                        name => name == expectedIdleTitle,
                        TimeSpan.FromSeconds(10),
                        "game search idle-state title");
                }

                if (page.NavigationId == "library")
                {
                    var emptyTitle = await WaitForElementAsync(window, "LibraryEmptyTitleText", TimeSpan.FromSeconds(10));
                    var expectedEmptyTitle = useTurkish
                        ? "Yüklü oyun bulunamadı"
                        : "No installed games found";
                    await WaitForNameAsync(
                        emptyTitle,
                        name => name == expectedEmptyTitle,
                        TimeSpan.FromSeconds(10),
                        "library empty-state title for the simulated Steam folder");
                }
            }

            Assert.False(process.HasExited, "Project Free exited before the smoke test completed.");
        }
        catch (Exception exception)
        {
            var appLog = ReadAppLog(dataDirectory.Path);
            throw new InvalidOperationException(
                $"{exception.Message}{Environment.NewLine}--- Project Free log ---{Environment.NewLine}{appLog}",
                exception);
        }
        finally
        {
            CloseWindow(window);
            StopProcess(process);
        }
    }

    private static string ResolveAppExecutable()
    {
        var configuredPath = Environment.GetEnvironmentVariable("PROJECTFREE_APP_EXE");
        if (!string.IsNullOrWhiteSpace(configuredPath))
        {
            if (!File.Exists(configuredPath))
            {
                throw new FileNotFoundException(
                    $"PROJECTFREE_APP_EXE points to a missing file: {configuredPath}",
                    configuredPath);
            }

            return Path.GetFullPath(configuredPath);
        }

        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "ProjectFree.sln")))
        {
            directory = directory.Parent;
        }

        if (directory is null)
        {
            throw new InvalidOperationException("The repository root with ProjectFree.sln was not found.");
        }

        var configuration = AppContext.BaseDirectory.Contains(
            $"{Path.DirectorySeparatorChar}Debug{Path.DirectorySeparatorChar}",
            StringComparison.OrdinalIgnoreCase)
            ? "Debug"
            : "Release";

        var candidates = new[]
        {
            Path.Combine(directory.FullName, "src", "ProjectFree.App", "bin", configuration, "net10.0-windows", "win-x64", "ProjectFree.exe"),
            Path.Combine(directory.FullName, "src", "ProjectFree.App", "bin", "Release", "net10.0-windows", "win-x64", "ProjectFree.exe"),
            Path.Combine(directory.FullName, "src", "ProjectFree.App", "bin", "Debug", "net10.0-windows", "win-x64", "ProjectFree.exe")
        };

        return candidates.FirstOrDefault(File.Exists)
            ?? throw new FileNotFoundException(
                "ProjectFree.exe was not found. Build src/ProjectFree.App in Release mode or set PROJECTFREE_APP_EXE.");
    }

    private static Process StartApp(string executablePath, string dataDirectory, string fakeSteamDirectory)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = executablePath,
            WorkingDirectory = Path.GetDirectoryName(executablePath) ?? Environment.CurrentDirectory,
            UseShellExecute = false
        };
        startInfo.Environment["PROJECTFREE_DATA_DIR"] = dataDirectory;
        startInfo.Environment["PROJECTFREE_STEAM_PATH"] = fakeSteamDirectory;

        var process = new Process { StartInfo = startInfo };
        if (!process.Start())
        {
            throw new InvalidOperationException("Project Free could not be started.");
        }

        return process;
    }

    private static async Task<AutomationElement> WaitForMainWindowAsync(Process process, TimeSpan timeout)
    {
        var stopwatch = Stopwatch.StartNew();
        while (stopwatch.Elapsed < timeout)
        {
            if (process.HasExited)
            {
                throw new InvalidOperationException(
                    $"Project Free exited with code {process.ExitCode} before the main window appeared.");
            }

            process.Refresh();
            if (process.MainWindowHandle != IntPtr.Zero)
            {
                var condition = new AndCondition(
                    new PropertyCondition(AutomationElement.ProcessIdProperty, process.Id),
                    new PropertyCondition(AutomationElement.NameProperty, "Project Free"));
                var window = AutomationElement.RootElement.FindFirst(TreeScope.Children, condition);
                if (window is not null)
                {
                    return window;
                }
            }

            await Task.Delay(150);
        }

        throw new TimeoutException("The Project Free main window did not appear within the timeout.");
    }

    private static async Task<AutomationElement> WaitForElementAsync(
        AutomationElement root,
        string automationId,
        TimeSpan timeout)
    {
        var stopwatch = Stopwatch.StartNew();
        var condition = new PropertyCondition(AutomationElement.AutomationIdProperty, automationId);
        while (stopwatch.Elapsed < timeout)
        {
            var element = root.FindFirst(TreeScope.Descendants, condition);
            if (element is not null)
            {
                return element;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException($"UI element with AutomationId '{automationId}' was not found within the timeout.");
    }

    private static async Task<string> WaitForNameAsync(
        AutomationElement element,
        Func<string, bool> predicate,
        TimeSpan timeout,
        string description)
    {
        var stopwatch = Stopwatch.StartNew();
        var lastName = "<none>";
        while (stopwatch.Elapsed < timeout)
        {
            try
            {
                lastName = element.Current.Name;
                if (predicate(lastName))
                {
                    return lastName;
                }
            }
            catch (ElementNotAvailableException)
            {
                lastName = "<element unavailable>";
            }

            await Task.Delay(100);
        }

        throw new TimeoutException($"Expected {description}, but the last UI value was '{lastName}'.");
    }

    private static void Invoke(AutomationElement element, string navigationId)
    {
        if (!element.TryGetCurrentPattern(InvokePattern.Pattern, out var pattern))
        {
            throw new InvalidOperationException($"Navigation item '{navigationId}' does not support InvokePattern.");
        }

        ((InvokePattern)pattern).Invoke();
    }

    private static void CloseWindow(AutomationElement? window)
    {
        if (window is null)
        {
            return;
        }

        try
        {
            if (window.TryGetCurrentPattern(WindowPattern.Pattern, out var pattern))
            {
                ((WindowPattern)pattern).Close();
            }
        }
        catch (ElementNotAvailableException)
        {
            // The window is already gone.
        }
        catch (InvalidOperationException)
        {
            // The window is already closing.
        }
    }

    private static void StopProcess(Process process)
    {
        try
        {
            if (process.WaitForExit(10_000))
            {
                return;
            }
        }
        catch (InvalidOperationException)
        {
            return;
        }

        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }

            process.WaitForExit(5_000);
        }
        catch (InvalidOperationException)
        {
            // The process already exited.
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // The process could not be terminated; test cleanup is best effort.
        }
    }

    private static string ReadAppLog(string dataDirectory)
    {
        var logDirectory = Path.Combine(dataDirectory, "logs");
        if (!Directory.Exists(logDirectory))
        {
            return "(no log file was written)";
        }

        var files = Directory.GetFiles(logDirectory, "projectfree-*.log");
        if (files.Length == 0)
        {
            return "(no log file was written)";
        }

        var builder = new StringBuilder();
        foreach (var file in files.OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream);
                builder.AppendLine(reader.ReadToEnd());
            }
            catch (IOException exception)
            {
                builder.AppendLine($"(could not read {Path.GetFileName(file)}: {exception.Message})");
            }
        }

        return builder.Length == 0 ? "(log file is empty)" : builder.ToString();
    }

    private sealed class SmokeDataDirectory : IDisposable
    {
        public SmokeDataDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "ProjectFreeUiSmokeTests",
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public string CreateFakeSteamInstall()
        {
            var steamDirectory = System.IO.Path.Combine(Path, "FakeSteam");
            Directory.CreateDirectory(System.IO.Path.Combine(steamDirectory, "steamapps"));
            File.WriteAllText(System.IO.Path.Combine(steamDirectory, "steam.exe"), string.Empty);
            return steamDirectory;
        }

        public void Dispose()
        {
            for (var attempt = 0; attempt < 10; attempt++)
            {
                try
                {
                    if (Directory.Exists(Path))
                    {
                        Directory.Delete(Path, recursive: true);
                    }

                    return;
                }
                catch (IOException)
                {
                    Thread.Sleep(200);
                }
                catch (UnauthorizedAccessException)
                {
                    Thread.Sleep(200);
                }
            }
        }
    }
}
