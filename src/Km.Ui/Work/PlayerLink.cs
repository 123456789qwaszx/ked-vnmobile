using System.Diagnostics;
using System.Globalization;
using Km.Ui.Handoff;

namespace Km.Ui.Work;

/// <summary>Player에 청하는 것. 줄부터 재생만 이어하기 저장을 바꾼다.</summary>
public enum PlayKind
{
    /// <summary>이 줄부터 일반 재생. Player의 이어하기 저장이 이 자리로 바뀐다.</summary>
    FromLine,
    /// <summary>저장하지 않고 이 줄을 미리 본다.</summary>
    Preview,
    /// <summary>저장하지 않고 이 줄의 이 시각에 멈춘다.</summary>
    AtTime,
    /// <summary>작품만 넘기고 Player를 연다. 이어하기는 그대로다.</summary>
    Open,
}

public sealed record PlayerAsk(PlayKind Kind, string? LineId, long? AtUs = null);

public enum PlayerState
{
    /// <summary>Player가 받았고, 답이 지금 보낸 요청의 것이다.</summary>
    Applied,
    /// <summary>받았지만 일부만 반영했다.</summary>
    Partial,
    /// <summary>화면을 나눠 옆에 보냈다. 답은 받지 않는다.</summary>
    Shown,
    /// <summary>Player가 못 한다고 답했다.</summary>
    Refused,
    /// <summary>Player가 답 없이 닫혔다. 반영됐는지 모른다.</summary>
    NoReply,
    /// <summary>받는 앱이 이 기기에 없다.</summary>
    NoApp,
    /// <summary>이 기기에는 넘기는 길이 없다(PC 창).</summary>
    NoSender,
    /// <summary>넘기기 전에 멈췄다 — 저장이나 합치기, 묶기가 안 됐다.</summary>
    Failed,
    /// <summary>앞서 보낸 요청의 답이 늦게 왔다. 버린다.</summary>
    Stale,
    /// <summary>앞의 요청이 아직 돌아오지 않았다.</summary>
    Busy,
}

public sealed record PlayerResult(PlayerState State, string Text, HandoffRequest? Request = null, HandoffReply? Reply = null, long PackMs = 0, long RoundMs = 0)
{
    public bool Ok => State is PlayerState.Applied or PlayerState.Shown;
    /// <summary>같은 요청을 다시 보내 볼 만한가. 실패를 일반 재생으로 바꿔 보내지는 않는다.</summary>
    public bool CanRetry => State is PlayerState.Refused or PlayerState.NoReply or PlayerState.Failed or PlayerState.Partial;
}

/// <summary>
/// 프로젝트 하나를 Player 앱에 넘긴다. 화면을 모른다.
/// 차례: 고치던 것을 저장하고 합친다 → Player가 읽는 것을 묶는다(바뀐 것이 없으면 앞의 묶음을 그대로 쓴다) → 넘긴다 → 답을 요청과 견준다.
/// 약속은 docs/prep/P4-player-handoff.md에 있다.
/// </summary>
public sealed class PlayerLink(ProjectEntry project)
{
    int _latest;
    bool _waiting;
    string? _packed;

    /// <summary>받는 앱을 따로 적어 두었으면 그 이름. 아니면 null — Player에 먼저 넘기고, 깔려 있지 않으면 받는 쪽 흉내에 넘긴다.</summary>
    public static string? ChosenTarget => string.IsNullOrWhiteSpace(AppState.Data.PlayerPackage) ? null : AppState.Data.PlayerPackage!.Trim();

    public static IReadOnlyList<string> Targets => ChosenTarget is { } chosen ? [chosen] : [Handoff.Handoff.PlayerTarget, Handoff.Handoff.StubTarget];

    public static string TargetText => ChosenTarget ?? $"{Handoff.Handoff.PlayerTarget} (없으면 받는 쪽 흉내)";

    static string Who(string target) => target == Handoff.Handoff.StubTarget ? "받는 쪽 흉내" : "Player";

    public static void SetTarget(string? package)
    {
        AppState.Data.PlayerPackage = string.IsNullOrWhiteSpace(package) ? null : package.Trim();
        AppState.Save();
    }

    public static bool SplitScreen => Handoff.Handoff.Sender?.SplitScreen == true;

    string Zip => Path.Combine(Path.GetTempPath(), "handoff", project.Id + ".zip");

    public static string FullLineId(string lineId) => lineId.StartsWith("line:", StringComparison.Ordinal) ? lineId : "line:" + lineId;

    public HandoffRequest Request(StorySession story, PlayerAsk ask, string? pack)
    {
        var request = new HandoffRequest { Project = project.Id, Story = story.Story.Name, Revision = ++AppState.Data.PlayerRevision, Pack = pack };
        var line = ask.LineId is null ? null : FullLineId(ask.LineId);
        switch (ask.Kind)
        {
            case PlayKind.FromLine: request.Line = line; break;
            case PlayKind.Preview: request.PreviewLine = line; break;
            case PlayKind.AtTime: request.PreviewLine = line; request.AtUs = ask.AtUs ?? 0; break;
        }
        return request;
    }

    public async Task<PlayerResult> SendAsync(StorySession story, PlayerAsk ask, bool adjacent)
    {
        if (_waiting) return new PlayerResult(PlayerState.Busy, "앞서 보낸 것이 아직 돌아오지 않았다.");
        _waiting = true;
        try
        {
            // 고치던 것이 Player가 읽는 자리까지 가 있어야 한다.
            await story.SettleAsync();
            if (story.Dirty)
            {
                var problem = await story.MergeAsync();
                if (story.Dirty || problem is not null) return new PlayerResult(PlayerState.Failed, "고친 것을 합치지 못해 넘기지 않았다. " + problem);
            }

            var watch = Stopwatch.StartNew();
            string signature;
            try
            {
                signature = await Task.Run(() =>
                {
                    var now = Handoff.Handoff.Signature(project.Folder);
                    if (now != _packed || !File.Exists(Zip)) Handoff.Handoff.Pack(project.Folder, Zip);
                    return now;
                });
                _packed = signature;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                return new PlayerResult(PlayerState.Failed, "작품을 묶지 못했다. " + e.Message);
            }
            var packMs = watch.ElapsedMilliseconds;

            var request = Request(story, ask, signature);
            AppState.Save();
            _latest = request.Revision;
            if (Handoff.Handoff.Sender is not { } sender)
                return new PlayerResult(PlayerState.NoSender, "이 기기에서는 Player로 넘길 수 없다. 폰이나 태블릿에서 한다.", request, null, packMs);

            watch.Restart();
            var target = "";
            HandoffOutcome? outcome = null;
            foreach (var candidate in Targets)
            {
                target = candidate;
                outcome = await sender.SendAsync(candidate, Zip, request, adjacent);
                if (!outcome.NoTarget) break;
            }
            var round = watch.ElapsedMilliseconds;
            if (outcome is null || !outcome.Sent)
                return outcome is null or { NoTarget: true }
                    ? new PlayerResult(PlayerState.NoApp, $"받는 앱이 없다: {string.Join(" · ", Targets)}. Player를 깔거나 받는 앱의 이름을 바꾼다.", request, null, packMs, round)
                    : new PlayerResult(PlayerState.Failed, outcome.Problem ?? "넘기지 못했다.", request, null, packMs, round);
            var who = Who(target);
            if (adjacent) return new PlayerResult(PlayerState.Shown, $"옆의 {who}에 보냈다 · " + What(request), request, null, packMs, round);
            if (outcome.Reply is not { } reply)
                return new PlayerResult(PlayerState.NoReply, $"{who}가 답 없이 닫혔다. 반영됐는지 알 수 없다.", request, null, packMs, round);
            return Judge(request, reply, _latest, who) with { PackMs = packMs, RoundMs = round };
        }
        finally
        {
            _waiting = false;
        }
    }

    /// <summary>답을 요청과 견준다. 늦게 온 옛 답, 판이 다른 답, 못 한다는 답, 일부만 한 답을 가른다.</summary>
    public static PlayerResult Judge(HandoffRequest request, HandoffReply reply, int latest, string who = "Player")
    {
        if (request.Revision != latest || !Handoff.Handoff.Matches(request, reply))
            return new PlayerResult(PlayerState.Stale, "앞서 보낸 요청의 답이 늦게 왔다. 버렸다.", request, reply);
        if (reply.V != request.V)
            return new PlayerResult(PlayerState.Refused, $"Player의 판이 다르다(편집 앱 v{request.V} · Player v{reply.V}). Player를 새로 깐다.", request, reply);
        if (reply.Type == "error")
            return new PlayerResult(PlayerState.Refused, "Player가 받지 못했다. " + (reply.Error ?? "까닭을 적지 않았다."), request, reply);
        if (reply.Type != "applied")
            return new PlayerResult(PlayerState.Refused, $"Player의 답을 읽지 못했다(「{reply.Type}」).", request, reply);
        return reply.Partial
            ? new PlayerResult(PlayerState.Partial, $"{who}가 일부만 반영했다. " + (reply.Error ?? "그 줄을 찾지 못했을 수 있다."), request, reply)
            : new PlayerResult(PlayerState.Applied, $"{who}가 받았다 · " + What(request), request, reply);
    }

    static string What(HandoffRequest request) =>
        request.AtUs is { } at ? $"{(at / 1_000_000.0).ToString("0.00", CultureInfo.InvariantCulture)}초에 멈춤"
        : request.PreviewLine is not null ? "미리 보기"
        : request.Line is not null ? "그 줄부터 재생"
        : "열기";
}
