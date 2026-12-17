using System.Text.Json;
using System.Text.Json.Serialization;
using Ked.Server.Client;
using Kl.Core;

namespace Km.Ui.Work;

/// <summary>이 기기의 계정 — 어느 서버에 누구로 들어가 있는가. 로그인 표는 비밀이다. 앱의 저장 자리에만 둔다.</summary>
public sealed class AccountData
{
    public string? ServerUrl { get; set; }
    public string? AccessToken { get; set; }
    public string? AccountId { get; set; }
    public string? DisplayName { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
    /// <summary>브라우저에 나가 있는 로그인. 앱이 그 사이에 꺼졌다 켜져도 돌아와서 끝낼 수 있게 적어 둔다.</summary>
    public string? PendingLoginId { get; set; }
    public string? PendingVerifier { get; set; }
}

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(AccountData))]
partial class AccountJson : JsonSerializerContext;

public sealed record MarketPage(IReadOnlyList<ServerItem> Items, string? Next, string? Problem);

/// <summary>
/// 서버와 닿는 쪽의 화면을 모르는 반 (PLAN M6의 서버가 있어야 하는 반 · PLATFORM S11). 서버의 약속은 서버 저장소의 라이브러리가 부른다
/// (들여온 사본 <c>vendor/Ked.Server.Client</c>). 여기는 그것을 이 기기의 계정 · 보관함과 잇는다.
///
///   계정    서버의 주소를 적고, 브라우저에서 외부 로그인을 하고 앱으로 돌아온다. 처음이면 초대 코드와 표시 이름이 든다.
///   둘러보기 등록물을 찾고 이용 조건을 읽는다.
///   받기    받았다는 기록을 서버에 남기고, 내려받아 길이와 지문을 맞추고, 꾸러미를 열어 번호와 파일을 맞춘 뒤 보관함에 들인다.
///   등록    보관함의 꾸러미를 올려 등록물(또는 그 다음 버전)로 만든다. 마켓에서 받은 것은 다시 등록하지 않는다.
/// </summary>
public sealed class ServerDesk
{
    /// <summary>브라우저가 로그인 뒤에 앱으로 돌아오는 주소. 앱 ID에 맞춘 앱 전용 주소다. 서버 설정에 같은 글이 적혀 있어야 한다.</summary>
    public const string Redirect = "app.ked.vnmobile.dev://auth";
    public const string Provider = "google";

    /// <summary>서버에 닿는 손을 짓는다. 시험이 가짜 서버를 끼운다.</summary>
    public static Func<Uri, HttpClient> NewHttp { get; set; } = url => Patient(new HttpClientHandler(), url);

    /// <summary>묻고 답하는 요청을 기다리는 끝. 넘으면 「서버에 닿지 못했다」다.</summary>
    public static TimeSpan Patience { get; set; } = TimeSpan.FromSeconds(30);
    /// <summary>파일을 올리고 받는 요청을 기다리는 끝. 올리기는 다 올릴 때까지, 받기는 받기 시작할 때까지다.</summary>
    public static TimeSpan TransferPatience { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>기다리는 끝을 요청의 종류마다 따로 두는 손. 시험이 안쪽을 바꿔 끼운다.</summary>
    internal static HttpClient Patient(HttpMessageHandler inner, Uri url) =>
        new(new PatientHandler(inner)) { BaseAddress = url, Timeout = Timeout.InfiniteTimeSpan };

    // 둘러보기 같은 작은 요청이 멎은 망에서 파일 올리기만큼 오래 매달리지 않게 한다.
    sealed class PatientHandler(HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            var path = request.RequestUri?.AbsolutePath ?? "";
            var transfer = request.Content?.Headers.ContentType?.MediaType == "application/octet-stream" ||
                request.Method == HttpMethod.Get && (path.Contains("/blobs/", StringComparison.Ordinal) || path.EndsWith("/content", StringComparison.Ordinal));
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            limit.CancelAfter(transfer ? TransferPatience : Patience);
            try
            {
                return await base.SendAsync(request, limit.Token);
            }
            catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
            {
                throw new HttpRequestException("서버가 제때 답하지 않았다.");
            }
        }
    }

    static (string Root, ServerDesk Desk)? _kept;

    /// <summary>이 기기의 것 하나. 저장 자리가 바뀌면(시험) 새로 선다.</summary>
    public static ServerDesk Current
    {
        get
        {
            if (_kept is { } kept && kept.Root == AppInfo.DataDir) return kept.Desk;
            var desk = new ServerDesk();
            _kept = (AppInfo.DataDir, desk);
            return desk;
        }
    }

    /// <summary>적어 둔 것을 다시 읽게 한다 — 앱이 꺼졌다 켜진 것과 같다. 시험이 쓴다.</summary>
    internal static void Reload() => _kept = null;

    readonly LibraryDesk _library = new();
    KedServerClient? _client;
    string? _clientUrl;

    public AccountData Account { get; }
    public bool HasServer => !string.IsNullOrEmpty(Account.ServerUrl);
    public bool SignedIn => HasServer && !string.IsNullOrEmpty(Account.AccessToken);
    /// <summary>계정이 바뀌었다(로그인 · 로그아웃 · 서버를 바꿈). 화면이 다시 그린다.</summary>
    public event Action? Changed;
    /// <summary>브라우저에서 돌아와 로그인을 끝낸 결과의 글. 화면이 한 번 보이고 지운다.</summary>
    public string? LastNotice { get; set; }

    // 로그인 표가 든다. 백업에 실리지 않는 자리에 둔다.
    static string File => Path.Combine(AppInfo.SecretDir, "account.json");

    ServerDesk()
    {
        AccountData? read = null;
        try
        {
            // 앞의 판은 저장 자리에 적었다. 있으면 옮긴다.
            var old = Path.Combine(AppInfo.DataDir, "account.json");
            if (old != File && System.IO.File.Exists(old))
            {
                if (System.IO.File.Exists(File)) System.IO.File.Delete(old);
                else System.IO.File.Move(old, File);
            }
            if (System.IO.File.Exists(File)) read = JsonSerializer.Deserialize(System.IO.File.ReadAllText(File), AccountJson.Default.AccountData);
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            CrashLog.Write("계정을 읽지 못했다", e);
        }
        Account = read ?? new AccountData();
    }

    void Save()
    {
        try
        {
            var tmp = File + ".tmp";
            System.IO.File.WriteAllText(tmp, JsonSerializer.Serialize(Account, AccountJson.Default.AccountData));
            System.IO.File.Move(tmp, File, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            CrashLog.Write("계정을 적지 못했다", e);
        }
        Changed?.Invoke();
    }

    /// <summary>서버를 부르는 손. 서버의 주소가 없으면 없다. 맞추기(<see cref="SyncDesk"/>)가 같이 쓴다.</summary>
    internal KedServerClient? Client
    {
        get
        {
            if (!HasServer) return null;
            if (_client is null || _clientUrl != Account.ServerUrl)
            {
                _client = new KedServerClient(NewHttp(new Uri(Account.ServerUrl!)));
                _clientUrl = Account.ServerUrl;
            }
            _client.AccessToken = Account.AccessToken;
            return _client;
        }
    }

    // ── 계정 ──
    /// <summary>서버의 주소를 정한다. <c>https://</c>가 없으면 붙인다. 주소가 바뀌면 로그인은 풀린다. 주소로 읽히지 않으면 까닭.</summary>
    public string? SetServer(string? address)
    {
        var text = (address ?? "").Trim();
        if (text.Length == 0)
        {
            (Account.ServerUrl, Account.AccessToken, Account.AccountId, Account.DisplayName) = (null, null, null, null);
            Save();
            return null;
        }
        if (!text.Contains("://", StringComparison.Ordinal)) text = "https://" + text;
        if (!Uri.TryCreate(text.TrimEnd('/') + "/", UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http") || uri.Host.Length == 0)
            return "서버의 주소로 읽히지 않는다. https://… 꼴로 적는다.";
        if (uri.AbsoluteUri != Account.ServerUrl) (Account.AccessToken, Account.AccountId, Account.DisplayName) = (null, null, null);
        Account.ServerUrl = uri.AbsoluteUri;
        Save();
        return null;
    }

    /// <summary>초대 코드를 미리 본다. 쓰지는 않는다. 쓸 수 있으면 null.</summary>
    public async Task<string?> CheckInviteAsync(string code)
    {
        if (Client is not { } client) return "먼저 서버의 주소를 적는다.";
        var result = await client.CheckInviteAsync(code.Trim());
        return result.Problem is { } problem ? Say(problem) : result.Value!.Usable ? null : "쓸 수 없는 초대 코드다. 없는 코드이거나 이미 썼다.";
    }

    /// <summary>
    /// 로그인을 시작한다. 브라우저로 열 주소를 준다. 계정이 아직 없는 사람이면 초대 코드와 표시 이름이 있어야 한다(없으면 돌아올 때 까닭이 온다).
    /// </summary>
    public async Task<(string? Url, string? Problem)> StartLoginAsync(string? inviteCode, string? displayName)
    {
        if (Client is not { } client) return (null, "먼저 서버의 주소를 적는다.");
        var invite = string.IsNullOrWhiteSpace(inviteCode) ? null : inviteCode.Trim();
        var name = string.IsNullOrWhiteSpace(displayName) ? null : displayName.Trim();
        var started = await client.StartLoginAsync(Provider, Redirect, invite, name);
        if (started.Problem is { } problem)
            return (null, problem.Code == "invalid_request" ? "이 서버는 이 앱의 로그인을 받지 않는다. 서버에 외부 로그인이나 이 앱의 주소가 설정돼 있지 않다. " + problem.Detail : Say(problem));
        (Account.PendingLoginId, Account.PendingVerifier) = (started.Value!.LoginId, started.Value.CodeVerifier);
        Save();
        return (started.Value.AuthorizeUrl, null);
    }

    /// <summary>이 주소가 로그인에서 돌아온 것인가.</summary>
    public static bool IsLoginReturn(string? uri) => uri is not null && uri.StartsWith(Redirect, StringComparison.OrdinalIgnoreCase);

    /// <summary>브라우저가 앱으로 돌아왔다. 로그인을 끝낸다. 결과의 글을 <see cref="LastNotice"/>에 둔다.</summary>
    public async Task FinishLoginAsync(string returnedUri)
    {
        LastNotice = await FinishAsync(returnedUri);
        Changed?.Invoke();
    }

    async Task<string> FinishAsync(string returnedUri)
    {
        if (KedServerClient.ReadLoginReturn(returnedUri) is not { } returned) return "로그인에서 돌아온 주소를 읽지 못했다.";
        var (pending, verifier) = (Account.PendingLoginId, Account.PendingVerifier);
        if (pending is null || verifier is null || pending != returned.LoginId) return "이 기기에서 시작한 로그인이 아니다. 다시 로그인한다.";
        (Account.PendingLoginId, Account.PendingVerifier) = (null, null);
        Save();
        if (returned.Error is { } error)
            return error switch
            {
                "invite_required" => "처음 들어오는 계정이다. 초대 코드와 표시 이름을 적고 다시 로그인한다.",
                "invite_invalid" => "쓸 수 없는 초대 코드다. 없는 코드이거나 이미 썼다.",
                "access_denied" => "로그인을 그만두었다.",
                _ => "외부 로그인 서비스에서 본인을 확인하지 못했다. 다시 해 본다.",
            };
        if (Client is not { } client) return "서버의 주소가 없다.";
        var session = await client.FinishLoginAsync(returned.LoginId, returned.Code!, verifier);
        if (session.Problem is { } problem) return Say(problem);
        Keep(session.Value!);
        return $"「{session.Value!.Account.DisplayName}」(으)로 들어왔다.";
    }

    /// <summary>개발용 로그인. 개발 서버가 켜 둔 때에만 된다. 본인 확인이 없다.</summary>
    public async Task<string?> DevSignInAsync(string subject, string? displayName, string? inviteCode)
    {
        if (Client is not { } client) return "먼저 서버의 주소를 적는다.";
        var session = await client.DevSignInAsync(subject.Trim(), string.IsNullOrWhiteSpace(displayName) ? null : displayName.Trim(), string.IsNullOrWhiteSpace(inviteCode) ? null : inviteCode.Trim());
        if (session.Problem is { } problem) return problem.Code == "not_found" ? "이 서버에는 개발용 로그인이 없다." : Say(problem);
        Keep(session.Value!);
        return null;
    }

    void Keep(ServerSession session)
    {
        (Account.AccessToken, Account.AccountId, Account.DisplayName, Account.ExpiresAt) = (session.AccessToken, session.Account.AccountId, session.Account.DisplayName, session.ExpiresAt);
        Save();
    }

    public async Task SignOutAsync()
    {
        if (Client is { } client && SignedIn) await client.SignOutAsync();   // 닿지 못해도 이 기기에서는 나간다
        (Account.AccessToken, Account.AccountId, Account.DisplayName, Account.ExpiresAt) = (null, null, null, null);
        Save();
    }

    string Fail(ServerProblem problem)
    {
        Expire(problem.Code);
        return Say(problem);
    }

    /// <summary>서버가 로그인 표가 끝났다고 하면 이 기기에서도 내려놓는다.</summary>
    internal void Expire(string? code)
    {
        if (code != "unauthenticated" || Account.AccessToken is null) return;
        (Account.AccessToken, Account.ExpiresAt) = (null, null);
        Save();
    }

    // ── 둘러보기 ──
    public async Task<MarketPage> BrowseAsync(string? text, string? kind, string? cursor = null)
    {
        if (!SignedIn || Client is not { } client) return new([], null, "먼저 계정에서 로그인한다.");
        var page = await client.ListItemsAsync(string.IsNullOrWhiteSpace(text) ? null : text.Trim(), kind, cursor: cursor, limit: 30);
        return page.Problem is { } problem ? new([], null, Fail(problem)) : new(page.Value!.Items, page.Value.NextCursor, null);
    }

    public bool IsMine(ServerItem item) => item.Owner.AccountId == Account.AccountId;

    /// <summary>
    /// 받는다. 서버에 받았다는 기록이 남고(누가 어느 버전을), 꾸러미가 보관함에 선다. 못 받았으면 까닭.
    /// </summary>
    public async Task<string?> CollectAsync(ServerItem item)
    {
        if (!SignedIn || Client is not { } client) return "먼저 계정에서 로그인한다.";
        var acquired = await client.AcquireAsync(item.ItemId, item.Latest.Number);
        if (acquired.Problem is { } refused) return Fail(refused);
        var acquisition = acquired.Value!;
        var temp = Path.Combine(Path.GetTempPath(), "market", Guid.NewGuid().ToString("N") + ".kedpack");
        Directory.CreateDirectory(Path.GetDirectoryName(temp)!);
        try
        {
            await using (var output = System.IO.File.Create(temp))
                if (await client.DownloadAsync(acquisition.ItemId, acquisition.Version, acquisition.Package, output) is { } problem)
                    return Fail(problem);
            var listing = new Listing(acquisition.Listing.Title, acquisition.Listing.Creator, acquisition.Listing.Terms);
            return _library.Receive(temp, acquisition.PackageId, listing).Problem;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return "내려받은 것을 적지 못했다. " + e.Message;
        }
        finally
        {
            try { System.IO.File.Delete(temp); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    // ── 등록 ──
    /// <summary>
    /// 보관함의 꾸러미를 등록한다. <paramref name="addToItemId"/>가 있으면 내 그 등록물의 다음 버전으로 더한다.
    /// 같은 자리에 내 등록물이 이미 있으면 그 번호가 함께 돌아온다 — 다음 버전으로 더할지는 사람이 정한다.
    /// </summary>
    public async Task<(string? Problem, string? ExistingItemId)> RegisterAsync(StudioPart part, Listing listing, string? addToItemId = null)
    {
        if (!SignedIn || Client is not { } client) return ("먼저 계정에서 로그인한다.", null);
        if (part.Source is not null) return ("마켓에서 받은 것은 다시 등록하지 않는다.", null);
        if (new[] { (listing.Title, 80), (listing.Creator, 60), (listing.Terms, 300) }.Any(x => string.IsNullOrWhiteSpace(x.Item1) || x.Item1.Trim() != x.Item1 || x.Item1.Length > x.Item2 || x.Item1.Any(char.IsControl)))
            return ("제목(80자) · 창작자(60자) · 이용 조건(300자)을 모두 한 줄로 적는다.", null);
        try
        {
            await using var package = System.IO.File.OpenRead(LibraryDesk.PackagePath(part.Item));
            var info = new ServerListing(listing.Title, listing.Creator, listing.Terms);
            var result = addToItemId is null
                ? await client.RegisterItemAsync(part.Item.Unit.Target, part.Item.Id, info, package)
                : await client.AddVersionAsync(addToItemId, part.Item.Unit.Target, part.Item.Id, info, package);
            if (result.Problem is not { } problem) return (null, null);
            return problem.Code == "target_exists" ? ("같은 자리에 내가 등록한 것이 이미 있다. 그것의 다음 버전으로 더할 수 있다.", problem.ItemId) : (Fail(problem), null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return ("꾸러미 파일을 읽지 못했다. " + e.Message, null);
        }
    }

    /// <summary>서버가 준 거절의 까닭을 화면의 말로. 약속은 code이고 글은 앱이 정한다(서버의 약속 §11.1).</summary>
    public static string Say(ServerProblem problem) => problem.Code switch
    {
        ServerProblem.Network => "서버에 닿지 못했다. 주소와 연결을 본다.",
        ServerProblem.BadResponse => "서버의 답을 읽지 못했다. 주소가 KED 서버의 것인지 본다.",
        ServerProblem.PackageMismatch => "받은 파일이 서버가 적어 준 것과 다르다. 버렸다. 다시 받아 본다.",
        "unauthenticated" => "로그인이 끝났다. 계정에서 다시 로그인한다.",
        "invite_required" => "처음 들어오는 계정이다. 초대 코드와 표시 이름이 있어야 한다.",
        "invite_invalid" => "쓸 수 없는 초대 코드다. 없는 코드이거나 이미 썼다.",
        "login_invalid" => "로그인을 끝내지 못했다. 처음부터 다시 로그인한다.",
        "provider_error" => "외부 로그인 서비스에 닿지 못했다. 조금 뒤에 다시 해 본다.",
        "own_item" => "내가 등록한 것이다. 받지 않는다.",
        "not_owner" => "남이 등록한 것에는 버전을 더하지 못한다.",
        "not_acquired" => "받지 않은 것이다.",
        "not_found" => "그런 것이 없다. 그 사이에 바뀌었을 수 있다.",
        "package_exists" => "이 꾸러미는 이미 등록돼 있다.",
        "target_mismatch" => "그 등록물과 자리가 다른 꾸러미다.",
        "too_large" => "파일이 서버의 한도보다 크다.",
        "work_exists" => "같은 이름의 작품이 서버에 이미 있다.",
        _ => problem.Status >= 500 ? "서버에 문제가 있다. 조금 뒤에 다시 해 본다." : $"서버가 받지 않았다({problem.Code}). {problem.Detail}",
    };

    /// <summary>자리의 종류 이름. 서버는 자리의 폴더 이름으로 종류를 적는다.</summary>
    public static string KindText(string kind) => kind switch
    {
        "stories" => "원고", "portraits" => "인물", "backgrounds" => "배경", "cutin-panels" => "컷인", "popups" => "팝업",
        "emojis" => "이모지", "audio" => "소리", "motions" => "모션", "players" => "Player 템플릿", _ => kind,
    };
}
