using Microsoft.Extensions.Logging;
using ProjectFree.Core.Abstractions.Settings;
using ProjectFree.Core.Abstractions.Steam;
using ProjectFree.Domain.Operations;
using ProjectFree.Domain.Steam;

namespace ProjectFree.Steam;

/// <summary>
/// Coordinates installation lookup, library discovery and the running-state probe.
/// Every outcome is logged and recorded as a sanitized operation. Unexpected failures are
/// converted into an error result instead of crashing the caller.
/// </summary>
public sealed class SteamDetectionService(
    ISteamInstallationLocator locator,
    ISteamLibraryReader libraryReader,
    ISteamProcessProbe processProbe,
    IOperationLogStore operationStore,
    ILogger<SteamDetectionService> logger) : ISteamDetectionService
{
    private readonly ISteamInstallationLocator _locator = locator ?? throw new ArgumentNullException(nameof(locator));
    private readonly ISteamLibraryReader _libraryReader = libraryReader ?? throw new ArgumentNullException(nameof(libraryReader));
    private readonly ISteamProcessProbe _processProbe = processProbe ?? throw new ArgumentNullException(nameof(processProbe));
    private readonly IOperationLogStore _operationStore = operationStore ?? throw new ArgumentNullException(nameof(operationStore));
    private readonly ILogger<SteamDetectionService> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public async Task<SteamDetectionResult> DetectAsync(
        string? preferredPath = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var candidate = await _locator.LocateAsync(preferredPath, cancellationToken).ConfigureAwait(false);
            if (candidate is null)
            {
                _logger.LogInformation("Steam installation was not found by automatic detection.");
                await TryRecordOperationAsync(OperationLevel.Info, OperationEvents.SteamNotFound, null, cancellationToken)
                    .ConfigureAwait(false);
                return SteamDetectionResult.NotFound();
            }

            var steamAppsPath = Path.Combine(candidate.InstallPath, "steamapps");
            if (!Directory.Exists(steamAppsPath))
            {
                _logger.LogWarning(
                    "Steam candidate from {SteamSource} is invalid: the steamapps folder is missing.",
                    candidate.Source);
                await TryRecordOperationAsync(OperationLevel.Error, OperationEvents.SteamError, null, cancellationToken)
                    .ConfigureAwait(false);
                return SteamDetectionResult.Error(
                    SteamDetectionError.InvalidInstallation,
                    "The steamapps folder is missing from the detected Steam installation.");
            }

            var libraries = await _libraryReader.ReadLibrariesAsync(candidate.InstallPath, cancellationToken)
                .ConfigureAwait(false);
            var isRunning = ReadRunningState();

            var detectedAt = DateTimeOffset.UtcNow;
            var installation = new SteamInstallation(
                candidate.InstallPath,
                Path.Combine(candidate.InstallPath, "steam.exe"),
                isRunning,
                libraries,
                candidate.Source,
                detectedAt);

            _logger.LogInformation(
                "Steam installation detected. Source={SteamSource} Libraries={LibraryCount} Running={IsSteamRunning}.",
                candidate.Source,
                libraries.Count,
                isRunning);

            await TryRecordOperationAsync(
                    OperationLevel.Info,
                    OperationEvents.SteamFound,
                    candidate.Source,
                    cancellationToken)
                .ConfigureAwait(false);

            return SteamDetectionResult.Found(installation);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (UnauthorizedAccessException exception)
        {
            _logger.LogWarning(exception, "Steam detection failed because access was denied.");
            await TryRecordOperationAsync(OperationLevel.Error, OperationEvents.SteamError, null, cancellationToken)
                .ConfigureAwait(false);
            return SteamDetectionResult.Error(SteamDetectionError.AccessDenied, exception.Message);
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        {
            _logger.LogWarning(exception, "Steam detection failed while reading local data.");
            await TryRecordOperationAsync(OperationLevel.Error, OperationEvents.SteamError, null, cancellationToken)
                .ConfigureAwait(false);
            return SteamDetectionResult.Error(SteamDetectionError.Unexpected, exception.Message);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Steam detection failed with an unexpected error.");
            await TryRecordOperationAsync(OperationLevel.Error, OperationEvents.SteamError, null, cancellationToken)
                .ConfigureAwait(false);
            return SteamDetectionResult.Error(SteamDetectionError.Unexpected, exception.GetType().Name);
        }
    }

    private bool ReadRunningState()
    {
        try
        {
            return _processProbe.IsSteamRunning();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogWarning(exception, "The Steam running state could not be read. Reporting it as not running.");
            return false;
        }
    }

    private async Task TryRecordOperationAsync(
        OperationLevel level,
        string eventCode,
        string? detail,
        CancellationToken cancellationToken)
    {
        try
        {
            await _operationStore.AddAsync(level, eventCode, detail, cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            // A failed history write must not change the detection result the user sees.
            _logger.LogWarning(exception, "The detection outcome could not be written to the operation history.");
        }
    }
}
