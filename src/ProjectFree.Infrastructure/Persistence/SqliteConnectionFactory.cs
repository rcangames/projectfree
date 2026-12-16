using Microsoft.Data.Sqlite;
using ProjectFree.Infrastructure.Paths;

namespace ProjectFree.Infrastructure.Persistence;

/// <summary>Creates configured SQLite connections. Callers own and dispose the returned connection.</summary>
public sealed class SqliteConnectionFactory(AppPaths paths)
{
    private readonly AppPaths _paths = paths ?? throw new ArgumentNullException(nameof(paths));

    public string ConnectionString { get; } = BuildConnectionString(
        (paths ?? throw new ArgumentNullException(nameof(paths))).DatabasePath);

    public static string BuildConnectionString(string databasePath)
    {
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared,
            ForeignKeys = true,
            Pooling = true,
            DefaultTimeout = 5
        };

        return builder.ToString();
    }

    public async Task<SqliteConnection> OpenAsync(CancellationToken cancellationToken = default)
    {
        var connection = new SqliteConnection(ConnectionString);
        try
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

            await using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA busy_timeout = 5000; PRAGMA foreign_keys = ON;";
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }
}
