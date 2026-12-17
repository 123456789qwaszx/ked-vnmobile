using System.Security.Cryptography;
using System.Text;
using Ked.Server.Client;

namespace Km.Ui.Work;

public enum SyncMark { LocalOnly, SignedOut, Working, Synced, Pending, RemoteAhead, Conflicts, Offline, Failed }

/// <summary>작품 하나의 맞춤 상태. 목록과 프로젝트 홈이 늘 보인다 (PLATFORM S10).</summary>
public sealed record SyncView(SyncMark Mark, string Text, int Pending = 0, int Conflicts = 0)
{
    public bool Linked => Mark is not (SyncMark.LocalOnly or SyncMark.SignedOut);
}

/// <summary>
/// 작품을 서버와 맞추는 쪽의 화면을 모르는 반 (PLAN M11 · PLATFORM S1 · S10). 맞추는 일은 서버 저장소의 라이브러리(<c>WorkSync</c>)가 한다 —
/// 자리마다 바탕 · 이 기기 · 서버를 견줘 받고 올리고, 둘 다 다르게 고친 것은 덮지 않고 고를 것으로 남긴다.
/// 여기는 그것을 이 기기의 프로젝트와 잇고 「언제」를 정한다:
///
///   앱을 열 때 · 목록으로 돌아올 때   이어 둔 작품을 모두 맞춘다(받고 올린다).
///   저장한 뒤                       그 작품을 올린다. 원고가 열려 있으므로 받지는 않는다 — 서버가 앞서 있으면 「받을 것이 있다」로 남긴다.
///   손 단추                         지금 맞춘다.
///
/// 맞춤 기록은 프로젝트 폴더 밖(<c>sync/</c>)에, 서버와 계정마다 따로 둔다. 서버나 계정을 바꾸면 그쪽의 잇기가 보인다.
/// </summary>
public sealed class SyncDesk
{
    static (string Root, SyncDesk Desk)? _kept;

    public static SyncDesk Current
    {
        get
        {
            if (_kept is { } kept && kept.Root == AppInfo.DataDir) return kept.Desk;
            var desk = new SyncDesk();
            _kept = (AppInfo.DataDir, desk);
            return desk;
        }
    }

    /// <summary>저장한 뒤 올리기까지 기다리는 사이. 이어서 고치는 동안 저장마다 올리지 않으려는 것이다. 시험이 줄인다.</summary>
    public static TimeSpan SaveDelay { get; set; } = TimeSpan.FromSeconds(4);

    readonly SemaphoreSlim _gate = new(1, 1);
    readonly Dictionary<string, LocalStatus> _local = [];
    readonly Dictionary<string, SyncResult> _last = [];
    readonly HashSet<string> _working = [];
    readonly Dictionary<string, CancellationTokenSource> _pending = [];
    IReadOnlyList<ServerWork> _remote = [];

    /// <summary>상태가 바뀌었다. 화면이 다시 그린다.</summary>
    public event Action? Changed;
    /// <summary>뒤에서 도는 맞추기. 시험이 기다린다.</summary>
    public Task Idle { get; private set; } = Task.CompletedTask;
    /// <summary>서버의 작품 목록을 읽지 못한 까닭.</summary>
    public string? RemoteProblem { get; private set; }

    static ServerDesk Server => ServerDesk.Current;

    // 서버와 계정마다 따로 둔다. 로그아웃해도 계정의 번호는 남지 않으므로, 들어와 있을 때만 잇기가 보인다.
    static string? StateRoot => Server.Account is { ServerUrl: { } url, AccountId: { } account }
        ? Path.Combine(AppInfo.DataDir, "sync", Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(url + "\n" + account)))[..16])
        : null;

    static WorkSync? Engine => Server.Client is { } client && StateRoot is { } root ? new WorkSync(client, root, DeviceLabel) : null;

    /// <summary>
    /// 다른 기기의 화면에 「어디서 고쳤는가」로 보이는 이 기기의 이름. 서버는 60자의 한 줄까지 받는다.
    /// 앱이 아는 기기의 글(<see cref="AppInfo.Device"/>)은 시험 기록용이라 길다 — 앞 마디(만든 곳과 모델)만 쓴다.
    /// </summary>
    internal static string DeviceLabel
    {
        get
        {
            var name = new string([.. AppInfo.Device.Split(" · ")[0].Where(c => !char.IsControl(c))]).Trim();
            if (name.Length > 60) name = name[..60].Trim();
            return name.Length == 0 ? "기기" : name;
        }
    }

    (string Root, List<SyncState> Links)? _links;

    /// <summary>
    /// 이어 둔 것. 화면이 상태를 물을 때마다 맞춤 기록의 파일을 읽지 않으려고 쥐고 있는다(작품마다 파일 목록이 든 기록이라 가볍지 않다).
    /// 라이브러리는 건네받은 것을 그 자리에서 고치고 적으므로 쥔 것이 곧 지금의 것이다. 서버나 계정이 바뀌면 다시 읽는다.
    /// </summary>
    List<SyncState> Links()
    {
        if (StateRoot is not { } root || Engine is not { } engine) return [];
        if (_links is { } kept && kept.Root == root) return kept.Links;
        List<SyncState> links = [.. engine.Links()];
        _links = (root, links);
        return links;
    }

    SyncState? Link(string folder)
    {
        var full = Path.GetFullPath(folder);
        return Links().FirstOrDefault(link => string.Equals(Path.GetFullPath(link.Folder), full, StringComparison.Ordinal));
    }

    // 새로 이은 것을 쥔 것에 넣는다. 같은 작품을 둘 쥐지 않는다 — 파일에서 읽은 앞의 것이 남으면 그것은 맞추기 전의 바탕이다.
    void Keep(SyncState link)
    {
        var links = Links();
        links.RemoveAll(other => other.WorkId == link.WorkId);
        links.Add(link);
    }

    static bool IsProject(SyncState link) => System.IO.File.Exists(Path.Combine(link.Folder, Kl.Core.KedProject.FileName));

    public SyncState? LinkOf(ProjectEntry project) => Link(project.Folder);

    // ── 상태 ──
    /// <summary>지금의 상태. 서버에 묻지 않는다 — 마지막으로 맞춘 결과와 마지막으로 훑은 것에서 낸다.</summary>
    public SyncView StateOf(ProjectEntry project)
    {
        if (Engine is null || LinkOf(project) is not { } link) return new(SyncMark.LocalOnly, "● 이 기기에만 있다");
        var conflicts = link.Conflicts.Count;
        var pending = _local.GetValueOrDefault(link.WorkId)?.Pending ?? 0;
        var waiting = pending > 0 ? $" · 대기 {pending}" : "";
        if (!Server.SignedIn) return new(SyncMark.SignedOut, "로그인하면 맞춘다" + waiting, pending, conflicts);
        if (_working.Contains(link.WorkId)) return new(SyncMark.Working, "맞추는 중…", pending, conflicts);
        if (conflicts > 0) return new(SyncMark.Conflicts, $"고를 것 {conflicts}개 — 두 기기에서 다르게 고쳤다", pending, conflicts);
        var last = _last.GetValueOrDefault(link.WorkId);
        if (last is { Outcome: SyncOutcome.Failed, Code: ServerProblem.Network }) return new(SyncMark.Offline, "오프라인 · 기기에 저장됨" + waiting, pending);
        if (last is { Outcome: SyncOutcome.Failed }) return new(SyncMark.Failed, "맞추지 못했다 — " + Say(last) + waiting, pending);
        if (last is { Outcome: SyncOutcome.RemoteAhead }) return new(SyncMark.RemoteAhead, "받을 것이 있다 — 목록으로 나가면 받는다" + waiting, pending);
        if (pending > 0) return new(SyncMark.Pending, "기기에 저장됨" + waiting, pending);
        return new(SyncMark.Synced, "서버와 같다");
    }

    /// <summary>
    /// 위 막대에 늘 보이는 짧은 말 (화면 시안 Q1-01의 저장 표시: 「서버와 같다」 · 「기기에 저장됨 · 대기 n」 · 「오프라인」).
    /// 서버를 쓰지 않는 작품은 「기기에 저장됨」이다.
    /// </summary>
    public string Short(ProjectEntry project)
    {
        var state = StateOf(project);
        var waiting = state.Pending > 0 ? $" · 대기 {state.Pending}" : "";
        return state.Mark switch
        {
            SyncMark.Synced => "서버와 같다",
            SyncMark.Working => "맞추는 중…",
            SyncMark.Conflicts => $"고를 것 {state.Conflicts}개",
            SyncMark.Offline => "오프라인" + waiting,
            SyncMark.RemoteAhead => "받을 것이 있다",
            SyncMark.Failed => "맞추지 못했다" + waiting,
            _ => "기기에 저장됨" + waiting,
        };
    }

    /// <summary>이름 때문에 맞추지 않는 파일.</summary>
    public IReadOnlyList<string> SkippedOf(ProjectEntry project) =>
        LinkOf(project) is { } link && _local.GetValueOrDefault(link.WorkId) is { } status ? status.Skipped : [];

    /// <summary>폴더를 훑어 안 올라간 것을 다시 센다. 서버에 묻지 않는다.</summary>
    public async Task RefreshAsync(ProjectEntry project)
    {
        if (Engine is not { } engine || Link(project.Folder) is not { } link) return;
        await _gate.WaitAsync();
        try { _local[link.WorkId] = await Task.Run(() => engine.Scan(link)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { CrashLog.Write("맞추려고 훑다가", e); }
        finally { _gate.Release(); }
        Changed?.Invoke();
    }

    // ── 맞추기 ──
    /// <summary>
    /// 한 번 맞춘다. <paramref name="receive"/>가 false면 올리기만 한다(원고가 열려 있을 때). 이어 두지 않은 작품이면 아무것도 하지 않는다.
    /// </summary>
    public async Task<SyncResult?> SyncAsync(ProjectEntry project, bool receive = true)
    {
        if (!Server.SignedIn || Engine is not { } engine || Link(project.Folder) is not { } link) return null;
        return await RunAsync(engine, link, receive);
    }

    async Task<SyncResult> RunAsync(WorkSync engine, SyncState link, bool receive)
    {
        _working.Add(link.WorkId);
        Changed?.Invoke();
        await _gate.WaitAsync();
        SyncResult result;
        try
        {
            // 지문을 세는 일이 화면을 붙잡지 않게 뒤에서 한다.
            result = await Task.Run(() => engine.SyncAsync(link, receive));
            _local[link.WorkId] = await Task.Run(() => engine.Scan(link));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            result = new(SyncOutcome.Failed, 0, 0, link.Conflicts.Count, "io", e.Message);
        }
        finally
        {
            _gate.Release();
            _working.Remove(link.WorkId);
        }
        _last[link.WorkId] = result;
        Server.Expire(result.Code);
        Changed?.Invoke();
        return result;
    }

    /// <summary>이어 둔 작품을 모두 맞추고, 서버에만 있는 작품을 읽는다. 앱을 열 때와 목록으로 돌아올 때 부른다.</summary>
    public Task SyncAllAsync() => Idle = Chain(Idle, async () =>
    {
        if (!Server.SignedIn || Engine is not { } engine || Server.Client is not { } client) return;
        var works = await client.ListWorksAsync();
        (_remote, RemoteProblem) = works.Value is { } list ? (list.Works, null) : (_remote, ServerDesk.Say(works.Problem!));
        Server.Expire(works.Problem?.Code);
        Changed?.Invoke();
        if (works.Problem is not null) return;
        foreach (var link in Links().ToList())
            if (IsProject(link)) await RunAsync(engine, link, receive: true);
    });

    /// <summary>
    /// 저장했다. 조금 기다렸다가 그 작품을 올린다. 그 사이에 또 저장하면 다시 기다린다. 받지는 않는다 — 원고가 열려 있다.
    /// </summary>
    public void NoteSaved(ProjectEntry project)
    {
        if (!Server.SignedIn || LinkOf(project) is not { } link) return;
        if (_pending.Remove(link.WorkId, out var earlier)) earlier.Cancel();
        var wait = _pending[link.WorkId] = new CancellationTokenSource();
        Idle = Chain(Idle, async () =>
        {
            try { await Task.Delay(SaveDelay, wait.Token); }
            catch (OperationCanceledException) { return; }
            if (_pending.GetValueOrDefault(link.WorkId) == wait) _pending.Remove(link.WorkId);
            await SyncAsync(project, receive: false);
        });
    }

    static async Task Chain(Task before, Func<Task> next)
    {
        try { await before; } catch (Exception e) when (e is IOException or InvalidOperationException) { CrashLog.Write("맞추다가", e); }
        await next();
    }

    // ── 올리기 · 가져오기 ──
    /// <summary>이 작품을 서버에 올려 잇는다. 이름이 겹치면 까닭과 함께 돌려준다 — 다른 이름을 적어 다시 부른다.</summary>
    public async Task<string?> PublishAsync(ProjectEntry project, string name)
    {
        if (!Server.SignedIn || Engine is not { } engine) return "먼저 계정에서 로그인한다.";
        name = name.Trim();
        if (name.Length is 0 or > 80 || name.Any(char.IsControl)) return "작품의 이름은 1~80자의 한 줄이다.";
        var (link, problem) = await engine.PublishAsync(project.Folder, name);
        if (link is not null) Keep(link);
        if (link is null)
        {
            Server.Expire(problem!.Code);
            return problem.Code == "work_exists"
                ? "같은 이름의 작품이 서버에 이미 있다. 다른 기기에서 올린 그 작품이면 목록의 「서버에 있는 작품」에서 가져온다. 다른 작품이면 이름을 바꿔 올린다."
                : ServerDesk.Say(problem);
        }
        var result = await RunAsync(engine, link, receive: true);
        return result.Outcome == SyncOutcome.Synced ? null : "서버에 이었지만 아직 다 올리지 못했다. " + Say(result);
    }

    /// <summary>서버에 있고 이 기기에 없는 작품. 가져오다 만 것도 든다.</summary>
    public IReadOnlyList<ServerWork> RemoteOnly()
    {
        if (!Server.SignedIn || Engine is null) return [];
        var here = Links().Where(IsProject).Select(link => link.WorkId).ToHashSet();
        return [.. _remote.Where(work => work.Head is not null && !here.Contains(work.WorkId))];
    }

    /// <summary>서버의 작품을 이 기기로 가져온다. 새 폴더에 이어 놓고 전부 받는다.</summary>
    public async Task<(ProjectEntry? Project, string? Problem)> FetchAsync(ServerWork work)
    {
        if (!Server.SignedIn || Engine is not { } engine) return (null, "먼저 계정에서 로그인한다.");
        // 가져오다 만 것이면 그 폴더에 이어서 받는다.
        var link = Links().FirstOrDefault(l => l.WorkId == work.WorkId);
        if (link is null)
        {
            var name = string.Concat(work.Name.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c is '/' or '\\' or ':' ? '_' : c)).Trim().TrimEnd('.');
            if (name.Length == 0) name = "작품";
            var folder = Path.Combine(Workspace.Root, name);
            for (var n = 2; Directory.Exists(folder); n++) folder = Path.Combine(Workspace.Root, $"{name}-{n}");
            link = engine.Attach(work, folder);
            Keep(link);
        }
        var result = await RunAsync(engine, link, receive: true);
        if (result.Outcome == SyncOutcome.Failed) return (null, "다 받지 못했다. " + Say(result) + " 다시 누르면 이어서 받는다.");
        return Workspace.Read(link.Folder) is { } project ? (project, null) : (null, "받았지만 프로젝트로 읽히지 않는다.");
    }

    // ── 고를 것 ──
    public IReadOnlyList<SyncConflict> ConflictsOf(ProjectEntry project) => LinkOf(project)?.Conflicts ?? [];

    /// <summary>고를 것 하나를 고른다. <paramref name="path"/>가 null이면 남은 것 전부다. 못 했으면 까닭.</summary>
    public string? Resolve(ProjectEntry project, string? path, bool keepMine)
    {
        if (Engine is not { } engine || Link(project.Folder) is not { } link) return "이어 둔 작품이 아니다.";
        var problem = path is null ? engine.ResolveAll(link, keepMine) : engine.Resolve(link, path, keepMine);
        Changed?.Invoke();
        return problem;
    }

    /// <summary>고를 것의 두 쪽을 견준다 — 폴더의 이 기기 것과, 받아 둔 다른 기기 것.</summary>
    public FilePeek PeekConflict(ProjectEntry project, SyncConflict conflict) =>
        Engine is { } engine && Link(project.Folder) is { } link
            ? FilePeeks.Compare(WorkSync.FileOf(link, conflict.Path), engine.TheirsFile(link, conflict), conflict.Path)
            : FilePeeks.Compare(null, null, conflict.Path);

    // ── 밀려난 것 ──
    /// <summary>고를 때 고르지 않은 쪽. 새로 밀려난 것부터.</summary>
    public IReadOnlyList<KeptFile> KeptOf(ProjectEntry project) =>
        [.. (LinkOf(project)?.Kept ?? []).OrderByDescending(kept => kept.At).ThenBy(kept => kept.Path, StringComparer.Ordinal)];

    /// <summary>밀려난 것과 폴더의 지금 것을 견준다. 앞쪽이 지금 것이다.</summary>
    public FilePeek PeekKept(ProjectEntry project, KeptFile kept) =>
        Engine is { } engine && Link(project.Folder) is { } link
            ? FilePeeks.Compare(WorkSync.FileOf(link, kept.Path), engine.KeptFileOf(link, kept), kept.Path)
            : FilePeeks.Compare(null, null, kept.Path);

    /// <summary>
    /// 밀려난 것을 되찾는다. 바꿔 놓는다 — 폴더의 지금 것이 밀려난 것이 된다. 되찾은 것은 이 기기가 고친 것으로 다음에 올라간다. 못 했으면 까닭.
    /// </summary>
    public string? Restore(ProjectEntry project, IReadOnlyList<KeptFile> files)
    {
        if (Engine is not { } engine || Link(project.Folder) is not { } link) return "이어 둔 작품이 아니다.";
        var problem = engine.Restore(link, files);
        Changed?.Invoke();
        _ = RefreshAsync(project);
        NoteSaved(project);
        return problem;
    }

    /// <summary>밀려난 것을 모두 비운다. 비운 것은 되찾지 못한다.</summary>
    public void ForgetKept(ProjectEntry project)
    {
        if (Engine is not { } engine || Link(project.Folder) is not { } link) return;
        engine.Forget(link);
        Changed?.Invoke();
    }

    /// <summary>맞추지 못한 까닭을 화면의 말로.</summary>
    public static string Say(SyncResult result) => result.Code switch
    {
        null => result.Outcome switch
        {
            SyncOutcome.Conflicts => $"고를 것이 {result.Conflicts}개 있다.",
            SyncOutcome.RemoteAhead => "서버에 받을 것이 있다.",
            _ => "",
        },
        "folder_missing" => "이 작품의 폴더가 없다.",
        "folder_empty" => "이 작품의 폴더가 비어 있다. 서버의 작품을 비우지 않았다.",
        "files_changing" => "올리는 사이에 파일이 바뀌었다. 조금 뒤에 다시 맞춘다.",
        "busy" => "다른 기기가 거듭 먼저 올렸다. 조금 뒤에 다시 맞춘다.",
        "io" => "기기의 파일을 읽거나 쓰지 못했다. " + result.Detail,
        "not_found" => "서버에 그 작품이 없다.",
        _ => ServerDesk.Say(new ServerProblem(0, result.Code, result.Detail ?? "")),
    };
}
