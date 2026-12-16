using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using ProjectFree.Domain.Store;
using ProjectFree.Steam.Store;

namespace ProjectFree.SecurityTests;

/// <summary>The Steam store response is untrusted network input. It must be bounded and sanitized.</summary>
public sealed class StoreApiSecurityTests
{
    [Fact]
    public async Task GetAppDetailsAsync_UntrustedImageUrls_AreRemoved()
    {
        const string payload =
            """
            {
              "620": {
                "success": true,
                "data": {
                  "steam_appid": 620,
                  "name": "Portal 2",
                  "header_image": "http://shared.akamai.steamstatic.com/header.jpg",
                  "capsule_image": "https://steamstatic.com.evil.example/capsule.jpg"
                }
              }
            }
            """;
        var handler = new SingleResponseHandler(HttpStatusCode.OK, payload);
        using var httpClient = CreateHttpClient(handler);
        var client = new SteamStoreApiClient(httpClient, NullLogger<SteamStoreApiClient>.Instance);

        var result = await client.GetAppDetailsAsync(620, "english");

        Assert.Equal(StoreGameApiState.Found, result.State);
        Assert.Equal(string.Empty, result.Game!.HeaderImageUrl);
        Assert.Equal(string.Empty, result.Game.CapsuleImageUrl);
    }

    [Fact]
    public async Task GetAppDetailsAsync_HtmlMarkup_IsRemovedFromTextFields()
    {
        const string payload =
            """
            {
              "620": {
                "success": true,
                "data": {
                  "steam_appid": 620,
                  "name": "<img src=x onerror=alert(1)>Bold</b> Game",
                  "short_description": "<script>alert(1)</script>Safe text",
                  "developers": ["<b>Valve</b>"],
                  "publishers": ["Valve"],
                  "genres": [{ "description": "<i>Action</i>" }]
                }
              }
            }
            """;
        var handler = new SingleResponseHandler(HttpStatusCode.OK, payload);
        using var httpClient = CreateHttpClient(handler);
        var client = new SteamStoreApiClient(httpClient, NullLogger<SteamStoreApiClient>.Instance);

        var result = await client.GetAppDetailsAsync(620, "english");

        var game = Assert.IsType<StoreGameDetails>(result.Game);
        Assert.Equal("Bold Game", game.Name);
        Assert.Equal("alert(1)Safe text", game.ShortDescription);
        Assert.Equal(["Valve"], game.Developers);
        Assert.Equal(["Action"], game.Genres);
        Assert.DoesNotContain('<', game.Name);
        Assert.DoesNotContain('>', game.ShortDescription);
    }

    [Fact]
    public async Task GetAppDetailsAsync_OversizedListsAndText_AreCapped()
    {
        var publishers = string.Join(",", Enumerable.Range(0, 30).Select(index => $"\"Publisher {index}\""));
        var payload = $$"""
            {
              "620": {
                "success": true,
                "data": {
                  "steam_appid": 620,
                  "name": "{{new string('N', 500)}}",
                  "publishers": [{{publishers}}]
                }
              }
            }
            """;
        var handler = new SingleResponseHandler(HttpStatusCode.OK, payload);
        using var httpClient = CreateHttpClient(handler);
        var client = new SteamStoreApiClient(httpClient, NullLogger<SteamStoreApiClient>.Instance);

        var result = await client.GetAppDetailsAsync(620, "english");

        var game = Assert.IsType<StoreGameDetails>(result.Game);
        Assert.Equal(300, game.Name.Length);
        Assert.Equal(20, game.Publishers.Count);
    }

    [Fact]
    public async Task GetAppDetailsAsync_ResponseWithoutContentLengthAboveLimit_IsRejected()
    {
        var handler = new SingleResponseHandler(HttpStatusCode.OK, new OversizedUnknownLengthContent((1024 * 1024) + 1));
        using var httpClient = CreateHttpClient(handler);
        var client = new SteamStoreApiClient(httpClient, NullLogger<SteamStoreApiClient>.Instance);

        var result = await client.GetAppDetailsAsync(620, "english");

        Assert.Equal(StoreGameApiState.Error, result.State);
        Assert.Equal(StoreGameError.InvalidResponse, result.ErrorCode);
    }

    [Fact]
    public async Task GetAppDetailsAsync_RedirectResponse_IsNotFollowed()
    {
        var handler = new SingleResponseHandler(HttpStatusCode.Found, string.Empty);
        using var httpClient = CreateHttpClient(handler);
        var client = new SteamStoreApiClient(httpClient, NullLogger<SteamStoreApiClient>.Instance);

        var result = await client.GetAppDetailsAsync(620, "english");

        Assert.Equal(StoreGameApiState.Error, result.State);
        Assert.Equal(StoreGameError.HttpError, result.ErrorCode);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(Uri.UriSchemeHttps, request.RequestUri!.Scheme);
        Assert.Equal("store.steampowered.com", request.RequestUri.Host);
    }

    [Fact]
    public async Task GetAppDetailsAsync_RequestUsesOnlyFixedHostAndParameters()
    {
        const string payload = """{ "4294967295": { "success": false } }""";
        var handler = new SingleResponseHandler(HttpStatusCode.OK, payload);
        using var httpClient = CreateHttpClient(handler);
        var client = new SteamStoreApiClient(httpClient, NullLogger<SteamStoreApiClient>.Instance);

        var result = await client.GetAppDetailsAsync(uint.MaxValue, "english");

        Assert.Equal(StoreGameApiState.NotFound, result.State);
        var requestUri = Assert.Single(handler.Requests).RequestUri!;
        Assert.Equal("https", requestUri.Scheme);
        Assert.Equal("store.steampowered.com", requestUri.Host);
        Assert.Equal("/api/appdetails", requestUri.AbsolutePath);
        Assert.Equal("?appids=4294967295&l=english&cc=us", requestUri.Query);
    }

    private static HttpClient CreateHttpClient(HttpMessageHandler handler)
    {
        return new HttpClient(handler, disposeHandler: false)
        {
            BaseAddress = SteamStoreApiClient.BaseAddress,
            Timeout = Timeout.InfiniteTimeSpan
        };
    }

    private sealed class SingleResponseHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _statusCode;
        private readonly string? _json;
        private readonly HttpContent? _content;

        public SingleResponseHandler(HttpStatusCode statusCode, string json)
        {
            _statusCode = statusCode;
            _json = json;
        }

        public SingleResponseHandler(HttpStatusCode statusCode, HttpContent content)
        {
            _statusCode = statusCode;
            _content = content;
        }

        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Requests.Add(request);
            var response = new HttpResponseMessage(_statusCode)
            {
                Content = _content ?? new StringContent(_json ?? string.Empty, Encoding.UTF8, "application/json"),
                RequestMessage = request
            };
            return Task.FromResult(response);
        }
    }

    private sealed class OversizedUnknownLengthContent : HttpContent
    {
        private readonly int _length;

        public OversizedUnknownLengthContent(int length)
        {
            _length = length;
            Headers.ContentType = new MediaTypeHeaderValue("application/json");
        }

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            return WriteAsync(stream);
        }

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }

        private async Task WriteAsync(Stream stream)
        {
            var chunk = new byte[16 * 1024];
            Array.Fill(chunk, (byte)'a');
            var remaining = _length;
            while (remaining > 0)
            {
                var count = Math.Min(chunk.Length, remaining);
                await stream.WriteAsync(chunk.AsMemory(0, count));
                remaining -= count;
            }
        }
    }
}
