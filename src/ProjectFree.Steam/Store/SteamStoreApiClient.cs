using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using ProjectFree.Core.Abstractions.Store;
using ProjectFree.Domain.Store;

namespace ProjectFree.Steam.Store;

/// <summary>
/// Fetches public app details from the Steam store API over HTTPS. The request target is fixed,
/// redirects are not followed, responses are limited to 1 MiB, and transient failures are retried
/// a limited number of times with a short backoff.
/// </summary>
public sealed class SteamStoreApiClient : IStoreGameApiClient
{
    public static readonly Uri BaseAddress = new("https://store.steampowered.com/", UriKind.Absolute);

    private const int MaxResponseBytes = 1024 * 1024;
    private const int MaxAttempts = 3;
    private const int MaxNameLength = 300;
    private const int MaxDescriptionLength = 4000;
    private const int MaxListItems = 20;
    private const int MaxListItemLength = 200;
    private const int MaxLanguagesLength = 2000;
    private const int MaxUrlLength = 2048;

    private static readonly TimeSpan DefaultRequestTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan FirstRetryDelay = TimeSpan.FromMilliseconds(200);

    private readonly HttpClient _httpClient;
    private readonly ILogger<SteamStoreApiClient> _logger;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly TimeSpan _requestTimeout;

    public SteamStoreApiClient(
        HttpClient httpClient,
        ILogger<SteamStoreApiClient> logger,
        Func<TimeSpan, CancellationToken, Task>? delay = null,
        TimeSpan? requestTimeout = null)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _delay = delay ?? Task.Delay;
        _requestTimeout = requestTimeout ?? DefaultRequestTimeout;
    }

    public async Task<StoreGameApiResult> GetAppDetailsAsync(
        uint appId,
        string steamLanguage,
        CancellationToken cancellationToken = default)
    {
        if (appId == 0)
        {
            return StoreGameApiResult.Error(StoreGameError.InvalidAppId, "The AppID must be greater than zero.");
        }

        var language = string.Equals(steamLanguage, "turkish", StringComparison.OrdinalIgnoreCase)
            ? "turkish"
            : "english";

        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            var outcome = await SendOnceAsync(appId, language, cancellationToken).ConfigureAwait(false);
            if (!outcome.ShouldRetry || attempt == MaxAttempts)
            {
                return outcome.Result;
            }

            var delay = TimeSpan.FromMilliseconds(FirstRetryDelay.TotalMilliseconds * (1 << (attempt - 1)));
            _logger.LogWarning(
                "A Steam store request for AppID {AppId} failed with {ErrorCode}. Retrying in {DelayMilliseconds} ms.",
                appId,
                outcome.Result.ErrorCode,
                delay.TotalMilliseconds);

            await _delay(delay, cancellationToken).ConfigureAwait(false);
        }

        return StoreGameApiResult.Error(StoreGameError.Unexpected, "The retry loop ended without a result.");
    }

    private async Task<AttemptOutcome> SendOnceAsync(uint appId, string language, CancellationToken cancellationToken)
    {
        var relativeUri =
            $"api/appdetails?appids={appId.ToString(CultureInfo.InvariantCulture)}&l={language}&cc=us";
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(BaseAddress, relativeUri));
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.UserAgent.ParseAdd("ProjectFree/0.1");

        if (request.RequestUri is null || request.RequestUri.Scheme != Uri.UriSchemeHttps)
        {
            return AttemptOutcome.AsPermanent(StoreGameApiResult.Error(
                StoreGameError.InvalidResponse,
                "The store request target was not HTTPS."));
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(_requestTimeout);

        try
        {
            using var response = await _httpClient
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                .ConfigureAwait(false);

            if (response.RequestMessage?.RequestUri is { } responseUri
                && responseUri.Scheme != Uri.UriSchemeHttps)
            {
                return AttemptOutcome.AsPermanent(StoreGameApiResult.Error(
                    StoreGameError.InvalidResponse,
                    "The store response did not come from HTTPS."));
            }

            var statusCode = (int)response.StatusCode;
            if (statusCode is 429 or 500 or 502 or 503 or 504)
            {
                return AttemptOutcome.AsRetryable(StoreGameApiResult.Error(
                    StoreGameError.HttpError,
                    $"The Steam store returned HTTP {statusCode.ToString(CultureInfo.InvariantCulture)}."));
            }

            if (!response.IsSuccessStatusCode)
            {
                return AttemptOutcome.AsPermanent(StoreGameApiResult.Error(
                    StoreGameError.HttpError,
                    $"The Steam store returned HTTP {statusCode.ToString(CultureInfo.InvariantCulture)}."));
            }

            if (response.Content.Headers.ContentLength is > MaxResponseBytes)
            {
                return AttemptOutcome.AsPermanent(StoreGameApiResult.Error(
                    StoreGameError.InvalidResponse,
                    "The Steam store response exceeded the allowed size."));
            }

            var bytes = await ReadLimitedAsync(response.Content, timeoutCts.Token).ConfigureAwait(false);
            if (bytes is null)
            {
                return AttemptOutcome.AsPermanent(StoreGameApiResult.Error(
                    StoreGameError.InvalidResponse,
                    "The Steam store response exceeded the allowed size."));
            }

            return AttemptOutcome.AsPermanent(ParseResponse(bytes, appId));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return AttemptOutcome.AsRetryable(StoreGameApiResult.Error(
                StoreGameError.Timeout,
                "The Steam store request timed out."));
        }
        catch (HttpRequestException exception)
        {
            return AttemptOutcome.AsRetryable(StoreGameApiResult.Error(
                StoreGameError.Network,
                exception.Message));
        }
    }

    private static async Task<byte[]?> ReadLimitedAsync(HttpContent content, CancellationToken cancellationToken)
    {
        await using var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];

        while (true)
        {
            var read = await stream.ReadAsync(chunk.AsMemory(0, chunk.Length), cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                return buffer.ToArray();
            }

            if (buffer.Length + read > MaxResponseBytes)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }
    }

    private static StoreGameApiResult ParseResponse(byte[] bytes, uint appId)
    {
        try
        {
            using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 32 });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty(appId.ToString(CultureInfo.InvariantCulture), out var entry)
                || entry.ValueKind != JsonValueKind.Object
                || !entry.TryGetProperty("success", out var successElement)
                || successElement.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                return StoreGameApiResult.Error(
                    StoreGameError.InvalidResponse,
                    "The Steam store response had an unexpected shape.");
            }

            if (!successElement.GetBoolean())
            {
                return StoreGameApiResult.NotFound();
            }

            if (!entry.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
            {
                return StoreGameApiResult.Error(
                    StoreGameError.InvalidResponse,
                    "The Steam store response did not contain app details.");
            }

            if (!data.TryGetProperty("steam_appid", out var appIdElement)
                || appIdElement.ValueKind != JsonValueKind.Number
                || !appIdElement.TryGetUInt32(out var returnedAppId)
                || returnedAppId != appId)
            {
                return StoreGameApiResult.Error(
                    StoreGameError.InvalidResponse,
                    "The Steam store response AppID did not match the request.");
            }

            var name = CleanText(GetString(data, "name"), MaxNameLength);
            if (name.Length == 0)
            {
                return StoreGameApiResult.Error(
                    StoreGameError.InvalidResponse,
                    "The Steam store response did not contain a game name.");
            }

            var type = CleanText(GetString(data, "type"), 40).ToLowerInvariant();
            var platforms = data.TryGetProperty("platforms", out var platformsElement)
                && platformsElement.ValueKind == JsonValueKind.Object
                ? platformsElement
                : default;
            var release = data.TryGetProperty("release_date", out var releaseElement)
                && releaseElement.ValueKind == JsonValueKind.Object
                ? releaseElement
                : default;

            var game = new StoreGameDetails(
                appId,
                name,
                type.Length > 0 ? type : "other",
                CleanText(GetString(data, "short_description"), MaxDescriptionLength),
                CleanImageUrl(GetString(data, "header_image")),
                CleanImageUrl(GetString(data, "capsule_image")),
                ReadStringList(data, "developers"),
                ReadStringList(data, "publishers"),
                ReadGenres(data),
                ReadBoolean(platforms, "windows"),
                ReadBoolean(platforms, "mac"),
                ReadBoolean(platforms, "linux"),
                CleanText(GetString(release, "date"), 120),
                ReadBoolean(release, "coming_soon"),
                data.TryGetProperty("is_free", out var isFreeElement) && isFreeElement.ValueKind == JsonValueKind.True,
                ReadPriceText(data),
                CleanText(GetString(data, "supported_languages"), MaxLanguagesLength));

            return StoreGameApiResult.Found(game);
        }
        catch (JsonException)
        {
            return StoreGameApiResult.Error(
                StoreGameError.InvalidResponse,
                "The Steam store response was not valid JSON.");
        }
    }

    private static string? GetString(JsonElement element, string propertyName)
    {
        return element.ValueKind == JsonValueKind.Object
            && element.TryGetProperty(propertyName, out var property)
            && property.ValueKind == JsonValueKind.String
            ? property.GetString()
            : null;
    }

    private static bool ReadBoolean(JsonElement element, string propertyName)
    {
        return element.ValueKind == JsonValueKind.Object
            && element.TryGetProperty(propertyName, out var property)
            && property.ValueKind == JsonValueKind.True;
    }

    private static IReadOnlyList<string> ReadStringList(JsonElement data, string propertyName)
    {
        if (!data.TryGetProperty(propertyName, out var array) || array.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var values = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in array.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String)
            {
                continue;
            }

            var value = CleanText(item.GetString(), MaxListItemLength);
            if (value.Length > 0 && seen.Add(value))
            {
                values.Add(value);
                if (values.Count == MaxListItems)
                {
                    break;
                }
            }
        }

        return values;
    }

    private static IReadOnlyList<string> ReadGenres(JsonElement data)
    {
        if (!data.TryGetProperty("genres", out var array) || array.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var values = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in array.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var value = CleanText(GetString(item, "description"), MaxListItemLength);
            if (value.Length > 0 && seen.Add(value))
            {
                values.Add(value);
                if (values.Count == MaxListItems)
                {
                    break;
                }
            }
        }

        return values;
    }

    private static string ReadPriceText(JsonElement data)
    {
        if (!data.TryGetProperty("price_overview", out var price)
            || price.ValueKind != JsonValueKind.Object)
        {
            return string.Empty;
        }

        return CleanText(GetString(price, "final_formatted"), 64);
    }

    private static string CleanImageUrl(string? rawUrl)
    {
        if (string.IsNullOrWhiteSpace(rawUrl) || rawUrl.Length > MaxUrlLength)
        {
            return string.Empty;
        }

        if (!Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !string.IsNullOrEmpty(uri.UserInfo))
        {
            return string.Empty;
        }

        var host = uri.Host;
        if (!host.Equals("steamstatic.com", StringComparison.OrdinalIgnoreCase)
            && !host.EndsWith(".steamstatic.com", StringComparison.OrdinalIgnoreCase))
        {
            return string.Empty;
        }

        return uri.AbsoluteUri;
    }

    private static string CleanText(string? raw, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        var decoded = WebUtility.HtmlDecode(raw);
        var builder = new StringBuilder(Math.Min(decoded.Length, maxLength + 32));
        var inTag = false;
        var pendingSpace = false;

        for (var index = 0; index < decoded.Length; index++)
        {
            var current = decoded[index];
            if (inTag)
            {
                if (current == '>')
                {
                    inTag = false;
                }

                continue;
            }

            if (current == '<')
            {
                if (IsLineBreakTag(decoded, index))
                {
                    pendingSpace = builder.Length > 0;
                }

                inTag = true;
                continue;
            }

            if (char.IsWhiteSpace(current) || char.IsControl(current))
            {
                if (builder.Length > 0)
                {
                    pendingSpace = true;
                }

                continue;
            }

            if (pendingSpace && builder.Length > 0)
            {
                builder.Append(' ');
            }

            pendingSpace = false;
            builder.Append(current);
        }

        var result = builder.ToString().Trim();
        return result.Length <= maxLength ? result : result[..maxLength].TrimEnd();
    }

    private static bool IsLineBreakTag(string text, int tagStart)
    {
        return tagStart + 2 < text.Length
            && (text[tagStart + 1] is 'b' or 'B')
            && (text[tagStart + 2] is 'r' or 'R');
    }

    private sealed record AttemptOutcome(StoreGameApiResult Result, bool ShouldRetry)
    {
        public static AttemptOutcome AsRetryable(StoreGameApiResult result) => new(result, true);

        public static AttemptOutcome AsPermanent(StoreGameApiResult result) => new(result, false);
    }
}
