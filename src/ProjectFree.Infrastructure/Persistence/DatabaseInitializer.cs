using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using ProjectFree.Infrastructure.Paths;

namespace ProjectFree.Infrastructure.Persistence;

/// <summary>
/// Creates the SQLite schema through ordered, transactional migrations and tracks the
/// applied version in PRAGMA user_version. A corrupt database file is never deleted:
/// it is moved aside to a timestamped backup so it can be inspected later.
/// </summary>
public sealed class DatabaseInitializer
{
    private const int SqliteCorrupt = 11;
    private const int SqliteNotADatabase = 26;

    private static readonly IReadOnlyList<Migration> Migrations =
    [
        new Migration(
            1,
            "initial_state",
            """
            CREATE TABLE IF NOT EXISTS settings (
                key TEXT PRIMARY KEY NOT NULL CHECK (length(key) BETWEEN 1 AND 128),
                value TEXT NOT NULL CHECK (length(value) <= 4096),
                updated_at TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS operations (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                timestamp_utc TEXT NOT NULL,
                level TEXT NOT NULL CHECK (level IN ('Info', 'Warning', 'Error')),
                event_code TEXT NOT NULL CHECK (length(event_code) BETWEEN 1 AND 100),
                detail TEXT NOT NULL DEFAULT '' CHECK (length(detail) <= 500)
            );

            CREATE INDEX IF NOT EXISTS ix_operations_timestamp ON operations (id DESC);
            """),
        new Migration(
            2,
            "store_game_cache",
            """
            CREATE TABLE IF NOT EXISTS store_game_cache (
                app_id INTEGER NOT NULL CHECK (app_id > 0 AND app_id <= 4294967295),
                language_code TEXT NOT NULL CHECK (length(language_code) BETWEEN 2 AND 16),
                name TEXT NOT NULL CHECK (length(name) BETWEEN 1 AND 300),
                short_description TEXT NOT NULL CHECK (length(short_description) <= 4000),
                details_json TEXT NOT NULL CHECK (length(details_json) <= 65536),
                fetched_at_utc TEXT NOT NULL,
                PRIMARY KEY (app_id, language_code)
            );
            """)
    ];

    private readonly AppPaths _paths;
    private readonly SqliteConnectionFactory _connectionFactory;
    private readonly ILogger<DatabaseInitializer> _logger;

    public DatabaseInitializer(
        AppPaths paths,
        SqliteConnectionFactory connectionFactory,
        ILogger<DatabaseInitializer> logger)
    {
        _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        _connectionFactory = connectionFactory ?? throw new ArgumentNullException(nameof(connectionFactory));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(_paths.RootDirectory);

        try
        {
            await MigrateAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (SqliteException exception) when (IsCorruption(exception))
        {
            _logger.LogCritical(
                exception,
                "The local database is corrupt. The file will be preserved and a new database will be created.");

            await RecoverCorruptDatabaseAsync(cancellationToken).ConfigureAwait(false);
            await MigrateAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task MigrateAsync(CancellationToken cancellationToken)
    {
        await using var connection = await _connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using (var journalCommand = connection.CreateCommand())
        {
            // WAL improves concurrency for the background logger and UI reads.
            journalCommand.CommandText = "PRAGMA journal_mode = WAL;";
            await journalCommand.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        }

        var currentVersion = await GetUserVersionAsync(connection, cancellationToken).ConfigureAwait(false);
        if (currentVersion > Migrations[^1].Version)
        {
            throw new InvalidOperationException(
                $"Database schema version {currentVersion} is newer than this app supports ({Migrations[^1].Version}).");
        }

        foreach (var migration in Migrations.Where(m => m.Version > currentVersion).OrderBy(m => m.Version))
        {
            await using var transaction = (SqliteTransaction)await connection
                .BeginTransactionAsync(cancellationToken)
                .ConfigureAwait(false);

            try
            {
                await using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = migration.Sql;
                    await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                }

                await using (var versionCommand = connection.CreateCommand())
                {
                    versionCommand.Transaction = transaction;
                    versionCommand.CommandText = string.Create(
                        CultureInfo.InvariantCulture,
                        $"PRAGMA user_version = {migration.Version};");
                    await versionCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                }

                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
                _logger.LogInformation(
                    "Database migration {MigrationVersion} ({MigrationName}) applied.",
                    migration.Version,
                    migration.Name);
            }
            catch
            {
                await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                throw;
            }
        }
    }

    private static async Task<int> GetUserVersionAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version;";
        var value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return Convert.ToInt32(value, CultureInfo.InvariantCulture);
    }

    private async Task RecoverCorruptDatabaseAsync(CancellationToken cancellationToken)
    {
        SqliteConnection.ClearAllPools();
        var suffix = DateTimeOffset.UtcNow.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture);

        foreach (var path in new[]
                 {
                     _paths.DatabasePath,
                     _paths.DatabasePath + "-wal",
                     _paths.DatabasePath + "-shm"
                 })
        {
            if (!File.Exists(path))
            {
                continue;
            }

            var backupPath = $"{path}.corrupt-{suffix}";
            File.Move(path, backupPath, overwrite: false);
            _logger.LogWarning("Preserved a corrupt database file as {CorruptBackupFileName}.", Path.GetFileName(backupPath));
        }

        await Task.CompletedTask.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    private static bool IsCorruption(SqliteException exception)
    {
        return exception.SqliteErrorCode is SqliteCorrupt or SqliteNotADatabase;
    }

    private sealed record Migration(int Version, string Name, string Sql);
}
