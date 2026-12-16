using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Kl.Core;

/// <summary>
/// GitHub의 릴리스를 읽는다(docs/SPEC.md §4.1) — 토큰 없이, 공개 저장소만.
/// 목록은 API 한 번(<c>ETag</c>로 물어 바뀌지 않았으면 횟수에 들지 않는다), 붙은 파일은 내려받기 주소로.
/// </summary>
public sealed class GitHubReleaseSource : IReleaseSource
{
    private readonly HttpClient _http;
    private readonly string _owner;

    public GitHubReleaseSource(string owner, ToolVersion launcherVersion, HttpMessageHandler? handler = null)
    {
        _owner = owner;
        _http = handler is null ? new HttpClient() : new HttpClient(handler);
        _http.Timeout = Timeout.InfiniteTimeSpan; // 큰 zip을 받는다 — 끊는 것은 부르는 쪽의 취소다.
        _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("ked-launcher", launcherVersion.ToString()));
    }

    /// <summary>목록 하나를 묻는 데 기다리는 가장 긴 시간.</summary>
    public TimeSpan ListTimeout { get; init; } = TimeSpan.FromSeconds(20);

    public async Task<ListingResult> ListAsync(string tool, string? etag, CancellationToken cancellation)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, $"https://api.github.com/repos/{_owner}/{tool}/releases?per_page=30");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));

        if (etag is not null && EntityTagHeaderValue.TryParse(etag, out EntityTagHeaderValue? tag))
        {
            request.Headers.IfNoneMatch.Add(tag);
        }

        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(ListTimeout);

        try
        {
            using HttpResponseMessage response = await _http.SendAsync(request, timeout.Token).ConfigureAwait(false);

            switch (response.StatusCode)
            {
                case HttpStatusCode.NotModified:
                    return new ListingResult(ListingStatus.NotModified, [], etag);

                case HttpStatusCode.NotFound:
                    return new ListingResult(ListingStatus.NotFound, [], Detail: $"{_owner}/{tool}");

                case HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests:
                    return new ListingResult(ListingStatus.RateLimited, [], RetryAt: RetryAt(response));
            }

            if (!response.IsSuccessStatusCode)
            {
                return new ListingResult(ListingStatus.Offline, [], Detail: $"GitHub이 {(int)response.StatusCode}로 답했다");
            }

            string json = await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
            return new ListingResult(ListingStatus.Fresh, ParseReleases(json), response.Headers.ETag?.ToString());
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            return new ListingResult(ListingStatus.Offline, [], Detail: "GitHub이 답하지 않는다");
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or JsonException)
        {
            return new ListingResult(ListingStatus.Offline, [], Detail: exception.Message);
        }
    }

    public async Task<string> ReadTextAsync(string location, CancellationToken cancellation)
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(ListTimeout);

        try
        {
            using HttpResponseMessage response = await _http.GetAsync(location, timeout.Token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            throw new ReleaseSourceException("GitHub이 답하지 않는다");
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException)
        {
            throw new ReleaseSourceException(exception.Message, exception);
        }
    }

    public async Task DownloadAsync(string location, string destinationPath, IProgress<DownloadProgress>? progress, CancellationToken cancellation)
    {
        try
        {
            using HttpResponseMessage response = await _http
                .GetAsync(location, HttpCompletionOption.ResponseHeadersRead, cancellation)
                .ConfigureAwait(false);
            response.EnsureSuccessStatusCode();

            await using Stream source = await response.Content.ReadAsStreamAsync(cancellation).ConfigureAwait(false);
            await using FileStream destination = File.Create(destinationPath);
            await StreamCopy.RunAsync(source, destination, response.Content.Headers.ContentLength, progress, cancellation).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or UnauthorizedAccessException)
        {
            throw new ReleaseSourceException(exception.Message, exception);
        }
    }

    /// <summary>GitHub의 답(릴리스의 배열)에서 런처가 볼 것만 — 초안 · 미리 내는 판 · 태그가 판 번호가 아닌 것 · <c>release.json</c>이 없는 것은 뺀다.</summary>
    public static IReadOnlyList<ReleaseEntry> ParseReleases(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);

        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException("릴리스의 목록이 배열이 아니다");
        }

        List<ReleaseEntry> entries = [];

        foreach (JsonElement release in document.RootElement.EnumerateArray())
        {
            if (release.ValueKind != JsonValueKind.Object || Flag(release, "draft") || Flag(release, "prerelease")
                || !ToolVersion.TryParseTag(Text(release, "tag_name"), out ToolVersion version)
                || !release.TryGetProperty("assets", out JsonElement assetsElement) || assetsElement.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            Dictionary<string, string> assets = new(StringComparer.Ordinal);

            foreach (JsonElement asset in assetsElement.EnumerateArray())
            {
                if (asset.ValueKind == JsonValueKind.Object
                    && Text(asset, "name") is { Length: > 0 } name
                    && Text(asset, "browser_download_url") is { } url
                    && url.StartsWith("https://", StringComparison.Ordinal))
                {
                    assets[name] = url;
                }
            }

            if (assets.TryGetValue(LauncherPaths.ManifestFileName, out string? manifest))
            {
                entries.Add(new ReleaseEntry(version, Text(release, "tag_name")!, Text(release, "html_url") ?? string.Empty, manifest, assets));
            }
        }

        entries.Sort((left, right) => right.Version.CompareTo(left.Version));
        return entries;
    }

    private static DateTimeOffset? RetryAt(HttpResponseMessage response)
    {
        if (response.Headers.TryGetValues("X-RateLimit-Reset", out IEnumerable<string>? values)
            && long.TryParse(values.FirstOrDefault(), out long seconds))
        {
            return DateTimeOffset.FromUnixTimeSeconds(seconds);
        }

        return response.Headers.RetryAfter?.Delta is { } delta ? DateTimeOffset.UtcNow + delta : null;
    }

    private static string? Text(JsonElement element, string name)
        => element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool Flag(JsonElement element, string name)
        => element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.True;
}
