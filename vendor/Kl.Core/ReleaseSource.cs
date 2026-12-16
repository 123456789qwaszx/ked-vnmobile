namespace Kl.Core;

/// <summary>릴리스 하나 — 태그와 거기 붙은 파일들이 있는 자리. <c>release.json</c>이 붙은 것만 만들어진다.</summary>
/// <param name="Assets">붙은 파일의 이름 → 받을 자리(주소나 경로).</param>
public sealed record ReleaseEntry(
    ToolVersion Version,
    string Tag,
    string PageUrl,
    string ManifestLocation,
    IReadOnlyDictionary<string, string> Assets);

public enum ListingStatus
{
    /// <summary>새 목록을 받았다.</summary>
    Fresh,

    /// <summary>지난번과 같다 — 받아 둔 것을 쓴다.</summary>
    NotModified,

    /// <summary>닿지 못했다.</summary>
    Offline,

    /// <summary>횟수가 막혔다 — <see cref="ListingResult.RetryAt"/>부터 다시.</summary>
    RateLimited,

    /// <summary>그런 저장소가 없다(또는 비공개다).</summary>
    NotFound,
}

public sealed record ListingResult(
    ListingStatus Status,
    IReadOnlyList<ReleaseEntry> Entries,
    string? ETag = null,
    DateTimeOffset? RetryAt = null,
    string? Detail = null);

public readonly record struct DownloadProgress(long Received, long? Total);

/// <summary>
/// 릴리스가 있는 곳 — GitHub(<see cref="GitHubReleaseSource"/>)이거나 폴더(<see cref="FolderReleaseSource"/>).
/// 목록은 던지지 않고 상태로 답한다. 읽기 · 받기는 닿지 못하면 <see cref="ReleaseSourceException"/>을 던진다.
/// </summary>
public interface IReleaseSource
{
    /// <summary>툴 하나의 릴리스 — 판이 높은 차례. 초안 · 미리 내는 판 · <c>release.json</c>이 없는 것은 뺀다.</summary>
    Task<ListingResult> ListAsync(string tool, string? etag, CancellationToken cancellation);

    Task<string> ReadTextAsync(string location, CancellationToken cancellation);

    Task DownloadAsync(string location, string destinationPath, IProgress<DownloadProgress>? progress, CancellationToken cancellation);
}

public sealed class ReleaseSourceException(string message, Exception? inner = null) : Exception(message, inner);
