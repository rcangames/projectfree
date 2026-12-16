using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;

namespace ProjectFree.Infrastructure.Logging;

/// <summary>
/// Writes structured JSON-lines logs to daily files. Logging calls only enqueue into a bounded
/// channel; one background task performs file I/O, so callers do not block on disk writes.
/// Every line passes through <see cref="LogSanitizer"/>.
/// </summary>
public sealed class FileLoggerProvider : ILoggerProvider
{
    private const int QueueCapacity = 2048;

    private readonly string _logDirectory;
    private readonly LogLevel _minimumLevel;
    private readonly int _retentionDays;
    private readonly Channel<LogLine> _channel;
    private readonly Task _writerTask;
    private int _disposed;

    public FileLoggerProvider(
        string logDirectory,
        LogLevel minimumLevel = LogLevel.Information,
        int retentionDays = 7)
    {
        if (string.IsNullOrWhiteSpace(logDirectory))
        {
            throw new ArgumentException("A log directory is required.", nameof(logDirectory));
        }

        if (retentionDays < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(retentionDays));
        }

        _logDirectory = logDirectory;
        _minimumLevel = minimumLevel;
        _retentionDays = retentionDays;
        _channel = Channel.CreateBounded<LogLine>(new BoundedChannelOptions(QueueCapacity)
        {
            FullMode = BoundedChannelFullMode.DropWrite,
            SingleReader = true,
            SingleWriter = false
        });
        _writerTask = Task.Run(WriteLoopAsync);

        TryDeleteExpiredLogs();
    }

    public ILogger CreateLogger(string categoryName)
    {
        return new FileLogger(this, categoryName);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _channel.Writer.TryComplete();
        try
        {
            _writerTask.Wait(TimeSpan.FromSeconds(5));
        }
        catch (AggregateException)
        {
            // A failing log writer must never crash application shutdown.
        }
    }

    internal bool IsEnabled(LogLevel level)
    {
        return level != LogLevel.None && level >= _minimumLevel;
    }

    internal void Enqueue(LogLine line)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        _channel.Writer.TryWrite(line);
    }

    private async Task WriteLoopAsync()
    {
        StreamWriter? writer = null;
        DateOnly? openDate = null;
        Directory.CreateDirectory(_logDirectory);

        try
        {
            await foreach (var line in _channel.Reader.ReadAllAsync().ConfigureAwait(false))
            {
                var lineDate = DateOnly.FromDateTime(line.TimestampUtc.UtcDateTime);
                if (writer is null || openDate != lineDate)
                {
                    if (writer is not null)
                    {
                        await writer.DisposeAsync().ConfigureAwait(false);
                    }

                    var path = Path.Combine(
                        _logDirectory,
                        $"projectfree-{lineDate.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}.log");
                    var stream = new FileStream(
                        path,
                        FileMode.Append,
                        FileAccess.Write,
                        FileShare.ReadWrite,
                        bufferSize: 4096,
                        FileOptions.Asynchronous | FileOptions.SequentialScan);
                    writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                    openDate = lineDate;
                }

                var json = JsonSerializer.Serialize(new LogPayload(
                    line.TimestampUtc,
                    line.Level.ToString(),
                    line.Category,
                    line.EventId,
                    LogSanitizer.Sanitize(line.Message),
                    line.Exception is null ? null : LogSanitizer.Sanitize(line.Exception)));

                await writer.WriteLineAsync(json).ConfigureAwait(false);
                await writer.FlushAsync().ConfigureAwait(false);
            }
        }
        catch (IOException)
        {
            // Disk errors are not recoverable from inside the logger. Dropping the stream prevents
            // an unobserved task exception during shutdown.
        }
        catch (UnauthorizedAccessException)
        {
            // Same as above: logging must not crash the application.
        }
        finally
        {
            if (writer is not null)
            {
                await writer.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    private void TryDeleteExpiredLogs()
    {
        try
        {
            if (!Directory.Exists(_logDirectory))
            {
                return;
            }

            var cutoff = DateTime.UtcNow.AddDays(-_retentionDays);
            foreach (var file in Directory.EnumerateFiles(_logDirectory, "projectfree-*.log"))
            {
                if (File.GetLastWriteTimeUtc(file) < cutoff)
                {
                    File.Delete(file);
                }
            }
        }
        catch (IOException)
        {
            // Cleanup is best effort and must not block startup.
        }
        catch (UnauthorizedAccessException)
        {
            // Same as above.
        }
    }

    internal sealed record LogLine(
        DateTimeOffset TimestampUtc,
        LogLevel Level,
        string Category,
        int EventId,
        string Message,
        string? Exception);

    private sealed record LogPayload(
        DateTimeOffset Timestamp,
        string Level,
        string Category,
        int EventId,
        string Message,
        string? Exception);

    private sealed class FileLogger(FileLoggerProvider provider, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return provider.IsEnabled(logLevel);
        }

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            ArgumentNullException.ThrowIfNull(formatter);
            var message = formatter(state, exception);
            provider.Enqueue(new LogLine(
                DateTimeOffset.UtcNow,
                logLevel,
                category,
                eventId.Id,
                message,
                exception?.ToString()));
        }
    }
}
