using System.Text.Json;
using Microsoft.Extensions.Logging;
using ProjectFree.Infrastructure.Logging;

namespace ProjectFree.SecurityTests;

public sealed class LogSanitizerTests
{
    [Theory]
    [InlineData("password=hunter2", "hunter2")]
    [InlineData("passwd: letmein", "letmein")]
    [InlineData("{\"password\":\"s3cr3t\"}", "s3cr3t")]
    [InlineData("token=abc123", "abc123")]
    [InlineData("access_token=abc.def.ghi", "abc.def.ghi")]
    [InlineData("refresh_token=refresh-value", "refresh-value")]
    [InlineData("client_secret=top-secret", "top-secret")]
    [InlineData("api_key=ABC123", "ABC123")]
    [InlineData("Cookie: session=xyz", "xyz")]
    [InlineData("steamLoginSecure=secret-cookie-value", "secret-cookie-value")]
    [InlineData("steamRememberLogin=remember-value", "remember-value")]
    [InlineData("Authorization: Bearer abc.def-123", "abc.def-123")]
    [InlineData("standalone Bearer eyJhbGciOi.payload.sig", "eyJhbGciOi.payload.sig")]
    [InlineData("webapi_token=web-api-value", "web-api-value")]
    public void Sanitize_RemovesSecretValues(string input, string secret)
    {
        var result = LogSanitizer.Sanitize(input);

        Assert.DoesNotContain(secret, result, StringComparison.Ordinal);
        Assert.Contains(LogSanitizer.RedactedMarker, result, StringComparison.Ordinal);
    }

    [Fact]
    public void Sanitize_RemovesWindowsUserFolderName()
    {
        var result = LogSanitizer.Sanitize(@"Steam path C:\Users\alice\AppData\Local\Steam\steam.exe");

        Assert.Equal(@"Steam path C:\Users\[user]\AppData\Local\Steam\steam.exe", result);
        Assert.DoesNotContain("alice", result, StringComparison.Ordinal);
    }

    [Fact]
    public void Sanitize_RemovesUnixUserFolderName()
    {
        var result = LogSanitizer.Sanitize("/home/alice/.local/share/ProjectFree/projectfree.db");

        Assert.Equal("/home/[user]/.local/share/ProjectFree/projectfree.db", result);
        Assert.DoesNotContain("alice", result, StringComparison.Ordinal);
    }

    [Fact]
    public void Sanitize_RemovesEmailAndSteamId()
    {
        var result = LogSanitizer.Sanitize("owner alice@example.com id 76561198000000000");

        Assert.Equal("owner [email] id [steamid]", result);
    }

    [Fact]
    public void Sanitize_LeavesHarmlessLogTextUnchanged()
    {
        const string text = "Steam installation detected. Source=registry Libraries=2 Running=True.";

        Assert.Equal(text, LogSanitizer.Sanitize(text));
        Assert.Equal(string.Empty, LogSanitizer.Sanitize(null));
        Assert.Equal(string.Empty, LogSanitizer.Sanitize(string.Empty));
    }
}

public sealed class FileLoggerProviderTests
{
    [Fact]
    public async Task FileLogger_WritesSanitizedJsonLinesAndHonorsMinimumLevel()
    {
        using var temp = new TestDirectory();
        var logDirectory = Path.Combine(temp.Path, "logs");
        var provider = new FileLoggerProvider(logDirectory, LogLevel.Information, retentionDays: 7);
        var logger = provider.CreateLogger("ProjectFree.SecurityTests");

        logger.LogDebug("debug message must not be written");
        logger.LogInformation(@"Steam found for password=hunter2 at C:\Users\alice\Steam");
        logger.LogError(new InvalidOperationException("token=abc123"), "Detection failed");

        provider.Dispose();
        provider.Dispose();

        var file = Assert.Single(Directory.GetFiles(logDirectory, "projectfree-*.log"));
        var lines = await File.ReadAllLinesAsync(file);
        Assert.Equal(2, lines.Length);

        using var first = JsonDocument.Parse(lines[0]);
        Assert.Equal("Information", first.RootElement.GetProperty("Level").GetString());
        Assert.Equal("ProjectFree.SecurityTests", first.RootElement.GetProperty("Category").GetString());
        var firstMessage = first.RootElement.GetProperty("Message").GetString() ?? string.Empty;
        Assert.DoesNotContain("hunter2", firstMessage, StringComparison.Ordinal);
        Assert.DoesNotContain("alice", firstMessage, StringComparison.Ordinal);
        Assert.Contains(LogSanitizer.RedactedMarker, firstMessage, StringComparison.Ordinal);
        Assert.Contains("[user]", firstMessage, StringComparison.Ordinal);

        using var second = JsonDocument.Parse(lines[1]);
        Assert.Equal("Error", second.RootElement.GetProperty("Level").GetString());
        var exceptionText = second.RootElement.GetProperty("Exception").GetString() ?? string.Empty;
        Assert.DoesNotContain("abc123", exceptionText, StringComparison.Ordinal);
        Assert.Contains(LogSanitizer.RedactedMarker, exceptionText, StringComparison.Ordinal);
    }

    [Fact]
    public void Constructor_RejectsInvalidArguments()
    {
        Assert.Throws<ArgumentException>(() => new FileLoggerProvider(" ", LogLevel.Information, 7));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FileLoggerProvider(Path.GetTempPath(), LogLevel.Information, 0));
    }
}
