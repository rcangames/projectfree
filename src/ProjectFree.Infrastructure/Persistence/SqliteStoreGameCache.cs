using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using ProjectFree.Core.Abstractions.Store;
using ProjectFree.Domain.Store;

namespace ProjectFree.Infrastructure.Persistence;

/// <summary>SQLite-backed cache for public Steam store metadata. No account or ownership data is stored.</summary>
public sealed class SqliteStoreGameCache(
    SqliteConnectionFactory connectionFactory,
    ILogger<SqliteStoreGameCache> logger) : IStoreGameCache
{
    private const int MaxDetailsJsonLength = 65536;

    private readonly SqliteConnectionFactory _connectionFactory =
        connectionFactory ?? throw new ArgumentNullException(nameof(connectionFactory));
    private readonly ILogger<SqliteStoreGameCache> _logger =
        logger ?? throw new ArgumentNullException(nameof(logger));

    public async Task<StoreCachedGame?> GetAsync(
        uint appId,
        string languageCode,
        CancellationToken cancellationToken = default)
    {
        var language = ValidateLanguage(languageCode);
        if (appId == 0)
        {
            return null;
        }

        await using var connection = await _connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT details_json, language_code, fetched_at_utc
            FROM store_game_cache
            WHERE app_id = $appId AND language_code = $language;
            """;
        command.Parameters.AddWithValue("$appId", (long)appId);
        command.Parameters.AddWithValue("$language", language);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        var json = reader.GetString(0);
        var storedLanguage = reader.GetString(1);
        var rawTimestamp = reader.GetString(2);

        if (!DateTimeOffset.TryParse(
                rawTimestamp,
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var fetchedAtUtc))
        {
            _logger.LogWarning("A cached store entry for AppID {AppId} has an invalid timestamp and was ignored.", appId);
            return null;
        }

        try
        {
            var details = JsonSerializer.Deserialize<StoreGameDetails>(json);
            if (details is null || details.AppId != appId)
            {
                _logger.LogWarning("A cached store entry for AppID {AppId} was invalid and ignored.", appId);
                return null;
            }

            return new StoreCachedGame(details, storedLanguage, fetchedAtUtc);
        }
        catch (JsonException exception)
        {
            _logger.LogWarning(exception, "A cached store entry for AppID {AppId} could not be read and was ignored.", appId);
            return null;
        }
    }

    public async Task SetAsync(
        uint appId,
        string languageCode,
        StoreGameDetails details,
        DateTimeOffset fetchedAtUtc,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(details);
        if (appId == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(appId), "The AppID must be greater than zero.");
        }

        if (details.AppId != appId)
        {
            throw new ArgumentException("The details do not belong to the given AppID.", nameof(details));
        }

        var language = ValidateLanguage(languageCode);
        var json = JsonSerializer.Serialize(details);
        if (json.Length > MaxDetailsJsonLength)
        {
            throw new ArgumentException(
                $"Cached store details cannot exceed {MaxDetailsJsonLength} characters.",
                nameof(details));
        }

        await using var connection = await _connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO store_game_cache (app_id, language_code, name, short_description, details_json, fetched_at_utc)
            VALUES ($appId, $language, $name, $description, $json, $fetchedAt)
            ON CONFLICT(app_id, language_code) DO UPDATE SET
                name = excluded.name,
                short_description = excluded.short_description,
                details_json = excluded.details_json,
                fetched_at_utc = excluded.fetched_at_utc;
            """;
        command.Parameters.AddWithValue("$appId", (long)appId);
        command.Parameters.AddWithValue("$language", language);
        command.Parameters.AddWithValue("$name", details.Name);
        command.Parameters.AddWithValue("$description", details.ShortDescription);
        command.Parameters.AddWithValue("$json", json);
        command.Parameters.AddWithValue("$fetchedAt", fetchedAtUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static string ValidateLanguage(string languageCode)
    {
        return StoreGameLanguages.NormalizeCode(languageCode);
    }
}
