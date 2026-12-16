using System.Globalization;
using ProjectFree.Core.Abstractions.Settings;
using ProjectFree.Domain.Operations;

namespace ProjectFree.Infrastructure.Persistence;

/// <summary>Stores recent user-facing operations in SQLite. Only sanitized, non-sensitive detail is stored.</summary>
public sealed class SqliteOperationLogStore(SqliteConnectionFactory connectionFactory) : IOperationLogStore
{
    private const int MaxEventCodeLength = 100;
    private const int MaxDetailLength = 500;

    private readonly SqliteConnectionFactory _connectionFactory =
        connectionFactory ?? throw new ArgumentNullException(nameof(connectionFactory));

    public async Task AddAsync(
        OperationLevel level,
        string eventCode,
        string? detail = null,
        DateTimeOffset? timestampUtc = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(eventCode) || eventCode.Length > MaxEventCodeLength)
        {
            throw new ArgumentException(
                $"Event codes must contain 1 to {MaxEventCodeLength} characters.",
                nameof(eventCode));
        }

        if (!Enum.IsDefined(level))
        {
            throw new ArgumentOutOfRangeException(nameof(level));
        }

        var safeDetail = detail ?? string.Empty;
        if (safeDetail.Length > MaxDetailLength)
        {
            safeDetail = safeDetail[..MaxDetailLength];
        }

        var timestamp = (timestampUtc ?? DateTimeOffset.UtcNow).ToUniversalTime()
            .ToString("O", CultureInfo.InvariantCulture);

        await using var connection = await _connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO operations (timestamp_utc, level, event_code, detail)
            VALUES ($timestamp, $level, $eventCode, $detail);
            """;
        command.Parameters.AddWithValue("$timestamp", timestamp);
        command.Parameters.AddWithValue("$level", level.ToString());
        command.Parameters.AddWithValue("$eventCode", eventCode);
        command.Parameters.AddWithValue("$detail", safeDetail);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<OperationRecord>> GetRecentAsync(
        int limit = 10,
        CancellationToken cancellationToken = default)
    {
        if (limit is < 1 or > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(limit), "Limit must be between 1 and 100.");
        }

        await using var connection = await _connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT id, timestamp_utc, level, event_code, detail
            FROM operations
            ORDER BY id DESC
            LIMIT $limit;
            """;
        command.Parameters.AddWithValue("$limit", limit);

        var records = new List<OperationRecord>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var rawTimestamp = reader.GetString(1);
            var parsedTimestamp = DateTimeOffset.TryParse(
                rawTimestamp,
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var timestamp)
                ? timestamp
                : DateTimeOffset.MinValue;

            var level = Enum.TryParse<OperationLevel>(reader.GetString(2), ignoreCase: true, out var parsedLevel)
                ? parsedLevel
                : OperationLevel.Info;

            records.Add(new OperationRecord(
                reader.GetInt64(0),
                parsedTimestamp,
                level,
                reader.GetString(3),
                reader.GetString(4)));
        }

        return records;
    }
}
