using System.Net;
using System.Net.NetworkInformation;
using System.Text.Json;

namespace Sked.Core;

/// <summary>Network failures translated into something a student can act on.</summary>
public abstract record ApiError
{
    public sealed record CannotConnect(string Host) : ApiError;
    public sealed record TimedOut : ApiError;
    public sealed record Offline : ApiError;
    public sealed record NotLoadedYet : ApiError;
    public sealed record Server(int Status, string? Message) : ApiError;
    public sealed record BadResponse : ApiError;

    /// <summary>Worth retrying automatically.</summary>
    internal bool IsTransient => this is TimedOut or NotLoadedYet || this is Server { Status: >= 500 };

    /// <summary>A connection error with no network at all is reported as "offline".</summary>
    internal ApiError OfflineAware() =>
        this is CannotConnect && !NetworkInterface.GetIsNetworkAvailable() ? new Offline() : this;
}

public sealed class ApiException(ApiError error) : Exception(error.ToString())
{
    public ApiError Error { get; } = error;
}

/// <summary>A fetched schedule with what the offline cache needs.</summary>
public sealed record Fetched(ScheduleResponse Response, string Body, string? ETag);

/// <summary>Talks to the skedd server.</summary>
public sealed class Api
{
    /// <summary>Production server; <c>SKED_SERVER_URL</c> overrides it for development.</summary>
    public const string Production = "https://rasp.relya.ru";

    public static string ServerUrl()
    {
        var url = Environment.GetEnvironmentVariable("SKED_SERVER_URL");
        return url is not null && (url.StartsWith("http://", StringComparison.Ordinal) || url.StartsWith("https://", StringComparison.Ordinal))
            ? url
            : Production;
    }

    private readonly string _base;
    private readonly HttpClient _http;

    public Api(string baseUrl)
    {
        _base = baseUrl.TrimEnd('/');
        _http = new HttpClient(new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All })
        {
            Timeout = TimeSpan.FromSeconds(15),
        };
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
    }

    /// <summary>All groups of both buildings.</summary>
    public async Task<List<GroupInfo>> GroupsAsync()
    {
        var (body, _) = await GetAsync("/groups", null, null) ?? throw new ApiException(new ApiError.BadResponse());
        return Json.Parse<GroupsResponse>(body)?.Groups ?? throw new ApiException(new ApiError.BadResponse());
    }

    /// <summary>
    /// The whole known schedule of one group across buildings. With the cached
    /// ETag the server answers 304 and <c>null</c> means "unchanged".
    /// </summary>
    public async Task<Fetched?> ScheduleAsync(string group, string? etag)
    {
        if (await GetAsync("/schedule", ("group", group), etag) is not var (body, newEtag)) return null;
        var response = Json.Parse<ScheduleResponse>(body) ?? throw new ApiException(new ApiError.BadResponse());
        return new Fetched(response, body, newEtag);
    }

    private async Task<(string Body, string? ETag)?> GetAsync(string path, (string Key, string Value)? query, string? etag)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await FetchAsync(path, query, etag);
            }
            catch (ApiException e) when (e.Error.IsTransient && attempt < 3)
            {
                // Exponential backoff: 0.5 s, 1 s…
                await Task.Delay(500 << (attempt - 1));
            }
            catch (ApiException e)
            {
                throw new ApiException(e.Error.OfflineAware());
            }
        }
    }

    private async Task<(string Body, string? ETag)?> FetchAsync(string path, (string Key, string Value)? query, string? etag)
    {
        var url = _base + path;
        if (query is var (key, value)) url += $"?{Uri.EscapeDataString(key)}={Uri.EscapeDataString(value)}";
        var host = Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host : "";

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (etag is not null) request.Headers.TryAddWithoutValidation("If-None-Match", etag);

        HttpResponseMessage response;
        string body;
        try
        {
            response = await _http.SendAsync(request);
            body = await response.Content.ReadAsStringAsync();
        }
        catch (TaskCanceledException)
        {
            throw new ApiException(new ApiError.TimedOut());
        }
        catch (HttpRequestException)
        {
            throw new ApiException(new ApiError.CannotConnect(host));
        }

        using (response)
        {
            var status = (int)response.StatusCode;
            var newEtag = response.Headers.ETag?.ToString();
            return status switch
            {
                >= 200 and <= 299 => (body, newEtag),
                304 => null,
                503 => throw new ApiException(new ApiError.NotLoadedYet()),
                _ => throw new ApiException(new ApiError.Server(status, ErrorMessage(body))),
            };
        }
    }

    /// <summary>The server's <c>{"error": "…"}</c>, if any.</summary>
    private static string? ErrorMessage(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("error", out var e)
                && e.ValueKind == JsonValueKind.String
                ? e.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
