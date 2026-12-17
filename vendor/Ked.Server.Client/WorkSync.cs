using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ked.Server.Client;

/// <summary>
/// 기기가 작품 하나에 대해 적어 두는 것(<c>ked-sync/1</c>). 프로젝트 폴더 밖에 둔다 — Git으로 관리하는 프로젝트를 더럽히지 않는다.
/// <c>Revision</c>과 <c>Base</c>가 바탕이다: 마지막으로 서버와 맞춘 시점의 번호와 그때의 목록.
/// </summary>
public sealed class SyncState
{
    public string Format { get; set; } = "ked-sync/1";
    public string WorkId { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>이어 둔 프로젝트 폴더.</summary>
    public string Folder { get; set; } = "";
    public int Revision { get; set; }
    public List<WorkFile> Base { get; set; } = [];
    /// <summary>지문을 다시 세지 않으려고 적어 두는 것. 길이와 고친 때가 같으면 지문도 같다고 본다.</summary>
    public List<SeenFile> Seen { get; set; } = [];
    public List<SyncConflict> Conflicts { get; set; } = [];
    /// <summary>밀려난 것. 고를 때 고르지 않은 쪽이다. 사람이 비울 때까지 둔다.</summary>
    public List<KeptFile> Kept { get; set; } = [];
    public DateTimeOffset? SyncedAt { get; set; }
}

/// <summary><c>Stamp</c>은 고친 때다. 0이면 믿지 않는다 — 다음에 지문을 다시 센다.</summary>
public sealed record SeenFile(string Path, long Size, long Stamp, string Sha256);

/// <summary>
/// 고를 것 하나. 두 기기가 같은 자리를 다르게 고쳤다. 폴더의 파일은 이 기기의 것 그대로이고 서버의 것(<c>Theirs</c>)은 폴더 밖에 받아 두었다.
/// <c>Theirs</c>가 없으면 다른 기기가 그 파일을 지운 것이다. 없는 것도 없다고 적는다 — 칸이 빠지면 적어 둔 것을 다시 읽지 못한다.
/// </summary>
public sealed record SyncConflict(string Path, [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] WorkFile? Theirs, string Device,
    DateTimeOffset At);

/// <summary>
/// 밀려난 것 하나. 고를 때 고르지 않은 쪽을 버리지 않고 폴더 밖에 둔 것이다. <c>Device</c>가 없으면 이 기기에 있던 것이고, 있으면 그 기기의 것이다.
/// 한꺼번에 고른 것은 <c>At</c>이 같다.
/// </summary>
public sealed record KeptFile(string Path, string Sha256, long Size, [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? Device,
    DateTimeOffset At);

/// <summary>폴더의 지금. <c>Pending</c>은 바탕과 다른 자리의 수(안 올라간 것), <c>Skipped</c>는 이름 때문에 맞추지 않는 파일이다.</summary>
public sealed record LocalStatus(int Pending, int Conflicts, IReadOnlyList<string> Skipped);

public enum SyncOutcome
{
    /// <summary>서버와 같다.</summary>
    Synced,
    /// <summary>서버에 받을 것이 있다. 받지 말라고 해서(<c>receive: false</c>) 그대로 두었다.</summary>
    RemoteAhead,
    /// <summary>고를 것이 남아 있어 올리지 않았다.</summary>
    Conflicts,
    Failed,
}

/// <summary>
/// 한 번 맞춘 결과. <c>Code</c>는 서버의 까닭이거나 이 라이브러리의 것이다:
/// <c>folder_missing</c> · <c>folder_empty</c> · <c>files_changing</c>(올리는 사이에 파일이 바뀌었다) · <c>io</c> · <c>busy</c>(다른 기기가 거듭 먼저 올렸다).
/// </summary>
public sealed record SyncResult(SyncOutcome Outcome, int Received, int Sent, int Conflicts, string? Code = null, string? Detail = null);

public sealed record SyncProgress(bool Sending, int Done, int Total);

/// <summary>
/// 작품을 서버와 맞춘다(docs/spec/sync.md §6). 화면을 모른다. 런처와 폰 앱이 같이 쓴다(PLATFORM S7의 조건).
/// 자리마다 셋 — 바탕 · 이 기기 · 서버 — 을 견준다. 한쪽만 바뀐 것은 받거나 올리고, 둘 다 다르게 바뀐 것은 덮지 않고 고를 것으로 남긴다(S5).
/// 언제 부를지는 앱이 정한다. 같은 작품을 동시에 두 번 맞추지 않는 것도 앱의 일이다.
/// </summary>
public sealed class WorkSync(KedServerClient client, string stateRoot, string device)
{
    // ── 이어 둔 것 ──

    /// <summary>이 기기가 서버의 작품과 이어 둔 것 전부.</summary>
    public IReadOnlyList<SyncState> Links()
    {
        if (!Directory.Exists(stateRoot)) return [];
        List<SyncState> links = [];
        foreach (string folder in Directory.GetDirectories(stateRoot))
            if (Load(Path.Combine(folder, "state.json")) is { } state) links.Add(state);
        return links;
    }

    public SyncState? LinkOf(string folder)
    {
        string full = Path.GetFullPath(folder);
        return Links().FirstOrDefault(link => string.Equals(Path.GetFullPath(link.Folder), full, StringComparison.Ordinal));
    }

    /// <summary>이 폴더를 서버에 새 작품으로 올려 잇는다. 잇기만 한다 — 파일은 <see cref="SyncAsync"/>가 올린다.</summary>
    public async Task<(SyncState? Link, ServerProblem? Problem)> PublishAsync(string folder, string name, CancellationToken cancellation = default)
    {
        var created = await client.CreateWorkAsync(name, cancellation);
        if (created.Value is not { } work) return (null, created.Problem);
        return (Attach(work, folder), null);
    }

    /// <summary>
    /// 서버의 작품을 이 폴더에 잇는다. 새 기기에서 가져올 때 쓴다 — 빈 폴더에 이어 놓고 <see cref="SyncAsync"/>를 부르면 전부 받는다.
    /// 비어 있지 않은 폴더에 이어도 된다. 같은 자리의 다른 내용은 고를 것이 된다.
    /// </summary>
    public SyncState Attach(ServerWork work, string folder)
    {
        Directory.CreateDirectory(folder);
        var state = new SyncState { WorkId = work.WorkId, Name = work.Name, Folder = Path.GetFullPath(folder) };
        Save(state);
        return state;
    }

    /// <summary>잇기를 끊는다. 폴더와 서버의 작품은 그대로다. 적어 둔 것과 받아 둔 것만 지운다.</summary>
    public void Detach(SyncState link)
    {
        string folder = StateFolder(link.WorkId);
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
    }

    // ── 지금의 상태 ──

    /// <summary>폴더를 훑어 바탕과 견준다. 서버에 묻지 않는다.</summary>
    public LocalStatus Scan(SyncState link)
    {
        if (!Directory.Exists(link.Folder)) return new(0, link.Conflicts.Count, []);
        var (local, skipped) = ScanFolder(link);
        Save(link);
        return new(Differences(local, link.Base), link.Conflicts.Count, skipped);
    }

    // ── 맞추기 ──

    /// <summary>
    /// 한 번 맞춘다. 받고, 고를 것이 없으면 올린다. <paramref name="receive"/>가 false면 받지 않는다 —
    /// 서버가 앞서 있으면 아무것도 바꾸지 않고 <see cref="SyncOutcome.RemoteAhead"/>를 돌려준다(고치고 있는 원고가 열려 있을 때 쓴다).
    /// </summary>
    public async Task<SyncResult> SyncAsync(SyncState link, bool receive = true, IProgress<SyncProgress>? progress = null,
        CancellationToken cancellation = default)
    {
        if (!Directory.Exists(link.Folder)) return new(SyncOutcome.Failed, 0, 0, link.Conflicts.Count, "folder_missing", "이어 둔 폴더가 없다.");
        int received = 0;
        try
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                var work = await client.GetWorkAsync(link.WorkId, cancellation);
                if (work.Value is not { } remote) return Failed(link, received, work.Problem!);
                int head = remote.Head?.Number ?? 0;
                if (head != link.Revision)
                {
                    if (!receive) return new(SyncOutcome.RemoteAhead, received, 0, link.Conflicts.Count);
                    var revision = await client.GetRevisionAsync(link.WorkId, head, cancellation);
                    if (revision.Value is not { Files: { } } theirs) return Failed(link, received, revision.Problem ?? new(0, ServerProblem.BadResponse, "목록이 없다."));
                    var taken = await ReceiveAsync(link, theirs, progress, cancellation);
                    if (taken.Problem is { } problem) return Failed(link, received, problem);
                    received += taken.Count;
                }
                if (link.Conflicts.Count > 0) return new(SyncOutcome.Conflicts, received, 0, link.Conflicts.Count);

                var (local, _) = ScanFolder(link);
                int sending = Differences(local, link.Base);
                if (sending == 0)
                {
                    link.SyncedAt = DateTimeOffset.UtcNow;
                    Save(link);
                    return new(SyncOutcome.Synced, received, 0, 0);
                }
                // 폴더가 통째로 비었으면 지운 것이 아니라 사라진 것으로 본다. 서버의 것을 지우지 않는다.
                if (local.Count == 0)
                    return new(SyncOutcome.Failed, received, 0, 0, "folder_empty", "폴더가 비어 있다. 서버의 작품을 비우지 않는다.");

                var known = link.Base.ToDictionary(Key);
                var changed = local.Where(file => !known.TryGetValue(Key(file), out var old) || old != file).ToList();
                var missing = await client.FindMissingBlobsAsync(link.WorkId, [.. changed.Select(file => file.Sha256)], cancellation);
                if (missing.Value is not { } upload) return Failed(link, received, missing.Problem!);
                for (int i = 0; i < upload.Count; i++)
                {
                    progress?.Report(new(true, i, upload.Count));
                    var file = changed.First(f => f.Sha256 == upload[i]);
                    await using var stream = File.OpenRead(FullPath(link, file.Path));
                    if (await client.UploadBlobAsync(link.WorkId, file.Sha256, stream, stream.Length, cancellation) is { } problem)
                        return problem.Code == "blob_mismatch"
                            ? new(SyncOutcome.Failed, received, 0, 0, "files_changing", "올리는 사이에 파일이 바뀌었다. 다음에 다시 맞춘다.")
                            : Failed(link, received, problem);
                }
                progress?.Report(new(true, upload.Count, upload.Count));

                var pushed = await client.PushRevisionAsync(link.WorkId, link.Revision, device, local, cancellation);
                if (pushed.Problem is { Code: "revision_conflict" })
                {
                    // 그 사이에 다른 기기가 올렸다. 받고 다시 한다.
                    if (!receive) return new(SyncOutcome.RemoteAhead, received, 0, 0);
                    continue;
                }
                if (pushed.Value is not { } mine) return Failed(link, received, pushed.Problem!);
                link.Revision = mine.Number;
                link.Base = local;
                link.SyncedAt = DateTimeOffset.UtcNow;
                Save(link);
                return new(SyncOutcome.Synced, received, sending, 0);
            }
            return new(SyncOutcome.Failed, received, 0, link.Conflicts.Count, "busy", "다른 기기가 거듭 먼저 올렸다. 조금 뒤에 다시 맞춘다.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new(SyncOutcome.Failed, received, 0, link.Conflicts.Count, "io", e.Message);
        }
    }

    private static SyncResult Failed(SyncState link, int received, ServerProblem problem) =>
        new(SyncOutcome.Failed, received, 0, link.Conflicts.Count, problem.Code, problem.Detail);

    // 서버의 머리를 받아 셋을 견준다. 받을 내용을 먼저 폴더 밖에 모두 내려받고, 그 다음에 폴더를 바꾼다 — 받다가 끊기면 폴더는 그대로다.
    private async Task<(int Count, ServerProblem? Problem)> ReceiveAsync(SyncState link, ServerRevision theirs, IProgress<SyncProgress>? progress,
        CancellationToken cancellation)
    {
        // 서버가 준 목록도 믿지 않는다(docs/spec/sync.md §5.3). 어긋난 자리는 폴더 밖이나 Git의 자리에 파일을 쓴다 — 하나라도 있으면 통째로 받지 않는다.
        if (Refuse(theirs.Files!) is { } refused) return (0, new(0, ServerProblem.BadResponse, refused));

        var (localFiles, _) = ScanFolder(link);
        var local = localFiles.ToDictionary(Key);
        var seen = link.Seen.ToDictionary(file => file.Path.ToUpperInvariant());
        var known = link.Base.ToDictionary(Key);
        var remote = theirs.Files!.ToDictionary(Key);

        List<WorkFile> newBase = [];
        List<(WorkFile? Mine, WorkFile Theirs)> fetch = [];
        List<WorkFile> delete = [];
        Dictionary<string, SyncConflict> conflicts = link.Conflicts.ToDictionary(conflict => conflict.Path.ToUpperInvariant());

        foreach (string key in local.Keys.Union(known.Keys).Union(remote.Keys).ToList())
        {
            local.TryGetValue(key, out var l);
            known.TryGetValue(key, out var b);
            remote.TryGetValue(key, out var r);
            if (l == r)
            {
                // 둘이 같다(같이 바뀌었거나 그대로다). 고를 것이었다면 풀렸다.
                conflicts.Remove(key);
                if (r != null) newBase.Add(r);
            }
            else if (l == b)
            {
                // 이 기기는 그대로이고 서버가 바뀌었다. 받는다.
                if (r == null) delete.Add(l!);
                else { fetch.Add((l, r)); newBase.Add(r); }
            }
            else if (r == b)
            {
                // 서버는 그대로이고 이 기기가 바뀌었다. 둔다 — 올릴 것이다.
                if (b != null) newBase.Add(b);
            }
            else
            {
                // 둘 다 다르게 바뀌었다. 덮지 않는다.
                conflicts[key] = new((l ?? r ?? b)!.Path, r, theirs.Device, theirs.CreatedAt);
                if (r != null) newBase.Add(r);
            }
        }

        // 내려받기. 같은 내용이 이 기기에 이미 있으면(옮긴 파일) 그것을 쓴다.
        string incoming = Path.Combine(StateFolder(link.WorkId), "incoming");
        string kept = Path.Combine(StateFolder(link.WorkId), "theirs");
        Directory.CreateDirectory(incoming);
        Directory.CreateDirectory(kept);
        var bySha = localFiles.GroupBy(file => file.Sha256).ToDictionary(group => group.Key, group => group.First());
        var wanted = fetch.Select(pair => (File: pair.Theirs, Folder: incoming))
            .Concat(conflicts.Values.Where(conflict => conflict.Theirs != null).Select(conflict => (File: conflict.Theirs!, Folder: kept)))
            .Where(want => !HasCopy(want.Folder, want.File)).DistinctBy(want => (want.File.Sha256, want.Folder)).ToList();
        for (int i = 0; i < wanted.Count; i++)
        {
            progress?.Report(new(false, i, wanted.Count));
            var (file, folder) = wanted[i];
            string target = Path.Combine(folder, file.Sha256);
            string part = target + ".part";
            if (bySha.TryGetValue(file.Sha256, out var same) && same.Size == file.Size)
            {
                File.Copy(FullPath(link, same.Path), part, overwrite: true);
            }
            else
            {
                await using var output = File.Create(part);
                if (await client.DownloadBlobAsync(link.WorkId, file, output, cancellation) is { } problem)
                {
                    output.Close();
                    File.Delete(part);
                    return (0, problem);
                }
            }
            File.Move(part, target, overwrite: true);
        }
        progress?.Report(new(false, wanted.Count, wanted.Count));

        // 폴더를 바꾼다. 바꾸기 직전에 그 파일이 훑은 뒤로 또 바뀌었는지 본다 — 바뀌었으면 덮지 않고 고를 것으로 돌린다.
        int applied = 0;
        foreach (var (mine, file) in fetch)
        {
            string target = FullPath(link, file.Path);
            string key = Key(file);
            if (ChangedSince(link, mine, file.Path, seen))
            {
                MoveCopy(incoming, kept, file);
                conflicts[key] = new(file.Path, file, theirs.Device, theirs.CreatedAt);
                continue;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            // 대소문자만 바뀐 이름이면 앞의 이름을 치운다(대소문자를 가리는 기기에서 둘이 되지 않게).
            if (mine != null && mine.Path != file.Path && File.Exists(FullPath(link, mine.Path))) File.Delete(FullPath(link, mine.Path));
            File.Copy(Path.Combine(incoming, file.Sha256), target + ".part", overwrite: true);
            File.Move(target + ".part", target, overwrite: true);
            seen[key] = new(file.Path, file.Size, 0, file.Sha256);
            applied++;
        }
        foreach (var file in delete)
        {
            string key = Key(file);
            if (ChangedSince(link, file, file.Path, seen))
            {
                conflicts[key] = new(file.Path, null, theirs.Device, theirs.CreatedAt);
                continue;
            }
            string target = FullPath(link, file.Path);
            File.Delete(target);
            seen.Remove(key);
            RemoveEmptyFolders(link.Folder, Path.GetDirectoryName(target)!);
            applied++;
        }
        Directory.Delete(incoming, recursive: true);

        // 풀린 고를 것의 받아 둔 사본을 치운다.
        var needed = conflicts.Values.Where(conflict => conflict.Theirs != null).Select(conflict => conflict.Theirs!.Sha256).ToHashSet();
        foreach (string copy in Directory.GetFiles(kept))
            if (!needed.Contains(Path.GetFileName(copy))) File.Delete(copy);

        link.Revision = theirs.Number;
        link.Base = Sorted(newBase);
        link.Conflicts = [.. conflicts.Values.OrderBy(conflict => conflict.Path, StringComparer.Ordinal)];
        link.Seen = [.. seen.Values];
        Save(link);
        return (applied, null);
    }

    // ── 고르기 ──

    /// <summary>
    /// 고를 것 하나를 고른다. <paramref name="keepMine"/>이면 이 기기의 것을 두고(다음에 올라가 머리가 된다), 아니면 다른 기기의 것으로 바꾼다.
    /// 어느 쪽도 버리지 않는다 — 고르지 않은 쪽은 밀려난 것(<see cref="SyncState.Kept"/>)으로 남는다. 못 했으면 까닭.
    /// </summary>
    public string? Resolve(SyncState link, string path, bool keepMine) => Resolve(link, path, keepMine, DateTimeOffset.UtcNow);

    private string? Resolve(SyncState link, string path, bool keepMine, DateTimeOffset at)
    {
        if (link.Conflicts.FirstOrDefault(c => string.Equals(c.Path, path, StringComparison.OrdinalIgnoreCase)) is not { } conflict) return "고를 것이 아니다.";
        try
        {
            string target = FullPath(link, conflict.Path);
            string? copy = TheirsFile(link, conflict);
            if (keepMine)
            {
                // 다른 기기의 것을 고르지 않았다. 받아 두었던 그것을 남긴다.
                if (copy != null && conflict.Theirs is { } theirs) Keep(link, copy, new(conflict.Path, theirs.Sha256, theirs.Size, conflict.Device, at));
            }
            else
            {
                if (conflict.Theirs != null && copy == null) return "받아 둔 것이 없다. 다시 맞춘 뒤에 고른다.";
                // 이 기기의 것을 밀어낸다.
                if (File.Exists(target)) Keep(link, target, new(conflict.Path, Hash(target), new FileInfo(target).Length, null, at));
                if (copy != null) Place(copy, target);
                else
                {
                    File.Delete(target);
                    RemoveEmptyFolders(link.Folder, Path.GetDirectoryName(target)!);
                }
            }
            link.Conflicts.Remove(conflict);
            if (conflict.Theirs is { } used && link.Conflicts.All(other => other.Theirs?.Sha256 != used.Sha256))
                File.Delete(Path.Combine(StateFolder(link.WorkId), "theirs", used.Sha256));
            Save(link);
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return e.Message;
        }
    }

    /// <summary>남은 고를 것을 한꺼번에 고른다. 한 묶음으로 적는다 — 밀려난 것의 때가 같다. 못 한 것이 있으면 첫 까닭.</summary>
    public string? ResolveAll(SyncState link, bool keepMine)
    {
        string? problem = null;
        var at = DateTimeOffset.UtcNow;
        foreach (var conflict in link.Conflicts.ToList()) problem ??= Resolve(link, conflict.Path, keepMine, at);
        return problem;
    }

    // ── 내용을 볼 자리 ──

    /// <summary>프로젝트 폴더 안의 그 자리의 파일. 있는지는 부르는 쪽이 본다.</summary>
    public static string FileOf(SyncState link, string path) => FullPath(link, path);

    /// <summary>고를 것의 다른 기기 쪽 내용을 받아 둔 파일. 다른 기기가 지웠거나 받아 둔 것이 없으면 null.</summary>
    public string? TheirsFile(SyncState link, SyncConflict conflict) =>
        conflict.Theirs is { } theirs && Path.Combine(StateFolder(link.WorkId), "theirs", theirs.Sha256) is var file && File.Exists(file) ? file : null;

    /// <summary>밀려난 것의 내용이 든 파일. 없으면 null.</summary>
    public string? KeptFileOf(SyncState link, KeptFile kept) =>
        Path.Combine(StateFolder(link.WorkId), "kept", kept.Sha256) is var file && File.Exists(file) ? file : null;

    // ── 되찾기 ──

    /// <summary>
    /// 밀려난 것을 되찾는다. 바꿔 놓는다 — 폴더의 지금 것이 밀려난 것이 되고 밀려나 있던 것이 폴더에 선다. 그래서 되찾기도 되돌릴 수 있다.
    /// 되찾은 것은 이 기기가 고친 것으로 다음에 올라간다. 여럿을 주면 한 묶음으로 바꿔 놓는다. 고를 것이 남은 자리는 되찾지 못한다. 못 한 것이 있으면 첫 까닭.
    /// </summary>
    public string? Restore(SyncState link, IReadOnlyList<KeptFile> files)
    {
        string? problem = null;
        var at = DateTimeOffset.UtcNow;
        try
        {
            foreach (var kept in files)
            {
                if (!link.Kept.Contains(kept)) continue;
                if (link.Conflicts.Any(conflict => string.Equals(conflict.Path, kept.Path, StringComparison.OrdinalIgnoreCase)))
                {
                    problem ??= "고를 것이 남은 자리다. 먼저 고른다.";
                    continue;
                }
                if (KeptFileOf(link, kept) is not { } source)
                {
                    problem ??= "밀려난 것의 내용이 없다.";
                    link.Kept.Remove(kept);
                    continue;
                }
                string target = FullPath(link, kept.Path);
                // 꺼낼 것을 먼저 따로 떠 둔다. 지금 것이 같은 내용의 자리로 밀려나도 섞이지 않는다.
                string taking = source + ".part";
                File.Copy(source, taking, overwrite: true);
                link.Kept.Remove(kept);
                if (File.Exists(target) && Hash(target) is var now && now != kept.Sha256)
                    Keep(link, target, new(kept.Path, now, new FileInfo(target).Length, null, at));
                Place(taking, target);
                File.Delete(taking);
                Sweep(link);
            }
            Save(link);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Save(link);
            return e.Message;
        }
        return problem;
    }

    /// <summary>밀려난 것을 비운다. <paramref name="files"/>가 없으면 전부다. 비운 것은 되찾지 못한다.</summary>
    public void Forget(SyncState link, IReadOnlyList<KeptFile>? files = null)
    {
        if (files is null) link.Kept.Clear();
        else link.Kept.RemoveAll(files.Contains);
        Sweep(link);
        Save(link);
    }

    // 파일을 밀려난 것으로 떠 두고 적는다. 내용이 같은 것은 한 번만 둔다. 같은 자리 · 같은 내용 · 같은 기기의 줄은 새 때로 갈아 적는다.
    private void Keep(SyncState link, string file, KeptFile entry)
    {
        string folder = Path.Combine(StateFolder(link.WorkId), "kept");
        Directory.CreateDirectory(folder);
        string target = Path.Combine(folder, entry.Sha256);
        if (!File.Exists(target)) File.Copy(file, target);
        link.Kept.RemoveAll(old => old.Path == entry.Path && old.Sha256 == entry.Sha256 && old.Device == entry.Device);
        link.Kept.Add(entry);
    }

    // 어느 줄도 가리키지 않는 밀려난 내용을 치운다.
    private void Sweep(SyncState link)
    {
        string folder = Path.Combine(StateFolder(link.WorkId), "kept");
        if (!Directory.Exists(folder)) return;
        var needed = link.Kept.Select(kept => kept.Sha256).ToHashSet();
        foreach (string file in Directory.GetFiles(folder))
            if (!needed.Contains(Path.GetFileName(file))) File.Delete(file);
    }

    private static void Place(string source, string target)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(source, target + ".part", overwrite: true);
        File.Move(target + ".part", target, overwrite: true);
    }

    // ── 훑기 ──

    /// <summary>자리가 서버가 받는 꼴인가(docs/spec/sync.md §5.1). 서버와 따로 적었다 — 둘이 어긋나면 시험이 깨진다.</summary>
    public static bool IsValidPath(string path)
    {
        if (path.Length is 0 or > 768 || !path.IsNormalized()) return false;
        return path.Split('/').All(part => part.Length is > 0 and <= 255 && !part.EndsWith('.') && part.Trim() == part &&
            !part.Any(char.IsControl) && part.IndexOfAny(['\\', ':', '*', '?', '"', '<', '>', '|']) < 0 &&
            !part.Equals(".git", StringComparison.OrdinalIgnoreCase));
    }

    // 받는 목록의 검사. 올릴 때 서버가 하는 검사와 같은 것을 받는 쪽도 한다. 받을 수 없으면 까닭.
    private static string? Refuse(IReadOnlyList<WorkFile> files)
    {
        HashSet<string> keys = [];
        foreach (var file in files)
        {
            if (file is not { Path: not null, Sha256: not null } || !IsValidPath(file.Path)) return "서버가 준 목록에 받을 수 없는 자리가 있다.";
            if (file.Sha256.Length != 64 || !file.Sha256.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f')) return "서버가 준 목록에 꼴이 다른 지문이 있다.";
            if (file.Size < 0) return "서버가 준 목록에 길이가 음수인 줄이 있다.";
            if (!keys.Add(Key(file))) return "서버가 준 목록에 대소문자만 다른 자리가 겹쳐 있다.";
        }
        return null;
    }

    // 조용히 빼는 것(docs/spec/sync.md §6.3). 버전 관리와 편집기의 폴더, 툴과 Player가 주고받는 파일, 임시 파일, 기기가 만드는 파일.
    // 툴이 프로젝트 안에 두는 숨김 기록(.composed.json · .delivered.json)은 빼지 않는다 — 함께 오가야 한다.
    private static readonly HashSet<string> QuietNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git", ".svn", ".hg", ".vs", ".idea",
        "player.log", "player-trace.json", "player-request.json", "player.lock",
        "Thumbs.db", "desktop.ini", ".DS_Store",
    };

    private static bool Quiet(string name) => QuietNames.Contains(name) ||
        name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".part", StringComparison.OrdinalIgnoreCase);

    private static (List<WorkFile> Files, List<string> Skipped) ScanFolder(SyncState link)
    {
        var seen = link.Seen.ToDictionary(file => file.Path, StringComparer.Ordinal);
        List<WorkFile> files = [];
        List<SeenFile> now = [];
        List<string> skipped = [];
        HashSet<string> keys = [];
        void Walk(string folder, string prefix)
        {
            foreach (string path in Directory.GetFiles(folder).Order(StringComparer.Ordinal))
            {
                string name = Path.GetFileName(path);
                if (Quiet(name) || File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) continue;
                string relative = prefix + name;
                if (!IsValidPath(relative) || !keys.Add(relative.ToUpperInvariant())) { skipped.Add(relative); continue; }
                var info = new FileInfo(path);
                long stamp = info.LastWriteTimeUtc.Ticks;
                string sha = seen.TryGetValue(relative, out var known) && known.Size == info.Length && known.Stamp == stamp ? known.Sha256 : Hash(path);
                files.Add(new(relative, info.Length, sha));
                // 방금 고친 파일의 고친 때는 믿지 않는다(0으로 적는다) — 때를 성기게 적는 저장소에서는 같은 때 안에 또 고쳐도 표가 나지 않는다.
                now.Add(new(relative, info.Length, DateTime.UtcNow - info.LastWriteTimeUtc < Fresh ? 0 : stamp, sha));
            }
            foreach (string path in Directory.GetDirectories(folder).Order(StringComparer.Ordinal))
            {
                string name = Path.GetFileName(path);
                if (Quiet(name) || File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) continue;
                Walk(path, prefix + name + "/");
            }
        }
        Walk(link.Folder, "");
        link.Seen = now;
        return (Sorted(files), skipped);
    }

    private static readonly TimeSpan Fresh = TimeSpan.FromSeconds(3);

    private static string Hash(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    // 훑은 뒤로 이 자리가 또 바뀌었는가. 훑을 때 없던 자리에 파일이 생긴 것도 바뀐 것이다.
    private static bool ChangedSince(SyncState link, WorkFile? scanned, string path, Dictionary<string, SeenFile> seen)
    {
        var info = new FileInfo(FullPath(link, scanned?.Path ?? path));
        if (scanned == null) return info.Exists;
        if (!info.Exists || info.Length != scanned.Size) return true;
        if (seen.TryGetValue(scanned.Path.ToUpperInvariant(), out var known) && known.Stamp != 0 && info.LastWriteTimeUtc.Ticks == known.Stamp) return false;
        return Hash(info.FullName) != scanned.Sha256;
    }

    private static int Differences(List<WorkFile> local, List<WorkFile> known)
    {
        // 바탕과 다른 자리의 수. 고친 것 · 생긴 것 · 지워진 것을 자리마다 한 번씩 센다.
        var before = known.ToDictionary(Key);
        var now = local.Select(Key).ToHashSet();
        return local.Count(file => !before.TryGetValue(Key(file), out var old) || old != file) + known.Count(file => !now.Contains(Key(file)));
    }

    private static bool HasCopy(string folder, WorkFile file) =>
        new FileInfo(Path.Combine(folder, file.Sha256)) is { Exists: true } info && info.Length == file.Size;

    private static void MoveCopy(string from, string to, WorkFile file)
    {
        string target = Path.Combine(to, file.Sha256);
        if (!File.Exists(target)) File.Copy(Path.Combine(from, file.Sha256), target);
    }

    private static void RemoveEmptyFolders(string root, string folder)
    {
        string stop = Path.GetFullPath(root);
        for (string? at = Path.GetFullPath(folder); at != null && at.Length > stop.Length && Directory.Exists(at) &&
             !Directory.EnumerateFileSystemEntries(at).Any(); at = Path.GetDirectoryName(at))
            Directory.Delete(at);
    }

    private static string Key(WorkFile file) => file.Path.ToUpperInvariant();

    private static List<WorkFile> Sorted(List<WorkFile> files)
    {
        files.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));
        return files;
    }

    private static string FullPath(SyncState link, string path) => Path.Combine(link.Folder, path.Replace('/', Path.DirectorySeparatorChar));

    // ── 적어 두기 ──

    private string StateFolder(string workId) => Path.Combine(stateRoot, workId);

    private void Save(SyncState state)
    {
        string folder = StateFolder(state.WorkId);
        Directory.CreateDirectory(folder);
        string file = Path.Combine(folder, "state.json");
        File.WriteAllBytes(file + ".tmp", JsonSerializer.SerializeToUtf8Bytes(state, ServerJson.Default.SyncState));
        File.Move(file + ".tmp", file, overwrite: true);
    }

    private static SyncState? Load(string file)
    {
        try
        {
            return File.Exists(file) && JsonSerializer.Deserialize(File.ReadAllBytes(file), ServerJson.Default.SyncState) is { Format: "ked-sync/1", WorkId.Length: > 0 } state
                ? state : null;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
