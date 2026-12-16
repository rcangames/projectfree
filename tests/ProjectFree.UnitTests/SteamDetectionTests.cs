using Microsoft.Extensions.Logging.Abstractions;
using ProjectFree.Core.Abstractions.Settings;
using ProjectFree.Core.Abstractions.Steam;
using ProjectFree.Domain.Operations;
using ProjectFree.Domain.Steam;
using ProjectFree.Steam;
using ProjectFree.Steam.Detection;

namespace ProjectFree.UnitTests;

public sealed class SteamDetectionServiceTests
{
    private static readonly IReadOnlyList<SteamLibrary> SampleLibraries =
    [
        new SteamLibrary(@"C:\Steam", true, 2),
        new SteamLibrary(@"D:\SteamLibrary", false, 0)
    ];

    [Fact]
    public async Task DetectAsync_WhenInstallationFound_ReturnsInstallationAndRecordsOperation()
    {
        using var temp = new TestDirectory();
        var install = CreateFakeInstall(temp);
        var store = new MemoryOperationStore();
        var before = DateTimeOffset.UtcNow.AddSeconds(-1);
        var service = CreateService(
            store,
            locate: (_, _) => Task.FromResult<SteamInstallCandidate?>(
                new SteamInstallCandidate(install, "registry")),
            libraries: () => SampleLibraries,
            probe: () => true);

        var result = await service.DetectAsync();

        Assert.Equal(SteamDetectionState.Found, result.State);
        var installation = Assert.IsType<SteamInstallation>(result.Installation);
        Assert.Equal(Path.GetFullPath(install), installation.InstallPath);
        Assert.Equal(Path.Combine(Path.GetFullPath(install), "steam.exe"), installation.ExecutablePath);
        Assert.Equal("registry", installation.Source);
        Assert.True(installation.IsRunning);
        Assert.InRange(installation.DetectedAtUtc, before, DateTimeOffset.UtcNow.AddSeconds(1));
        Assert.Equal(2, installation.Libraries.Count);

        var operation = Assert.Single(store.Records);
        Assert.Equal(OperationEvents.SteamFound, operation.EventCode);
        Assert.Equal(OperationLevel.Info, operation.Level);
        Assert.Equal("registry", operation.Detail);
    }

    [Fact]
    public async Task DetectAsync_WhenNoInstallation_ReturnsNotFoundAndRecordsOperation()
    {
        var store = new MemoryOperationStore();
        var service = CreateService(
            store,
            locate: (_, _) => Task.FromResult<SteamInstallCandidate?>(null),
            libraries: () => [],
            probe: () => false);

        var result = await service.DetectAsync();

        Assert.Equal(SteamDetectionState.NotFound, result.State);
        Assert.Null(result.Installation);
        Assert.Equal(SteamDetectionError.NotFound, result.ErrorCode);
        var operation = Assert.Single(store.Records);
        Assert.Equal(OperationEvents.SteamNotFound, operation.EventCode);
    }

    [Fact]
    public async Task DetectAsync_WhenSteamAppsFolderIsMissing_ReturnsInvalidInstallationError()
    {
        using var temp = new TestDirectory();
        var store = new MemoryOperationStore();
        File.WriteAllText(Path.Combine(temp.Path, "steam.exe"), string.Empty);
        var service = CreateService(
            store,
            locate: (_, _) => Task.FromResult<SteamInstallCandidate?>(
                new SteamInstallCandidate(temp.Path, "preferred")),
            libraries: () => [],
            probe: () => true);

        var result = await service.DetectAsync();

        Assert.Equal(SteamDetectionState.Error, result.State);
        Assert.Equal(SteamDetectionError.InvalidInstallation, result.ErrorCode);
        Assert.Equal(OperationLevel.Error, Assert.Single(store.Records).Level);
        Assert.Equal(OperationEvents.SteamError, store.Records[0].EventCode);
    }

    [Fact]
    public async Task DetectAsync_WhenAccessIsDenied_ReturnsAccessDeniedError()
    {
        using var temp = new TestDirectory();
        Directory.CreateDirectory(Path.Combine(temp.Path, "steamapps"));
        var store = new MemoryOperationStore();
        var service = CreateService(
            store,
            locate: (_, _) => Task.FromResult<SteamInstallCandidate?>(
                new SteamInstallCandidate(temp.Path, "preferred")),
            libraries: () => throw new UnauthorizedAccessException("denied"),
            probe: () => false);

        var result = await service.DetectAsync();

        Assert.Equal(SteamDetectionState.Error, result.State);
        Assert.Equal(SteamDetectionError.AccessDenied, result.ErrorCode);
        Assert.Equal("denied", result.ErrorDetail);
        Assert.Equal(OperationEvents.SteamError, Assert.Single(store.Records).EventCode);
    }

    [Fact]
    public async Task DetectAsync_WhenLocatorThrowsIoException_ReturnsUnexpectedError()
    {
        var store = new MemoryOperationStore();
        var service = CreateService(
            store,
            locate: (_, _) => throw new IOException("disk error"),
            libraries: () => [],
            probe: () => false);

        var result = await service.DetectAsync();

        Assert.Equal(SteamDetectionState.Error, result.State);
        Assert.Equal(SteamDetectionError.Unexpected, result.ErrorCode);
    }

    [Fact]
    public async Task DetectAsync_WhenOperationStoreFails_StillReturnsDetectionResult()
    {
        using var temp = new TestDirectory();
        var install = CreateFakeInstall(temp);
        var store = new MemoryOperationStore { ThrowOnAdd = true };
        var service = CreateService(
            store,
            locate: (_, _) => Task.FromResult<SteamInstallCandidate?>(
                new SteamInstallCandidate(install, "registry")),
            libraries: () => SampleLibraries,
            probe: () => true);

        var result = await service.DetectAsync();

        Assert.Equal(SteamDetectionState.Found, result.State);
    }

    [Fact]
    public async Task DetectAsync_WhenProcessProbeFails_ReportsNotRunning()
    {
        using var temp = new TestDirectory();
        var install = CreateFakeInstall(temp);
        var store = new MemoryOperationStore();
        var service = CreateService(
            store,
            locate: (_, _) => Task.FromResult<SteamInstallCandidate?>(
                new SteamInstallCandidate(install, "registry")),
            libraries: () => SampleLibraries,
            probe: () => throw new InvalidOperationException("process list unavailable"));

        var result = await service.DetectAsync();

        Assert.Equal(SteamDetectionState.Found, result.State);
        Assert.False(result.Installation!.IsRunning);
    }

    [Fact]
    public async Task DetectAsync_PassesPreferredPathToLocator()
    {
        string? received = null;
        var store = new MemoryOperationStore();
        var service = CreateService(
            store,
            locate: (preferred, _) =>
            {
                received = preferred;
                return Task.FromResult<SteamInstallCandidate?>(null);
            },
            libraries: () => [],
            probe: () => false);

        await service.DetectAsync(@"E:\CustomSteam");

        Assert.Equal(@"E:\CustomSteam", received);
    }

    [Fact]
    public async Task DetectAsync_Cancellation_IsPropagated()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var store = new MemoryOperationStore();
        var service = CreateService(
            store,
            locate: (_, token) =>
            {
                token.ThrowIfCancellationRequested();
                return Task.FromResult<SteamInstallCandidate?>(null);
            },
            libraries: () => [],
            probe: () => false);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => service.DetectAsync(cancellationToken: cancellation.Token));
        Assert.Empty(store.Records);
    }

    private static string CreateFakeInstall(TestDirectory temp)
    {
        var install = temp.CreateDirectory("Steam");
        File.WriteAllText(Path.Combine(install, "steam.exe"), string.Empty);
        Directory.CreateDirectory(Path.Combine(install, "steamapps"));
        return install;
    }

    private static SteamDetectionService CreateService(
        IOperationLogStore store,
        Func<string?, CancellationToken, Task<SteamInstallCandidate?>> locate,
        Func<IReadOnlyList<SteamLibrary>> libraries,
        Func<bool> probe)
    {
        return new SteamDetectionService(
            new FakeLocator(locate),
            new FakeLibraryReader(libraries),
            new FakeProcessProbe(probe),
            store,
            NullLogger<SteamDetectionService>.Instance);
    }

    private sealed class FakeLocator(
        Func<string?, CancellationToken, Task<SteamInstallCandidate?>> locate) : ISteamInstallationLocator
    {
        public Task<SteamInstallCandidate?> LocateAsync(string? preferredPath, CancellationToken cancellationToken = default)
        {
            return locate(preferredPath, cancellationToken);
        }
    }

    private sealed class FakeLibraryReader(Func<IReadOnlyList<SteamLibrary>> read) : ISteamLibraryReader
    {
        public Task<IReadOnlyList<SteamLibrary>> ReadLibrariesAsync(string installPath, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(read());
        }
    }

    private sealed class FakeProcessProbe(Func<bool> probe) : ISteamProcessProbe
    {
        public bool IsSteamRunning()
        {
            return probe();
        }
    }

    private sealed class MemoryOperationStore : IOperationLogStore
    {
        public List<OperationRecord> Records { get; } = [];

        public bool ThrowOnAdd { get; init; }

        public Task AddAsync(
            OperationLevel level,
            string eventCode,
            string? detail = null,
            DateTimeOffset? timestampUtc = null,
            CancellationToken cancellationToken = default)
        {
            if (ThrowOnAdd)
            {
                throw new InvalidOperationException("store unavailable");
            }

            Records.Add(new OperationRecord(Records.Count + 1, timestampUtc ?? DateTimeOffset.UtcNow, level, eventCode, detail ?? string.Empty));
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<OperationRecord>> GetRecentAsync(int limit = 10, CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyList<OperationRecord>>(Records.TakeLast(limit).Reverse().ToArray());
        }
    }
}

public sealed class CompositeSteamInstallationLocatorTests
{
    [Fact]
    public async Task LocateAsync_PreferredPathWinsOverProviders()
    {
        using var temp = new TestDirectory();
        var preferred = CreateFakeInstall(temp, "Preferred");
        var environment = CreateFakeInstall(temp, "Environment");
        var locator = CreateLocator(new FakeProvider("environment", environment));

        var result = await locator.LocateAsync(preferred);

        Assert.NotNull(result);
        Assert.Equal(Path.GetFullPath(preferred), result.InstallPath);
        Assert.Equal("preferred", result.Source);
    }

    [Fact]
    public async Task LocateAsync_InvalidPreferredPath_FallsBackToNextProvider()
    {
        using var temp = new TestDirectory();
        var environment = CreateFakeInstall(temp, "Environment");
        var locator = CreateLocator(
            new FakeProvider("environment", environment),
            new FakeProvider("registry", Path.Combine(temp.Path, "DoesNotExist")));

        var result = await locator.LocateAsync("relative\\Steam");

        Assert.NotNull(result);
        Assert.Equal(Path.GetFullPath(environment), result.InstallPath);
        Assert.Equal("environment", result.Source);
    }

    [Fact]
    public async Task LocateAsync_RejectsTraversalPathsAndCandidatesWithoutSteamExecutable()
    {
        using var temp = new TestDirectory();
        var empty = temp.CreateDirectory("Empty");
        var valid = CreateFakeInstall(temp, "Valid");
        var locator = CreateLocator(
            new FakeProvider("registry", Path.Combine(temp.Path, "Steam", "..", "Steam"), empty),
            new FakeProvider("default_path", valid));

        var result = await locator.LocateAsync(null);

        Assert.NotNull(result);
        Assert.Equal(Path.GetFullPath(valid), result.InstallPath);
        Assert.Equal("default_path", result.Source);
    }

    [Fact]
    public async Task LocateAsync_ProviderFailure_DoesNotStopOtherProviders()
    {
        using var temp = new TestDirectory();
        var valid = CreateFakeInstall(temp, "Valid");
        var locator = CreateLocator(
            new ThrowingProvider("registry"),
            new FakeProvider("environment", valid));

        var result = await locator.LocateAsync(null);

        Assert.NotNull(result);
        Assert.Equal("environment", result.Source);
    }

    [Fact]
    public async Task LocateAsync_NoValidCandidate_ReturnsNull()
    {
        using var temp = new TestDirectory();
        var locator = CreateLocator(new FakeProvider("registry", temp.Path));

        var result = await locator.LocateAsync(null);

        Assert.Null(result);
    }

    private static string CreateFakeInstall(TestDirectory temp, string name)
    {
        var path = temp.CreateDirectory(name);
        File.WriteAllText(Path.Combine(path, "steam.exe"), string.Empty);
        return path;
    }

    private static CompositeSteamInstallationLocator CreateLocator(params ISteamInstallPathProvider[] providers)
    {
        return new CompositeSteamInstallationLocator(
            providers,
            NullLogger<CompositeSteamInstallationLocator>.Instance);
    }

    private sealed class FakeProvider(string source, params string[] paths) : ISteamInstallPathProvider
    {
        public string Source => source;

        public IReadOnlyList<string> GetCandidatePaths()
        {
            return paths;
        }
    }

    private sealed class ThrowingProvider(string source) : ISteamInstallPathProvider
    {
        public string Source => source;

        public IReadOnlyList<string> GetCandidatePaths()
        {
            throw new InvalidOperationException("simulated provider failure");
        }
    }
}
