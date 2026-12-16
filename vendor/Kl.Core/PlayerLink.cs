using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Kl.Core;

/// <summary>「재생」이 한 일.</summary>
public enum PlayOutcome
{
    /// <summary>켜져 있어 요청 파일을 썼다.</summary>
    Requested,

    /// <summary>꺼져 있어 켰다.</summary>
    Started,

    /// <summary>방금 켠 플레이어가 아직 잠금을 쥐지 않았다 — 아무것도 하지 않았다.</summary>
    Starting,

    /// <summary>플레이어가 깔려 있지 않고 자리도 모른다.</summary>
    NoPlayer,

    /// <summary>요청 파일을 쓰지 못했거나 켜지 못했다.</summary>
    Failed,
}

/// <param name="Message">알림 줄에 그대로 보일 글.</param>
public sealed record PlayResult(PlayOutcome Outcome, string Message)
{
    /// <summary>플레이어가 그 이야기로 간다 — 보냈거나 켰다.</summary>
    public bool Ok => Outcome is PlayOutcome.Requested or PlayOutcome.Started;
}

/// <summary>
/// <b>「재생」의 차례</b>(docs/SPEC.md §8.4 · 런타임 docs/PLAN_player.md §5.3 · §5.5) — 프로젝트의 이야기를 플레이어에서 처음부터 튼다.
///
///   ① 잠금(<c>&lt;프로젝트&gt;/player.lock</c>)을 본다 — 플레이어가 도는 동안 쥐고 있다
///   ② 켜져 있으면 요청 파일(<c>&lt;프로젝트&gt;/player-request.json</c>)을 한 번에 바꿔 쓴다 — 플레이어는 고친 시각으로 알아챈다
///   ③ 꺼져 있으면 <c>--project &lt;절대 경로&gt; --story &lt;이야기&gt;</c>로 켠다
///   ④ 플레이어가 없으면 알린다 — 조용히 넘기지 않는다
///
/// <b>켜지는 중</b>: 플레이어는 켜지고 조금 뒤에야 잠금을 쥔다. 그 사이에 또 켜면 둘째가 "이미 켜져 있다"만 띄우고 남고, 켤 때 이미
/// 있던 요청 파일은 플레이어가 따르지 않는다. 그래서 방금 켠 것이 아직 살아 있으면 아무것도 하지 않고 알린다.
///
/// <b>이 차례는 세 곳에 따로 있다</b> — ked-story-tools(<c>St.Authoring/Playing/PlayerLink</c>) · ked-story-director
/// (<c>Vn.Authoring/Playing/PlayerLink</c>) · 여기. 저장소가 달라 코드를 나누지 못한다. 플레이어의 약속(파일의 이름 · 자리 · 내용)이
/// 바뀌면 셋을 함께 고친다. 런처는 줄을 모른다 — 이야기의 처음부터 튼다(<c>story</c>).
/// </summary>
public sealed class PlayerLink(IProcessStarter starter)
{
    /// <summary>켜져 있음의 표시 — 플레이어가 도는 동안 쥔다.</summary>
    public const string LockFileName = "player.lock";

    /// <summary>플레이어에게 보내는 요청.</summary>
    public const string RequestFileName = "player-request.json";

    private const string TempSuffix = ".tmp";

    private static readonly JsonSerializerOptions Json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    // 마지막으로 켠 플레이어와 그 프로젝트 — 켜지는 중인지 안다.
    private readonly Dictionary<string, (IStartedProcess Process, string Exe)> _started = new(StringComparer.OrdinalIgnoreCase);

    private bool Starting(string project)
    {
        if (!_started.TryGetValue(project, out var entry)) return false;
        if (!entry.Process.HasExited) return true;
        _started.Remove(project);
        return false;
    }

    internal bool Busy(string project) => IsRunning(project) || Starting(Path.GetFullPath(project));

    /// <summary>
    /// 그 프로젝트의 플레이어가 켜져 있는가 — 잠금 파일을 누가 쥐고 있는가. 있는 파일을 쓰기로 열어 보고 곧바로 닫는다:
    /// 열리지 않으면 켜져 있다. 파일이 남아 있는 것만으로는 켜져 있는 것이 아니다. 파일을 만들지 않는다.
    /// </summary>
    public static bool IsRunning(string project)
    {
        string path = Path.Combine(project, LockFileName);

        if (!File.Exists(path))
        {
            return false;
        }

        try
        {
            using FileStream probe = new(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
            return false;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    /// <summary>그 이야기(<c>game/story/&lt;이야기&gt;</c>)의 첫 챕터를 처음부터 튼다.</summary>
    /// <param name="executable">플레이어의 실행 파일 — 모르면 <c>null</c>(켜져 있으면 그래도 보낸다).</param>
    public PlayResult PlayStory(string project, string story, string? executable, bool pinned = false)
    {
        project = Path.GetFullPath(project);

        if (IsRunning(project))
        {
            if (pinned && (!Starting(project) || !string.Equals(_started[project].Exe, executable, StringComparison.OrdinalIgnoreCase)))
                return new PlayResult(PlayOutcome.Failed, "실행 중인 Player를 확인할 수 없습니다. 닫은 뒤 다시 재생하세요.");
            try
            {
                string path = Path.Combine(project, RequestFileName);
                string temp = path + TempSuffix;
                File.WriteAllText(temp, JsonSerializer.Serialize(new Dictionary<string, string> { ["story"] = story }, Json) + "\n", Utf8);
                File.Move(temp, path, overwrite: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return new PlayResult(PlayOutcome.Failed, $"플레이어에 보내지 못했다 — {exception.Message}");
            }

            return new PlayResult(PlayOutcome.Requested, $"플레이어에 보냈다 — {story}의 처음부터 튼다");
        }

        if (Starting(project))
        {
            return new PlayResult(
                PlayOutcome.Starting,
                "플레이어가 켜지는 중이다 — 잠시 뒤에 다시 누른다(계속 이러면 플레이어 창의 알림을 본다)");
        }

        if (executable is null)
        {
            return new PlayResult(PlayOutcome.NoPlayer, "플레이어가 설치되지 않았습니다. 도구 관리에서 Player를 설치하세요.");
        }

        StartResult started = starter.Start(
            executable,
            Path.GetDirectoryName(executable) ?? string.Empty,
            ["--project", project, "--story", story]);

        if (started.Problem is { } problem)
        {
            return new PlayResult(PlayOutcome.Failed, $"플레이어를 켜지 못했다 — {problem}");
        }

        if (started.Process != null) _started[project] = (started.Process, executable);
        return new PlayResult(PlayOutcome.Started, $"플레이어를 켰다 — {story}의 처음부터 튼다");
    }
}
