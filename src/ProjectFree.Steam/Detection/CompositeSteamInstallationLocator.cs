using Microsoft.Extensions.Logging;
using ProjectFree.Core.Abstractions.Steam;
using ProjectFree.Steam.Libraries;

namespace ProjectFree.Steam.Detection;

/// <summary>
/// Tries the saved (preferred) path first, then every registered provider in order.
/// A candidate is accepted only when it is an absolute, traversal-free path that contains steam.exe.
/// </summary>
public sealed class CompositeSteamInstallationLocator : ISteamInstallationLocator
{
    private readonly IReadOnlyList<ISteamInstallPathProvider> _providers;
    private readonly ILogger<CompositeSteamInstallationLocator> _logger;

    public CompositeSteamInstallationLocator(
        IEnumerable<ISteamInstallPathProvider> providers,
        ILogger<CompositeSteamInstallationLocator> logger)
    {
        ArgumentNullException.ThrowIfNull(providers);
        _providers = providers.ToArray();
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public Task<SteamInstallCandidate?> LocateAsync(
        string? preferredPath,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var candidates = new List<SteamInstallCandidate>();
        if (!string.IsNullOrWhiteSpace(preferredPath))
        {
            candidates.Add(new SteamInstallCandidate(preferredPath.Trim(), "preferred"));
        }

        foreach (var provider in _providers)
        {
            try
            {
                foreach (var path in provider.GetCandidatePaths())
                {
                    if (!string.IsNullOrWhiteSpace(path))
                    {
                        candidates.Add(new SteamInstallCandidate(path.Trim(), provider.Source));
                    }
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogWarning(
                    exception,
                    "Steam path provider {SteamPathProvider} failed. Other sources will still be checked.",
                    provider.Source);
            }
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var candidate in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!SteamPathValidator.TryNormalize(candidate.InstallPath, out var normalizedPath))
            {
                _logger.LogDebug(
                    "A Steam path candidate from {SteamSource} was rejected because it is not an absolute path.",
                    candidate.Source);
                continue;
            }

            if (!seen.Add(normalizedPath))
            {
                continue;
            }

            var executablePath = Path.Combine(normalizedPath, "steam.exe");
            if (File.Exists(executablePath))
            {
                return Task.FromResult<SteamInstallCandidate?>(
                    new SteamInstallCandidate(normalizedPath, candidate.Source));
            }
        }

        return Task.FromResult<SteamInstallCandidate?>(null);
    }
}
