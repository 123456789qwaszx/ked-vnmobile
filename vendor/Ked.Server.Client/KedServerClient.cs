using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Ked.Server.Client;

/// <summary>
/// 서버의 약속(docs/spec)을 부르는 손. 화면을 모른다. 런처와 폰 앱이 같이 쓴다(PLATFORM S7 · S12).
/// <paramref name="http"/>의 <c>BaseAddress</c>가 서버의 뿌리다(끝에 <c>/</c>). HttpClient의 주인은 부르는 쪽이다.
/// 실패는 던지지 않고 <see cref="ServerProblem"/>으로 돌려준다. 취소만 던진다.
/// </summary>
public sealed class KedServerClient(HttpClient http)
{
    /// <summary>로그인 표. 로그인에 성공하면 채워진다. 보관은 부르는 쪽의 일이다.</summary>
    public string? AccessToken { get; set; }

    public Task<ServerResult<InviteCheck>> CheckInviteAsync(string code, CancellationToken cancellation = default)
        => SendAsync(HttpMethod.Post, "v1/invites/check", Json(new InviteCheckRequest(code), ServerJson.Default.InviteCheckRequest),
            ServerJson.Default.InviteCheck, cancellation);

    /// <summary>
    /// 외부 로그인을 시작한다(명세 §4.3). 돌려받은 <see cref="ServerLogin.AuthorizeUrl"/>을 브라우저로 연다.
    /// <paramref name="redirectUri"/>는 브라우저가 앱으로 돌아올 주소다 — 서버가 허락한 것만 받는다.
    /// 계정이 아직 없는 사람이면 <paramref name="inviteCode"/>와 <paramref name="displayName"/>이 있어야 한다.
    /// </summary>
    public async Task<ServerResult<ServerLogin>> StartLoginAsync(string provider, string redirectUri, string? inviteCode, string? displayName,
        CancellationToken cancellation = default)
    {
        string verifier = Base64Url(RandomNumberGenerator.GetBytes(32));
        string challenge = Base64Url(SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(verifier)));
        var result = await SendAsync(HttpMethod.Post, "v1/auth/logins",
            Json(new LoginRequest(provider, redirectUri, challenge, inviteCode, displayName), ServerJson.Default.LoginRequest),
            ServerJson.Default.ServerLogin, cancellation);
        return result.Value is { } login ? new(login with { CodeVerifier = verifier }, null) : result;
    }

    /// <summary>
    /// 브라우저가 앱으로 돌아온 주소에서 로그인의 번호와 코드(또는 거절의 까닭)를 읽는다. 로그인에서 돌아온 주소가 아니면 null.
    /// 거절의 까닭은 <c>invite_required</c> · <c>invite_invalid</c> · <c>access_denied</c> · <c>provider_error</c>다.
    /// </summary>
    public static LoginReturn? ReadLoginReturn(string returnedUri)
    {
        int at = returnedUri.IndexOf('?');
        if (at < 0) return null;
        string? login = null, code = null, error = null;
        foreach (string pair in returnedUri[(at + 1)..].Split('#')[0].Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = pair.IndexOf('=');
            string name = Uri.UnescapeDataString(eq < 0 ? pair : pair[..eq]);
            string value = eq < 0 ? "" : Uri.UnescapeDataString(pair[(eq + 1)..].Replace('+', ' '));
            if (name == "login") login = value;
            else if (name == "code") code = value;
            else if (name == "error") error = value;
        }
        return string.IsNullOrEmpty(login) || (string.IsNullOrEmpty(code) && string.IsNullOrEmpty(error)) ? null : new(login, code, error);
    }

    /// <summary>돌아온 코드를 로그인 표로 바꾼다. 한 번만 된다 — 틀리면 처음부터 다시 로그인한다(<c>login_invalid</c>).</summary>
    public async Task<ServerResult<ServerSession>> FinishLoginAsync(string loginId, string code, string codeVerifier,
        CancellationToken cancellation = default)
    {
        var result = await SendAsync(HttpMethod.Post, "v1/auth/tokens",
            Json(new TokenRequest(loginId, code, codeVerifier), ServerJson.Default.TokenRequest), ServerJson.Default.ServerSession, cancellation);
        if (result.Value is { } session) AccessToken = session.AccessToken;
        return result;
    }

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>
    /// 개발용이다. 서버가 설정으로 켜 둔 때에만 길이 있고(꺼져 있으면 404), 본인 확인을 하지 않는다.
    /// 진짜 로그인은 <see cref="StartLoginAsync"/>다.
    /// </summary>
    public async Task<ServerResult<ServerSession>> DevSignInAsync(string subject, string? displayName, string? inviteCode,
        CancellationToken cancellation = default)
    {
        var result = await SendAsync(HttpMethod.Post, "v1/auth/dev-sign-in",
            Json(new DevSignInRequest(subject, displayName, inviteCode), ServerJson.Default.DevSignInRequest),
            ServerJson.Default.ServerSession, cancellation);
        if (result.Value is { } session) AccessToken = session.AccessToken;
        return result;
    }

    public async Task<ServerProblem?> SignOutAsync(CancellationToken cancellation = default)
    {
        var problem = await SendAsync(HttpMethod.Delete, "v1/auth/session", cancellation);
        if (problem is null) AccessToken = null;
        return problem;
    }

    public Task<ServerResult<ServerAccount>> MeAsync(CancellationToken cancellation = default)
        => SendAsync(HttpMethod.Get, "v1/me", null, ServerJson.Default.ServerAccount, cancellation);

    /// <summary>
    /// 새 등록물과 버전 1. <paramref name="package"/>는 처음부터 끝까지 읽을 수 있는(seekable) .kedpack이다.
    /// 꾸러미 검사와 <paramref name="packageId"/> 계산은 부르는 쪽(Kl.Core)이 미리 한다. 여기서는 열어 보지 않는다.
    /// </summary>
    public Task<ServerResult<ServerItem>> RegisterItemAsync(string target, string packageId, ServerListing listing, Stream package,
        CancellationToken cancellation = default)
        => RegisterAsync("v1/items", target, packageId, listing, package, cancellation);

    /// <summary>내 등록물에 다음 버전을 더한다. <paramref name="target"/>은 등록물의 것과 같아야 한다.</summary>
    public Task<ServerResult<ServerItem>> AddVersionAsync(string itemId, string target, string packageId, ServerListing listing, Stream package,
        CancellationToken cancellation = default)
        => RegisterAsync($"v1/items/{Uri.EscapeDataString(itemId)}/versions", target, packageId, listing, package, cancellation);

    /// <summary>새로 등록한 것부터. <paramref name="text"/>는 최신 버전의 제목과 창작자에서 찾는다.</summary>
    public Task<ServerResult<ServerItemPage>> ListItemsAsync(string? text = null, string? kind = null, string? owner = null,
        string? packageId = null, string? cursor = null, int? limit = null, CancellationToken cancellation = default)
    {
        List<string> query = [];
        void Add(string name, string? value) { if (value != null) query.Add($"{name}={Uri.EscapeDataString(value)}"); }
        Add("q", text);
        Add("kind", kind);
        Add("owner", owner);
        Add("packageId", packageId);
        Add("cursor", cursor);
        Add("limit", limit?.ToString(System.Globalization.CultureInfo.InvariantCulture));
        string path = query.Count == 0 ? "v1/items" : "v1/items?" + string.Join('&', query);
        return SendAsync(HttpMethod.Get, path, null, ServerJson.Default.ServerItemPage, cancellation);
    }

    public Task<ServerResult<ServerItem>> GetItemAsync(string itemId, CancellationToken cancellation = default)
        => SendAsync(HttpMethod.Get, $"v1/items/{Uri.EscapeDataString(itemId)}", null, ServerJson.Default.ServerItem, cancellation);

    /// <summary>받기. 누가 어느 버전을 받았는지 서버에 남는다. 같은 버전을 다시 받아도 기록은 하나다.</summary>
    public Task<ServerResult<ServerAcquisition>> AcquireAsync(string itemId, int version, CancellationToken cancellation = default)
        => SendAsync(HttpMethod.Put, ContentPath(itemId, version, "acquisition"), null, ServerJson.Default.ServerAcquisition, cancellation);

    public Task<ServerResult<ServerAcquisitionList>> ListAcquisitionsAsync(CancellationToken cancellation = default)
        => SendAsync(HttpMethod.Get, "v1/me/acquisitions", null, ServerJson.Default.ServerAcquisitionList, cancellation);

    /// <summary>
    /// 꾸러미 파일을 <paramref name="destination"/>에 내려받고 길이와 지문을 <paramref name="expected"/>와 맞춘다.
    /// 까닭이 돌아오면 <paramref name="destination"/>에 쓴 것은 버린다. 꾸러미 안의 검사는 부르는 쪽(Kl.Core)이 한다.
    /// </summary>
    public Task<ServerProblem?> DownloadAsync(string itemId, int version, ServerPackage expected, Stream destination,
        CancellationToken cancellation = default)
        => DownloadAsync(ContentPath(itemId, version, "content"), expected.Size, expected.Sha256, destination, cancellation);

    private async Task<ServerProblem?> DownloadAsync(string path, long expectedSize, string expectedSha256, Stream destination, CancellationToken cancellation)
    {
        try
        {
            using var request = Request(HttpMethod.Get, path, null);
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellation);
            if (!response.IsSuccessStatusCode) return await ReadProblemAsync(response, cancellation);
            await using var body = await response.Content.ReadAsStreamAsync(cancellation);
            var (size, sha256) = await CopyAsync(body, destination, cancellation);
            return size == expectedSize && sha256 == expectedSha256 ? null
                : new(0, ServerProblem.PackageMismatch, "받은 파일의 길이나 지문이 다릅니다.");
        }
        catch (Exception e) when (Transport(e, cancellation))
        {
            return new(0, ServerProblem.Network, e.Message);
        }
    }

    // ── 내 작품 맞추기(docs/spec/sync.md). 맞추는 일은 WorkSync가 한다. 여기는 서버의 길을 부를 뿐이다. ──

    /// <summary>작품을 만든다. 같은 이름의 내 작품이 있으면 <c>work_exists</c>이고 <see cref="ServerProblem.WorkId"/>가 온다.</summary>
    public Task<ServerResult<ServerWork>> CreateWorkAsync(string name, CancellationToken cancellation = default)
        => SendAsync(HttpMethod.Post, "v1/works", Json(new WorkRequest(name), ServerJson.Default.WorkRequest), ServerJson.Default.ServerWork, cancellation);

    public Task<ServerResult<ServerWorkList>> ListWorksAsync(CancellationToken cancellation = default)
        => SendAsync(HttpMethod.Get, "v1/works", null, ServerJson.Default.ServerWorkList, cancellation);

    public Task<ServerResult<ServerWork>> GetWorkAsync(string workId, CancellationToken cancellation = default)
        => SendAsync(HttpMethod.Get, WorkPath(workId), null, ServerJson.Default.ServerWork, cancellation);

    /// <summary>시점 하나와 그 목록 전부.</summary>
    public Task<ServerResult<ServerRevision>> GetRevisionAsync(string workId, int number, CancellationToken cancellation = default)
        => SendAsync(HttpMethod.Get, $"{WorkPath(workId)}/revisions/{number.ToString(System.Globalization.CultureInfo.InvariantCulture)}", null,
            ServerJson.Default.ServerRevision, cancellation);

    /// <summary>보낸 지문 가운데 이 작품에 아직 올리지 않은 것.</summary>
    public async Task<ServerResult<IReadOnlyList<string>>> FindMissingBlobsAsync(string workId, IReadOnlyList<string> hashes, CancellationToken cancellation = default)
    {
        List<string> missing = [];
        // 서버는 한 번에 5,000개까지 받는다.
        foreach (string[] chunk in hashes.Distinct().Chunk(5000))
        {
            var result = await SendAsync(HttpMethod.Post, $"{WorkPath(workId)}/blobs/missing", Json(new HashList(chunk), ServerJson.Default.HashList),
                ServerJson.Default.HashList, cancellation);
            if (result.Value is not { } part) return new(null, result.Problem);
            missing.AddRange(part.Hashes);
        }
        return new(missing, null);
    }

    /// <summary>파일 내용을 올린다. 서버가 센 지문이 <paramref name="sha256"/>과 다르면 <c>blob_mismatch</c>다 — 올리는 사이에 파일이 바뀐 것이다.</summary>
    public async Task<ServerProblem?> UploadBlobAsync(string workId, string sha256, Stream content, long size, CancellationToken cancellation = default)
    {
        var body = new BorrowedContent(content, size);
        body.Headers.ContentType = new("application/octet-stream");
        var result = await SendAsync(HttpMethod.Put, $"{WorkPath(workId)}/blobs/{sha256}", body, ServerJson.Default.ServerBlob, cancellation);
        return result.Problem;
    }

    /// <summary>파일 내용을 <paramref name="destination"/>에 내려받고 길이와 지문을 <paramref name="expected"/>와 맞춘다.</summary>
    public Task<ServerProblem?> DownloadBlobAsync(string workId, WorkFile expected, Stream destination, CancellationToken cancellation = default)
        => DownloadAsync($"{WorkPath(workId)}/blobs/{expected.Sha256}", expected.Size, expected.Sha256, destination, cancellation);

    /// <summary>
    /// 다음 시점을 올린다. <paramref name="baseNumber"/>가 서버의 머리와 다르면 <c>revision_conflict</c>이고 <see cref="ServerProblem.Head"/>가 온다.
    /// </summary>
    public Task<ServerResult<ServerRevision>> PushRevisionAsync(string workId, int baseNumber, string device, IReadOnlyList<WorkFile> files,
        CancellationToken cancellation = default)
        => SendAsync(HttpMethod.Post, $"{WorkPath(workId)}/revisions", Json(new RevisionRequest(baseNumber, device, files), ServerJson.Default.RevisionRequest),
            ServerJson.Default.ServerRevision, cancellation);

    private static string WorkPath(string workId) => $"v1/works/{Uri.EscapeDataString(workId)}";

    private static string ContentPath(string itemId, int version, string leaf)
        => $"v1/items/{Uri.EscapeDataString(itemId)}/versions/{version.ToString(System.Globalization.CultureInfo.InvariantCulture)}/{leaf}";

    // 먼저 파일을 올리고, 서버가 센 길이와 지문이 내 것과 같을 때만 등록한다.
    private async Task<ServerResult<ServerItem>> RegisterAsync(string path, string target, string packageId, ServerListing listing,
        Stream package, CancellationToken cancellation)
    {
        if (!package.CanSeek) throw new ArgumentException("처음으로 되감을 수 있는 스트림이어야 합니다.", nameof(package));
        package.Position = 0;
        var (size, sha256) = await CopyAsync(package, Stream.Null, cancellation);
        package.Position = 0;

        var content = new BorrowedContent(package, size);
        content.Headers.ContentType = new("application/octet-stream");
        var upload = await SendAsync(HttpMethod.Post, "v1/uploads", content, ServerJson.Default.ServerUpload, cancellation);
        if (upload.Value is not { } stored) return new(null, upload.Problem);
        if (stored.Size != size || stored.Sha256 != sha256)
            return new(null, new(0, ServerProblem.PackageMismatch, "서버가 받은 파일의 길이나 지문이 다릅니다."));

        var body = new RegisterRequest(target, packageId, listing, new(stored.UploadId, size, sha256));
        return await SendAsync(HttpMethod.Post, path, Json(body, ServerJson.Default.RegisterRequest), ServerJson.Default.ServerItem, cancellation);
    }

    private static async Task<(long Size, string Sha256)> CopyAsync(Stream input, Stream output, CancellationToken cancellation)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[81920];
        long size = 0;
        int read;
        while ((read = await input.ReadAsync(buffer, cancellation)) != 0)
        {
            size += read;
            hash.AppendData(buffer, 0, read);
            await output.WriteAsync(buffer.AsMemory(0, read), cancellation);
        }
        return (size, Convert.ToHexStringLower(hash.GetHashAndReset()));
    }

    // 부르는 쪽의 스트림을 닫지 않는다(StreamContent는 닫는다).
    private sealed class BorrowedContent(Stream stream, long length) : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream target, System.Net.TransportContext? context)
            => stream.CopyToAsync(target);

        protected override Task SerializeToStreamAsync(Stream target, System.Net.TransportContext? context, CancellationToken cancellation)
            => stream.CopyToAsync(target, cancellation);

        protected override bool TryComputeLength(out long size)
        {
            size = length;
            return true;
        }
    }

    private static HttpContent Json<T>(T value, JsonTypeInfo<T> type)
    {
        var content = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(value, type));
        content.Headers.ContentType = new("application/json") { CharSet = "utf-8" };
        return content;
    }

    private HttpRequestMessage Request(HttpMethod method, string path, HttpContent? content)
    {
        var request = new HttpRequestMessage(method, path) { Content = content };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (AccessToken is { } token) request.Headers.Authorization = new("Bearer", token);
        return request;
    }

    private async Task<ServerResult<T>> SendAsync<T>(HttpMethod method, string path, HttpContent? content, JsonTypeInfo<T> type,
        CancellationToken cancellation) where T : class
    {
        try
        {
            using var request = Request(method, path, content);
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellation);
            if (!response.IsSuccessStatusCode) return new(null, await ReadProblemAsync(response, cancellation));
            await using var body = await response.Content.ReadAsStreamAsync(cancellation);
            return await JsonSerializer.DeserializeAsync(body, type, cancellation) is { } value
                ? new(value, null)
                : new(null, new((int)response.StatusCode, ServerProblem.BadResponse, "응답이 비어 있습니다."));
        }
        catch (JsonException e)
        {
            return new(null, new(0, ServerProblem.BadResponse, e.Message));
        }
        catch (Exception e) when (Transport(e, cancellation))
        {
            return new(null, new(0, ServerProblem.Network, e.Message));
        }
    }

    // 본문이 없는 응답(204)을 기다리는 요청.
    private async Task<ServerProblem?> SendAsync(HttpMethod method, string path, CancellationToken cancellation)
    {
        try
        {
            using var request = Request(method, path, null);
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellation);
            return response.IsSuccessStatusCode ? null : await ReadProblemAsync(response, cancellation);
        }
        catch (Exception e) when (Transport(e, cancellation))
        {
            return new(0, ServerProblem.Network, e.Message);
        }
    }

    private static async Task<ServerProblem> ReadProblemAsync(HttpResponseMessage response, CancellationToken cancellation)
    {
        int status = (int)response.StatusCode;
        try
        {
            await using var body = await response.Content.ReadAsStreamAsync(cancellation);
            if (await JsonSerializer.DeserializeAsync(body, ServerJson.Default.ProblemBody, cancellation) is { Code: { } code } problem)
                return new(status, code, problem.Detail ?? "", problem.ItemId) { WorkId = problem.WorkId, Head = problem.Head };
        }
        catch (JsonException) { }
        return new(status, ServerProblem.BadResponse, $"HTTP {status}");
    }

    // 부르는 쪽이 취소한 것은 그대로 던진다. 시간 초과와 끊김은 까닭으로 돌려준다.
    private static bool Transport(Exception e, CancellationToken cancellation) =>
        e is HttpRequestException or IOException || e is OperationCanceledException && !cancellation.IsCancellationRequested;
}
