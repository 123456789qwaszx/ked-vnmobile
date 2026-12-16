using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kl.Core;
using Km.Ui.Views;
using Km.Ui.Work;
using ProjectView = Km.Ui.Views.ProjectView;

namespace Km.Tests;

/// <summary>
/// 서버의 흉내. 서버의 약속(들여온 라이브러리가 부르는 길과 꼴)만 안다 — 진짜 서버는 비공개 저장소에 있고 여기서 띄우지 않는다.
/// 진짜 서버와 라이브러리가 맞는지는 서버 저장소의 시험이 본다. 여기는 폰 앱이 라이브러리와 보관함을 바르게 잇는지를 본다.
/// </summary>
sealed class FakeServer : HttpMessageHandler
{
    sealed record Account(string Id, string Name);
    sealed record Version(int Number, string PackageId, JsonNode Listing, byte[] Bytes, string Sha);
    sealed class Item { public required string Id; public required string Target; public required Account Owner; public List<Version> Versions = []; }
    sealed record Login(string Id, string Redirect, string Challenge, string? Invite, string? Name) { public string? Code; public string? Subject; }

    public const string Url = "https://ked.test/";
    readonly Dictionary<string, Account> _bySubject = [];
    readonly Dictionary<string, Account> _byToken = [];
    readonly Dictionary<string, byte[]> _uploads = [];
    readonly Dictionary<string, Login> _logins = [];
    readonly List<Item> _items = [];
    public HashSet<string> Invites { get; } = ["OPEN-1", "OPEN-2", "OPEN-3"];
    public bool DevSignIn { get; set; } = true;
    public bool Down { get; set; }
    /// <summary>내려보내는 꾸러미를 망가뜨린다.</summary>
    public bool Corrupt { get; set; }
    public int Requests { get; private set; }

    /// <summary>앱이 이 흉내에 닿게 끼운다.</summary>
    public static FakeServer Install()
    {
        var server = new FakeServer();
        ServerDesk.NewHttp = url => new HttpClient(server, disposeHandler: false) { BaseAddress = url };
        return server;
    }

    /// <summary>브라우저에서 사람이 본인 확인을 마쳤다. 브라우저가 앱으로 돌아오는 주소를 준다.</summary>
    public string Approve(string authorizeUrl, string subject)
    {
        var id = authorizeUrl[(authorizeUrl.IndexOf("login=", StringComparison.Ordinal) + 6)..];
        var login = _logins[id];
        if (!_bySubject.ContainsKey(subject))
        {
            if (login.Invite is null || login.Name is null) return $"{login.Redirect}?login={id}&error=invite_required";
            if (!Invites.Remove(login.Invite)) return $"{login.Redirect}?login={id}&error=invite_invalid";
            _bySubject[subject] = new("acc_" + subject, login.Name);
        }
        (login.Subject, login.Code) = (subject, "code-" + Guid.NewGuid().ToString("N"));
        return $"{login.Redirect}?login={id}&code={login.Code}";
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests++;
        if (Down) throw new HttpRequestException("닿지 못했다");
        var path = request.RequestUri!.AbsolutePath.Trim('/').Split('/');
        var body = request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(cancellationToken);
        JsonNode Json() => JsonNode.Parse(body)!;
        var caller = request.Headers.Authorization?.Parameter is { } token ? _byToken.GetValueOrDefault(token) : null;
        var method = request.Method.Method;

        switch (method, path)
        {
            case ("POST", ["v1", "invites", "check"]):
                return Ok(new JsonObject { ["usable"] = Invites.Contains((string)Json()["code"]!) });

            case ("POST", ["v1", "auth", "dev-sign-in"]):
            {
                if (!DevSignIn) return Fail(404, "not_found");
                var (subject, name, invite) = ((string)Json()["subject"]!, (string?)Json()["displayName"], (string?)Json()["inviteCode"]);
                if (!_bySubject.TryGetValue(subject, out var account))
                {
                    if (invite is null || name is null) return Fail(403, "invite_required");
                    if (!Invites.Remove(invite)) return Fail(403, "invite_invalid");
                    account = _bySubject[subject] = new("acc_" + subject, name);
                }
                return Ok(Session(account));
            }

            case ("POST", ["v1", "auth", "logins"]):
            {
                var json = Json();
                if ((string)json["provider"]! != "google" || (string)json["redirectUri"]! != ServerDesk.Redirect) return Fail(400, "invalid_request");
                var login = new Login("lgn_" + Guid.NewGuid().ToString("N"), (string)json["redirectUri"]!, (string)json["codeChallenge"]!, (string?)json["inviteCode"], (string?)json["displayName"]);
                _logins[login.Id] = login;
                return Ok(new JsonObject { ["loginId"] = login.Id, ["authorizeUrl"] = "https://idp.test/authorize?login=" + login.Id, ["expiresAt"] = DateTimeOffset.UtcNow.AddMinutes(10) });
            }

            case ("POST", ["v1", "auth", "tokens"]):
            {
                var json = Json();
                if (!_logins.Remove((string)json["loginId"]!, out var login) || login.Code is null || login.Code != (string)json["code"]!) return Fail(400, "login_invalid");
                var challenge = Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes((string)json["codeVerifier"]!))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
                return challenge == login.Challenge ? Ok(Session(_bySubject[login.Subject!])) : Fail(400, "login_invalid");
            }
        }

        if (caller is null) return Fail(401, "unauthenticated");
        switch (method, path)
        {
            case ("DELETE", ["v1", "auth", "session"]):
                _byToken.Remove(request.Headers.Authorization!.Parameter!);
                return new HttpResponseMessage(HttpStatusCode.NoContent);

            case ("POST", ["v1", "uploads"]):
            {
                var id = "upl_" + Guid.NewGuid().ToString("N");
                _uploads[id] = body;
                return Ok(new JsonObject { ["uploadId"] = id, ["size"] = body.Length, ["sha256"] = Convert.ToHexStringLower(SHA256.HashData(body)) });
            }

            case ("POST", ["v1", "items"]):
            case ("POST", ["v1", "items", _, "versions"]):
            {
                var json = Json();
                var (target, packageId) = ((string)json["target"]!, (string)json["packageId"]!);
                Item? item;
                if (path.Length == 2)
                {
                    if (_items.FirstOrDefault(i => i.Owner == caller && i.Target == target) is { } existing) return Fail(409, "target_exists", existing.Id);
                    item = new Item { Id = "itm_" + (_items.Count + 1), Target = target, Owner = caller };
                }
                else
                {
                    item = _items.FirstOrDefault(i => i.Id == path[2]);
                    if (item is null) return Fail(404, "not_found");
                    if (item.Owner != caller) return Fail(403, "not_owner");
                    if (item.Target != target) return Fail(409, "target_mismatch");
                }
                if (_items.Any(i => i.Versions.Any(v => v.PackageId == packageId))) return Fail(409, "package_exists");
                if (!_uploads.Remove((string)json["package"]!["uploadId"]!, out var bytes)) return Fail(400, "invalid_request");
                item.Versions.Add(new(item.Versions.Count + 1, packageId, json["listing"]!.DeepClone(), bytes, Convert.ToHexStringLower(SHA256.HashData(bytes))));
                if (path.Length == 2) _items.Add(item);
                return Ok(ItemJson(item), 201);
            }

            case ("GET", ["v1", "items"]):
            {
                var query = request.RequestUri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
                    .Select(pair => pair.Split('=', 2)).ToDictionary(pair => pair[0], pair => Uri.UnescapeDataString(pair[1]));
                var found = _items.AsEnumerable().Reverse()
                    .Where(i => !query.TryGetValue("kind", out var kind) || KindOf(i.Target) == kind)
                    .Where(i => !query.TryGetValue("q", out var q) || ((string)i.Versions[^1].Listing["title"]!).Contains(q) || ((string)i.Versions[^1].Listing["creator"]!).Contains(q))
                    .ToList();
                var from = query.TryGetValue("cursor", out var cursor) ? int.Parse(cursor) : 0;
                var limit = PageSize ?? int.Parse(query.GetValueOrDefault("limit", "30"));
                var page = new JsonObject { ["items"] = new JsonArray([.. found.Skip(from).Take(limit).Select(ItemJson)]) };
                if (from + limit < found.Count) page["nextCursor"] = (from + limit).ToString();
                return Ok(page);
            }

            case ("PUT", ["v1", "items", var itemId, "versions", var number, "acquisition"]):
            {
                if (Find(itemId, number) is not var (item, version)) return Fail(404, "not_found");
                if (item.Owner == caller) return Fail(409, "own_item");
                _acquired.Add((caller.Id, item.Id, version.Number));
                return Ok(new JsonObject
                {
                    ["itemId"] = item.Id, ["version"] = version.Number, ["packageId"] = version.PackageId, ["target"] = item.Target, ["kind"] = KindOf(item.Target),
                    ["listing"] = version.Listing.DeepClone(), ["owner"] = AccountJson(item.Owner),
                    ["package"] = new JsonObject { ["size"] = version.Bytes.Length, ["sha256"] = version.Sha }, ["acquiredAt"] = DateTimeOffset.UtcNow,
                });
            }

            case ("GET", ["v1", "items", var itemId, "versions", var number, "content"]):
            {
                if (Find(itemId, number) is not var (item, version)) return Fail(404, "not_found");
                if (item.Owner != caller && !_acquired.Contains((caller.Id, item.Id, version.Number))) return Fail(403, "not_acquired");
                var bytes = (byte[])version.Bytes.Clone();
                if (Corrupt) bytes[^1] ^= 0xFF;
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
            }
        }
        return Works(method, path, caller, body, Json) ?? Fail(404, "not_found");
    }

    // ── 내 작품 맞추기. 서버의 약속(sync)의 흉내다: 시점은 바탕이 머리일 때만 서고, 파일 내용은 올린 작품에만 묶인다. ──
    sealed class Work { public required string Id; public required string Name; public required Account Owner; public List<(string Device, JsonArray Files)> Revisions = []; public Dictionary<string, byte[]> Blobs = []; }
    readonly List<Work> _works = [];
    public int HeadOf(string name) => _works.Single(w => w.Name == name).Revisions.Count;
    public int BlobUploads { get; private set; }

    HttpResponseMessage? Works(string method, string[] path, Account caller, byte[] body, Func<JsonNode> json)
    {
        if (path is not ["v1", "works", ..]) return null;
        if (path.Length == 2)
        {
            if (method == "GET") return Ok(new JsonObject { ["works"] = new JsonArray([.. _works.Where(w => w.Owner == caller).OrderBy(w => w.Name, StringComparer.Ordinal).Select(WorkJson)]) });
            var name = (string)json()["name"]!;
            if (_works.FirstOrDefault(w => w.Owner == caller && string.Equals(w.Name, name, StringComparison.OrdinalIgnoreCase)) is { } existing)
                return Fail(409, "work_exists", workId: existing.Id);
            var made = new Work { Id = "wrk_" + (_works.Count + 1), Name = name, Owner = caller };
            _works.Add(made);
            return Ok(WorkJson(made), 201);
        }
        if (_works.FirstOrDefault(w => w.Id == path[2] && w.Owner == caller) is not { } work) return Fail(404, "not_found");
        switch (method, path[3..])
        {
            case ("GET", []):
                return Ok(WorkJson(work));
            case ("POST", ["blobs", "missing"]):
                return Ok(new JsonObject { ["hashes"] = new JsonArray([.. json()["hashes"]!.AsArray().Select(h => (string)h!).Distinct().Where(h => !work.Blobs.ContainsKey(h)).Select(h => (JsonNode)h)]) });
            case ("PUT", ["blobs", var sha]):
                if (Convert.ToHexStringLower(SHA256.HashData(body)) != sha) return Fail(422, "blob_mismatch");
                work.Blobs[sha] = body;
                BlobUploads++;
                return Ok(new JsonObject { ["sha256"] = sha, ["size"] = body.Length }, 201);
            case ("GET", ["blobs", var sha]):
                return work.Blobs.TryGetValue(sha, out var bytes) ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) } : Fail(404, "not_found");
            case ("POST", ["revisions"]):
            {
                var request = json();
                if ((string)request["device"]! is not { Length: >= 1 and <= 60 }) return Fail(400, "invalid_request");
                if ((int)request["base"]! != work.Revisions.Count) return Fail(409, "revision_conflict", head: work.Revisions.Count);
                var files = request["files"]!.AsArray();
                if (files.Any(f => !work.Blobs.ContainsKey((string)f!["sha256"]!))) return Fail(409, "blobs_missing");
                if (work.Revisions.Count > 0 && JsonNode.DeepEquals(Sorted(work.Revisions[^1].Files), Sorted(files))) return Ok(RevisionJson(work, work.Revisions.Count, false));
                work.Revisions.Add(((string)request["device"]!, Sorted(files)));
                return Ok(RevisionJson(work, work.Revisions.Count, false), 201);
            }
            case ("GET", ["revisions", var number]):
                return int.TryParse(number, out var n) && n >= 1 && n <= work.Revisions.Count ? Ok(RevisionJson(work, n, true)) : Fail(404, "not_found");
        }
        return null;
    }

    static JsonArray Sorted(JsonArray files) => new([.. files.OrderBy(f => (string)f!["path"]!, StringComparer.Ordinal).Select(f => f!.DeepClone())]);

    static JsonObject RevisionJson(Work work, int number, bool withFiles)
    {
        var (device, files) = work.Revisions[number - 1];
        var json = new JsonObject
        {
            ["number"] = number, ["device"] = device, ["createdAt"] = DateTimeOffset.UtcNow, ["fileCount"] = files.Count,
            ["totalSize"] = files.Sum(f => (long)f!["size"]!),
        };
        if (withFiles) json["files"] = files.DeepClone();
        return json;
    }

    static JsonObject WorkJson(Work work)
    {
        var json = new JsonObject { ["workId"] = work.Id, ["name"] = work.Name, ["createdAt"] = DateTimeOffset.UtcNow };
        if (work.Revisions.Count > 0) json["head"] = RevisionJson(work, work.Revisions.Count, false);
        return json;
    }

    readonly HashSet<(string Account, string Item, int Version)> _acquired = [];
    public int? PageSize { get; set; }
    public int Acquisitions => _acquired.Count;
    public int VersionsOf(string target) => _items.Where(i => i.Target == target).Sum(i => i.Versions.Count);

    (Item, Version)? Find(string itemId, string number) =>
        _items.FirstOrDefault(i => i.Id == itemId) is { } item && item.Versions.FirstOrDefault(v => v.Number.ToString() == number) is { } version ? (item, version) : null;

    JsonObject Session(Account account)
    {
        var token = "tok_" + Guid.NewGuid().ToString("N");
        _byToken[token] = account;
        return new JsonObject { ["accessToken"] = token, ["expiresAt"] = DateTimeOffset.UtcNow.AddDays(30), ["account"] = AccountJson(account) };
    }

    static JsonObject AccountJson(Account account) => new() { ["accountId"] = account.Id, ["displayName"] = account.Name };

    static JsonObject ItemJson(Item item)
    {
        var latest = item.Versions[^1];
        return new JsonObject
        {
            ["itemId"] = item.Id, ["target"] = item.Target, ["kind"] = KindOf(item.Target), ["owner"] = AccountJson(item.Owner), ["createdAt"] = DateTimeOffset.UtcNow,
            ["latest"] = new JsonObject
            {
                ["number"] = latest.Number, ["packageId"] = latest.PackageId, ["listing"] = latest.Listing.DeepClone(),
                ["package"] = new JsonObject { ["size"] = latest.Bytes.Length, ["sha256"] = latest.Sha }, ["createdAt"] = DateTimeOffset.UtcNow,
            },
        };
    }

    static string KindOf(string target) => target.Split('/') is ["assets", var kind, ..] ? kind : target.Split('/')[0];

    static HttpResponseMessage Ok(JsonNode json, int status = 200) =>
        new((HttpStatusCode)status) { Content = new StringContent(json.ToJsonString(), Encoding.UTF8, "application/json") };

    static HttpResponseMessage Fail(int status, string code, string? itemId = null, string? workId = null, int? head = null)
    {
        var json = new JsonObject { ["code"] = code, ["detail"] = "흉내 서버의 거절" };
        if (itemId is not null) json["itemId"] = itemId;
        if (workId is not null) json["workId"] = workId;
        if (head is not null) json["head"] = head;
        return Ok(json, status);
    }
}

/// <summary>본 제작 6단계의 서버가 있어야 하는 반 — 계정 · 마켓 · 등록. 서버는 흉내다.</summary>
public class ServerDeskTests
{
    static readonly Listing Terms = new("모래 시장", "모래 공방", "비상업 작품에 쓸 수 있다. 출처를 적는다.");

    /// <summary>새 기기에서 서버를 정하고 개발용 로그인으로 들어간다.</summary>
    internal static async Task<ServerDesk> SignInAsync(string subject, string name, string invite)
    {
        var desk = ServerDesk.Current;
        Assert.Null(desk.SetServer(FakeServer.Url));
        Assert.Null(await desk.DevSignInAsync(subject, name, invite));
        Assert.True(desk.SignedIn);
        return desk;
    }

    [Fact]
    public async Task 서버를_정하고_들어가고_적어_두고_나간다()
    {
        var server = FakeServer.Install();
        TestApp.FreshDataDir();
        var desk = ServerDesk.Current;
        Assert.False(desk.HasServer);
        Assert.NotNull(await desk.DevSignInAsync("ana", "아나", null));   // 서버가 없다

        Assert.NotNull(desk.SetServer("주소가 아니다 ://"));
        Assert.NotNull(desk.SetServer("ftp://ked.test"));
        Assert.Null(desk.SetServer(" ked.test "));
        Assert.Equal(FakeServer.Url, desk.Account.ServerUrl);

        // 처음 들어오는 계정은 초대 코드와 표시 이름이 있어야 한다.
        Assert.Contains("초대", await desk.DevSignInAsync("ana", null, null));
        Assert.NotNull(await desk.CheckInviteAsync("없는 코드"));
        Assert.Null(await desk.CheckInviteAsync("OPEN-1"));
        Assert.NotNull(await desk.DevSignInAsync("ana", "아나", "없는 코드"));
        Assert.Null(await desk.DevSignInAsync("ana", "아나", "OPEN-1"));
        Assert.True(desk.SignedIn);
        Assert.Equal("아나", desk.Account.DisplayName);

        // 앱을 껐다 켜도 들어와 있다. 로그인 표는 앱의 저장 자리에만 있다.
        ServerDesk.Reload();
        desk = ServerDesk.Current;
        Assert.True(desk.SignedIn);
        Assert.Empty((await desk.BrowseAsync(null, null)).Items);
        Assert.Null((await desk.BrowseAsync(null, null)).Problem);

        // 서버에 닿지 못하면 까닭을 말하고 로그인은 그대로다.
        server.Down = true;
        Assert.Contains("닿지 못했다", (await desk.BrowseAsync(null, null)).Problem);
        Assert.True(desk.SignedIn);
        server.Down = false;

        // 나가면 표를 버린다. 다시 들어올 때는 초대 코드가 필요 없다.
        var old = desk.Account.AccessToken;
        await desk.SignOutAsync();
        Assert.False(desk.SignedIn);
        Assert.NotNull((await desk.BrowseAsync(null, null)).Problem);
        Assert.Null(await desk.DevSignInAsync("ana", null, null));
        Assert.NotEqual(old, desk.Account.AccessToken);

        // 서버가 표를 모른다고 하면(끝났다) 이 기기에서도 내려놓는다.
        desk.Account.AccessToken = old;
        Assert.Contains("다시 로그인", (await desk.BrowseAsync(null, null)).Problem);
        Assert.False(desk.SignedIn);

        // 개발용 로그인이 꺼진 서버.
        server.DevSignIn = false;
        Assert.Contains("개발용 로그인이 없다", await desk.DevSignInAsync("ana", null, null));

        // 서버를 바꾸면 로그인이 풀린다.
        server.DevSignIn = true;
        Assert.Null(await desk.DevSignInAsync("ana", null, null));
        Assert.Null(desk.SetServer("https://other.test"));
        Assert.False(desk.SignedIn);
    }

    [Fact]
    public async Task 브라우저에서_로그인하고_앱으로_돌아와_끝낸다()
    {
        var server = FakeServer.Install();
        TestApp.FreshDataDir();
        var desk = ServerDesk.Current;
        desk.SetServer(FakeServer.Url);

        // 초대 코드 없이 처음 들어오면 돌아올 때 까닭이 온다.
        var (url, problem) = await desk.StartLoginAsync(null, null);
        Assert.True(url is not null, problem);
        Assert.NotNull(desk.Account.PendingLoginId);
        await desk.FinishLoginAsync(server.Approve(url!, "google-ana"));
        Assert.Contains("초대 코드", desk.LastNotice);
        Assert.False(desk.SignedIn);
        Assert.Null(desk.Account.PendingLoginId);

        // 초대 코드와 이름을 적고 다시. 브라우저에 나가 있는 동안 앱이 꺼졌다 켜져도 끝낸다.
        (url, problem) = await desk.StartLoginAsync("OPEN-2", "아나");
        Assert.True(url is not null, problem);
        var returned = server.Approve(url!, "google-ana");
        Assert.True(ServerDesk.IsLoginReturn(returned));
        Assert.False(ServerDesk.IsLoginReturn("https://ked.test/?login=x&code=y"));
        ServerDesk.Reload();
        desk = ServerDesk.Current;

        // 이 기기가 시작하지 않은 로그인은 받지 않는다. 시작한 것은 그대로 남는다.
        await desk.FinishLoginAsync($"{ServerDesk.Redirect}?login=lgn_other&code=stolen");
        Assert.False(desk.SignedIn);
        Assert.NotNull(desk.Account.PendingLoginId);

        await desk.FinishLoginAsync(returned);
        Assert.True(desk.SignedIn, desk.LastNotice);
        Assert.Equal("아나", desk.Account.DisplayName);
        Assert.Contains("아나", desk.LastNotice);
        Assert.Null(desk.Account.PendingVerifier);

        // 같은 주소로 두 번은 끝내지 못한다.
        await desk.FinishLoginAsync(returned);
        Assert.Contains("시작한 로그인이 아니다", desk.LastNotice);

        // 이미 계정이 있으면 초대 코드 없이 들어온다.
        await desk.SignOutAsync();
        (url, _) = await desk.StartLoginAsync(null, null);
        await desk.FinishLoginAsync(server.Approve(url!, "google-ana"));
        Assert.True(desk.SignedIn, desk.LastNotice);
    }

    [Fact]
    public async Task 보관함의_것을_등록하고_다른_기기에서_받는다()
    {
        var server = FakeServer.Install();
        var (sample, library) = LibraryDeskTests.Open();
        LibraryDeskTests.Fill(sample, library);
        var ana = await SignInAsync("ana", "아나", "OPEN-1");
        var story = library.Parts().Items.First(p => LibraryDesk.IsStory(p.Item.Unit));
        var maru = library.Parts().Items.First(p => p.Item.Unit.Name == "maru");

        // 칸을 비우면 올리지 않는다.
        var before = server.Requests;
        Assert.NotNull((await ana.RegisterAsync(story, Terms with { Terms = " " })).Problem);
        Assert.Equal(before, server.Requests);

        Assert.Null((await ana.RegisterAsync(story, Terms)).Problem);
        Assert.Null((await ana.RegisterAsync(maru, new("마루", "모래 공방", "자유롭게 쓴다."))).Problem);
        var mine = await ana.BrowseAsync(null, null);
        Assert.Equal(["마루", "모래 시장"], mine.Items.Select(i => i.Latest.Listing.Title));   // 새로 등록한 것부터
        Assert.All(mine.Items, i => Assert.True(ana.IsMine(i)));
        Assert.Contains("내가 등록한", await ana.CollectAsync(mine.Items[0]));

        // 같은 자리에 다시 등록하면 다음 버전으로 더할 수 있다고 알린다. 원고를 고쳐 다시 담아 더한다.
        var session = StorySession.Open(sample, sample.Stories[0]);
        var first = session.FirstEpisode()!;
        var card = session.Cards(first.ChapterId, first.EpisodeId)[0].CardId;
        var row = session.Rows(card)[0];
        Assert.Null(session.SetLine(card, row.LineId, row.Speaker, row.Text + " 고쳤다."));
        await session.MergeAsync();
        var stored = library.Store(sample, library.In(sample).Items.First(u => u.Target == "stories/dune_bazaar"));
        Assert.True(stored.Problem is null, stored.Problem);
        var second = library.Parts().Items.First(p => p.Item.Id == stored.Item!.Id);
        var (again, existing) = await ana.RegisterAsync(second, Terms);
        Assert.Contains("다음 버전", again);
        Assert.NotNull(existing);
        Assert.Null((await ana.RegisterAsync(second, Terms with { Terms = "둘째 판의 조건." }, existing)).Problem);
        Assert.Equal(2, server.VersionsOf("stories/dune_bazaar"));

        // 다른 사람의 기기. 찾고 거르고 받는다.
        TestApp.FreshDataDir();
        var ben = await SignInAsync("ben", "벤", "OPEN-2");
        var other = new LibraryDesk();
        Assert.Empty(other.Parts().Items);
        Assert.Single((await ben.BrowseAsync(null, "portraits")).Items);
        Assert.Empty((await ben.BrowseAsync("없는 말", null)).Items);
        var found = Assert.Single((await ben.BrowseAsync("시장", null)).Items);
        Assert.False(ben.IsMine(found));
        Assert.Equal(2, found.Latest.Number);

        // 망가진 채 온 것은 버린다. 보관함에 서지 않는다.
        server.Corrupt = true;
        Assert.Contains("다르다", await ben.CollectAsync(found));
        Assert.Empty(other.Parts().Items);
        server.Corrupt = false;

        Assert.Null(await ben.CollectAsync(found));
        var got = Assert.Single(other.Parts().Items);
        Assert.Equal(second.Item.Id, got.Item.Id);
        Assert.Equal("모래 공방", got.Source!.Creator);
        Assert.Equal("둘째 판의 조건.", got.Source.Terms);
        Assert.Equal(1, server.Acquisitions);
        Assert.False(Directory.Exists(Path.Combine(PhoneLauncher.Root, "market")) && Directory.EnumerateFileSystemEntries(Path.Combine(PhoneLauncher.Root, "market")).Any());

        // 받은 것으로 새 작품을 짓는다. 받은 것은 다시 등록하지 않는다.
        var (project, why) = other.Create("받은 시장", [got]);
        Assert.True(project is not null, why);
        before = server.Requests;
        Assert.Contains("다시 등록하지 않는다", (await ben.RegisterAsync(got, Terms)).Problem);
        Assert.Equal(before, server.Requests);

        // 남의 등록물에는 버전을 더하지 못한다.
        LibraryDeskTests.Fill(Workspace.AddSample(), other);
        var bensMaru = other.Parts().Items.First(p => p.Item.Unit.Name == "dain");
        Assert.Contains("남이 등록한", (await ben.RegisterAsync(bensMaru, Terms, existing)).Problem);
    }

    [Fact]
    public async Task 번호가_다른_꾸러미는_보관함에_들이지_않는다()
    {
        var (sample, library) = LibraryDeskTests.Open();
        LibraryDeskTests.Fill(sample, library);
        var maru = library.Parts().Items.First(p => p.Item.Unit.Name == "maru").Item;
        var file = Path.Combine(Path.GetTempPath(), "km-recv-" + Guid.NewGuid().ToString("N") + ".kedpack");
        File.Copy(LibraryDesk.PackagePath(maru), file);
        var spare = file + ".spare";
        File.Copy(file, spare);
        await Task.CompletedTask;

        TestApp.FreshDataDir();
        var other = new LibraryDesk();
        // 서버가 적어 준 번호와 꾸러미 안의 번호가 다르다 — 서버는 꾸러미를 열지 않으므로 받는 쪽이 본다.
        var wrong = new string('a', 64);
        Assert.NotNull(other.Receive(file, wrong, new("마루", "누군가", "조건")).Problem);
        Assert.Empty(other.Parts().Items);
        Assert.NotNull(other.Receive(file, "../../밖", new("마루", "누군가", "조건")).Problem);

        File.Copy(spare, file, overwrite: true);
        var taken = other.Receive(file, maru.Id, new("마루", "누군가", "조건"));
        Assert.True(taken.Problem is null, taken.Problem);
        Assert.Equal("누군가", Assert.Single(other.Parts().Items).Source!.Creator);
        Assert.NotNull(other.Receive(file, maru.Id, new("마루", "누군가", "조건")).Problem);   // 파일은 이미 옮겨졌다
    }
}

/// <summary>계정 · 마켓 · 등록하기의 화면. 화면 없이 PC에서 본다. 브라우저는 시험이 대신한다.</summary>
public class ServerViewTests
{
    static void Jobs() => Dispatcher.UIThread.RunJobs();
    static void Click(Button button) { button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Jobs(); }
    static Button ByName(Control root, string name) => root.GetVisualDescendants().OfType<Button>().First(b => b.Name == name);
    static bool Has(Control root, string name) => root.GetVisualDescendants().OfType<Control>().Any(c => c.Name == name);
    static Button ByText(Control root, string text) => root.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == text);
    static TextBox Box(Control root, string name) => root.GetVisualDescendants().OfType<TextBox>().First(b => b.Name == name);
    static T Find<T>(Control root) where T : class => root.GetVisualDescendants().OfType<T>().First();

    static void Shot(Window window, string name)
    {
        var dir = Environment.GetEnvironmentVariable("KM_SHOTS");
        if (string.IsNullOrEmpty(dir)) return;
        Directory.CreateDirectory(dir);
        Jobs();
        using var file = File.Create(Path.Combine(dir, name + ".png"));
        Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(window)?.Save(file, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }

    static (Window Window, MainView Main) Open()
    {
        var main = new MainView();
        var window = new Window { Width = 360, Height = 800, Content = main };
        window.Show();
        Jobs();
        return (window, main);
    }

    [AvaloniaFact]
    public async Task 계정에서_서버를_적고_브라우저로_로그인한다()
    {
        var server = FakeServer.Install();
        TestApp.FreshDataDir();
        string? opened = null;
        AccountView.OpenBrowser = (_, url) => { opened = url; return Task.FromResult(true); };
        var (window, main) = Open();

        // 로그인하기 전의 마켓은 계정으로 가라고 한다.
        Click(ByText(main, "마켓"));
        Assert.False(Has(Find<MarketView>(main), "MarketSearch"));

        Click(ByText(main, "계정"));
        var account = Find<AccountView>(main);
        Shot(window, "b6-account-server");
        Box(account, "AccountServer").Text = "ked.test";
        Click(ByName(account, "AccountSetServer"));
        Assert.True(ServerDesk.Current.HasServer);
        Shot(window, "b6-account-login");

        // 쓸 수 없는 초대 코드는 브라우저를 열기 전에 알린다.
        Box(account, "AccountInvite").Text = "없는 코드";
        Box(account, "AccountName").Text = "아나";
        Click(ByName(account, "AccountLogin"));
        await account.Working; Jobs();
        Assert.Null(opened);
        Assert.Contains("초대 코드", account.NoticeText);

        Box(account, "AccountInvite").Text = "OPEN-1";
        Click(ByName(account, "AccountLogin"));
        await account.Working; Jobs();
        Assert.NotNull(opened);
        Assert.Null(account.NoticeText);

        // 브라우저에서 본인 확인을 마치고 앱으로 돌아온다 (기기의 껍데기가 돌아온 주소를 넘긴다).
        await ServerDesk.Current.FinishLoginAsync(server.Approve(opened!, "google-ana"));
        Jobs();
        Assert.True(ServerDesk.Current.SignedIn);
        Assert.Contains("아나", account.NoticeText);
        Assert.True(Has(account, "AccountSignOut"));
        Shot(window, "b6-account-in");

        Click(ByName(account, "AccountSignOut"));
        await account.Working; Jobs();
        Assert.False(ServerDesk.Current.SignedIn);

        // 개발 서버용 로그인.
        Click(ByName(account, "AccountDevToggle"));
        Click(ByName(account, "AccountDevLogin"));
        await account.Working; Jobs();
        Assert.NotNull(account.NoticeText);   // 이름을 적지 않았다
        Box(account, "AccountDevSubject").Text = "google-ana";
        Click(ByName(account, "AccountDevLogin"));
        await account.Working; Jobs();
        Assert.True(ServerDesk.Current.SignedIn, account.NoticeText);
    }

    [AvaloniaFact]
    public async Task 보관함에서_등록하고_다른_기기의_마켓에서_받는다()
    {
        var server = FakeServer.Install();
        var (sample, library) = LibraryDeskTests.Open();
        LibraryDeskTests.Fill(sample, library);
        var (window, main) = Open();

        // 로그인하지 않고 등록하려 하면 계정으로 가라고 한다.
        Click(ByText(main, "보관함"));
        var view = Find<LibraryView>(main);
        Click(ByName(view, "Pack-stories/dune_bazaar"));
        Click(ByName(view, "PackRegister"));
        Assert.Contains("로그인", view.NoticeText);
        Assert.IsType<ProjectListView>(main.Current);

        await ServerDeskTests.SignInAsync("ana", "아나", "OPEN-1");
        Click(ByName(view, "PackRegister"));
        var register = Assert.IsType<RegisterView>(main.Current);
        Assert.Equal("dune_bazaar", Box(register, "RegisterTitle").Text);
        Assert.Equal("아나", Box(register, "RegisterCreator").Text);
        Click(ByName(register, "RegisterSend"));
        await register.Working; Jobs();
        Assert.False(register.Done);   // 이용 조건을 적지 않았다
        Box(register, "RegisterTitle").Text = "모래 시장";
        Box(register, "RegisterTerms").Text = "비상업 작품에 쓸 수 있다. 출처를 적는다.";
        Shot(window, "b6-register");
        Click(ByName(register, "RegisterSend"));
        await register.Working; Jobs();
        Assert.True(register.Done, register.NoticeText);
        Shot(window, "b6-register-done");
        Assert.True(main.Back());
        Jobs();

        // 같은 것을 다시 등록하려 하면 다음 버전으로 더하는 단추가 선다(같은 꾸러미라 서버는 그것도 받지 않는다).
        view = Find<LibraryView>(main);
        Click(ByName(view, "Pack-stories/dune_bazaar"));
        Click(ByName(view, "PackRegister"));
        register = Assert.IsType<RegisterView>(main.Current);
        Box(register, "RegisterTerms").Text = "조건";
        Click(ByName(register, "RegisterSend"));
        await register.Working; Jobs();
        Assert.True(Has(register, "RegisterAddVersion"));
        Click(ByName(register, "RegisterAddVersion"));
        await register.Working; Jobs();
        Assert.Contains("이미 등록", register.NoticeText);
        Assert.False(register.Done);

        // 인물 둘과 배경도 올려 둔다 — 마켓의 쪽을 나눠 본다.
        foreach (var part in library.Parts().Items.Where(p => !LibraryDesk.IsStory(p.Item.Unit)))
            Assert.Null((await ServerDesk.Current.RegisterAsync(part, new(part.Item.Unit.Name, "모래 공방", "자유롭게 쓴다."))).Problem);
        server.PageSize = 3;

        // 다른 사람의 기기.
        TestApp.FreshDataDir();
        await ServerDeskTests.SignInAsync("ben", "벤", "OPEN-2");
        (window, main) = Open();
        Click(ByText(main, "마켓"));
        var market = Find<MarketView>(main);
        await market.Working; Jobs();
        Assert.Equal(3, market.Items.Count);
        Click(ByName(market, "MarketMore"));
        await market.Working; Jobs();
        Assert.Equal(4, market.Items.Count);
        Assert.False(Has(market, "MarketMore"));
        Shot(window, "b6-market");

        Click(ByName(market, "MarketKind-stories"));
        await market.Working; Jobs();
        var item = Assert.Single(market.Items);
        Click(ByName(market, "Market-" + item.ItemId));
        Shot(window, "b6-market-detail");
        Click(ByName(market, "MarketCollect"));
        await market.Working; Jobs();
        Assert.Contains("보관함에 받았다", market.NoticeText);
        Assert.False(Has(market, "MarketCollect"));   // 보관함에 있다

        // 보관함에 창작자와 이용 조건이 붙어 선다. 받은 것에는 등록하기가 없다.
        Click(ByText(main, "보관함"));
        view = Find<LibraryView>(main);
        var got = Assert.Single(view.Parts);
        Assert.Equal("아나", got.Source!.Creator);
        Click(ByName(view, "Pack-stories/dune_bazaar"));
        Assert.False(Has(view, "PackRegister"));
        Assert.True(Has(view, "PackExport"));
        Shot(window, "b6-library-received");

        // 내 것은 마켓에서 받기가 없다.
        await ServerDesk.Current.SignOutAsync();
        Assert.Null(await ServerDesk.Current.DevSignInAsync("ana", null, null));
        Click(ByText(main, "마켓"));
        market = Find<MarketView>(main);
        await market.Working; Jobs();
        Click(ByName(market, "Market-" + market.Items[0].ItemId));
        Assert.False(Has(market, "MarketCollect"));
    }
}
