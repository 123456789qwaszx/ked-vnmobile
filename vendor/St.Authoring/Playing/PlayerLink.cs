using System.ComponentModel;
using System.Text.Encodings.Web;
using System.Text.Json;
using St.Authoring.Composing;
using St.Authoring.Scripts;

namespace St.Authoring.Playing;

/// <summary>이 툴이 켠 플레이어 — 아직 도는지 묻는다.</summary>
public interface IStartedPlayer
{
    bool HasExited { get; }
}

/// <summary>
/// 플레이어의 바깥 셋 — 잠금을 보는 것 · 자리를 읽는 것 · 프로세스를 켜는 것. 진짜는 <see cref="PlayerOutside"/>이고,
/// 시험은 가짜로 갈아 끼운다(진짜 플레이어를 켜지 않는다).
/// </summary>
public interface IPlayerOutside
{
    /// <summary>그 프로젝트의 플레이어가 켜져 있는가 — <c>&lt;프로젝트&gt;/player.lock</c>을 누가 쥐고 있는가.</summary>
    bool IsRunning(string project);

    /// <summary>플레이어 실행 파일의 자리. 모르면 null — <paramref name="why"/>에 까닭.</summary>
    string? FindPlayer(out string why);

    /// <summary>그 실행 파일을 인자와 함께 켠다. 켜지 못하면 던진다.</summary>
    IStartedPlayer Start(string executable, IReadOnlyList<string> arguments);
}

/// <summary>「재생」이 한 일.</summary>
public enum PlayOutcome
{
    /// <summary>이미 켜져 있다. 일반 재생일 때만 요청 파일을 쓴다.</summary>
    Requested,

    /// <summary>꺼져 있어 켰다.</summary>
    Started,

    /// <summary>방금 켠 플레이어가 아직 잠금을 쥐지 않았다 — 아무것도 하지 않았다.</summary>
    Starting,

    /// <summary>플레이어의 자리를 모른다.</summary>
    NoPlayer,

    /// <summary>요청 파일을 쓰지 못했거나 켜지 못했다.</summary>
    Failed,

    /// <summary>프로젝트 밖의 대본이다.</summary>
    NotInProject,

    /// <summary>틀 줄이 없다 — 줄 ID가 없는 줄이거나 대본이 비었다.</summary>
    NoTarget,
}

/// <param name="Message">화면의 상태 줄 · 명령줄에 그대로 보일 글.</param>
public sealed record PlayResult(PlayOutcome Outcome, string Message)
{
    /// <summary>플레이어가 그 자리로 간다 — 보냈거나 켰다.</summary>
    public bool Ok => Outcome is PlayOutcome.Requested or PlayOutcome.Started;
}

/// <summary>
/// <b>「재생」의 차례</b>(docs/PLAN.md §2.12 P-3 · 런타임 docs/PLAN_player.md §5.3 · §5.5) — 화면의 단추와 <c>st play</c>가 함께 부른다.
///
///   ① 고친 것은 이미 <c>game/</c>에 있다(이 툴은 고칠 때마다 쓴다)
///   ② 잠금(<c>&lt;프로젝트&gt;/player.lock</c>)을 본다
///   ③ 켜져 있으면 요청 파일(<c>&lt;프로젝트&gt;/player-request.json</c>)을 한 번에 바꿔 쓴다 — 플레이어는 고친 시각으로 알아챈다.
///      같은 줄을 다시 보려면 다시 쓴다
///   ④ 꺼져 있으면 자리(<c>%LOCALAPPDATA%\Ked\programs\player.txt</c>)를 읽어 <c>--project &lt;절대 경로&gt; --line &lt;줄 ID&gt;</c>로 켠다
///   ⑤ 자리를 모르면 알린다 — 조용히 넘기지 않는다
///
/// <b>켜지는 중</b>: 플레이어는 켜지고 조금 뒤에야 잠금을 쥔다. 그 사이에 또 켜면 둘째가 "이미 켜져 있다"만 띄우고 남고, 켤 때 이미
/// 있던 요청 파일은 플레이어가 따르지 않는다. 그래서 이 툴이 방금 켠 것이 아직 살아 있으면 아무것도 하지 않고 알린다.
///
/// 파일의 이름 · 자리 · 내용은 플레이어의 약속이다 — 여기서 바꾸지 않는다. 플레이어가 그 줄에 섰는지는 알 길이 없다(요청은
/// 한쪽으로만 간다) — 못 간 까닭은 플레이어의 화면과 <c>player.log</c>에 남는다.
/// </summary>
public sealed class PlayerLink
{
    /// <summary>켜져 있음의 표시 — 플레이어가 도는 동안 쥔다.</summary>
    public const string LockFileName = "player.lock";

    /// <summary>플레이어에게 보내는 요청.</summary>
    public const string RequestFileName = "player-request.json";

    public const string NotInProjectMessage = "프로젝트(ked-project.json이 있는 폴더) 안의 대본에서만 재생한다";

    private const string LineKey = "line";
    private const string StoryKey = "story";

    private static readonly JsonSerializerOptions Json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly IPlayerOutside _outside;

    // 이 툴이 마지막으로 켠 플레이어와 그 프로젝트 — 켜지는 중인지 안다.
    private IStartedPlayer? _started;
    private string? _startedProject;

    public PlayerLink(IPlayerOutside outside)
    {
        ArgumentNullException.ThrowIfNull(outside);
        _outside = outside;
    }

    /// <summary>그 줄을 튼다. <paramref name="folder"/>는 연 대본(프로젝트 안의 어디든), 줄 ID는 대본의 <c>#line:</c> 값 그대로(<c>line:</c>까지).</summary>
    public PlayResult PlayLine(string folder, string lineId)
    {
        ArgumentNullException.ThrowIfNull(lineId);
        return Play(folder, LineKey, lineId, lineId);
    }

    /// <summary>그 이야기(<c>game/story/&lt;이야기&gt;</c>)의 첫 챕터를 처음부터 튼다 — 틀 줄이 없을 때.</summary>
    public PlayResult PlayStory(string folder, string story)
    {
        ArgumentNullException.ThrowIfNull(story);
        return Play(folder, StoryKey, story, $"이야기 {story}의 처음");
    }

    /// <summary>연결할 Player만 준비한다. 구버전에서도 일반 회차를 시작하거나 요청 파일을 쓰지 않는다.</summary>
    public PlayResult PreparePreview(string folder) => Play(folder, null, "", "");

    private PlayResult Play(string folder, string? key, string value, string where)
    {
        ArgumentNullException.ThrowIfNull(folder);

        if (ProjectFolder.Find(folder) is not { } project)
        {
            return new PlayResult(PlayOutcome.NotInProject, NotInProjectMessage);
        }

        if (_outside.IsRunning(project))
        {
            if (key is null)
            {
                return new PlayResult(PlayOutcome.Requested, "실행 중인 Player에 연결합니다");
            }

            try
            {
                AtomicFile.WriteAllText(
                    Path.Combine(project, RequestFileName),
                    JsonSerializer.Serialize(new Dictionary<string, string> { [key] = value }, Json) + "\n");
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return new PlayResult(PlayOutcome.Failed, $"플레이어에 보내지 못했다 — {exception.Message}");
            }

            return new PlayResult(PlayOutcome.Requested, $"플레이어에 보냈다 — {where}");
        }

        if (_started is { HasExited: false } && _startedProject == project)
        {
            return new PlayResult(
                PlayOutcome.Starting,
                "플레이어가 켜지는 중이다 — 잠시 뒤에 다시 누른다(계속 이러면 플레이어 창의 알림을 본다)");
        }

        if (_outside.FindPlayer(out string why) is not { } executable)
        {
            return new PlayResult(
                PlayOutcome.NoPlayer,
                $"플레이어를 찾지 못했다 — 플레이어(KedPlayer.exe)를 한 번 켜면 자리를 안다({why})");
        }

        try
        {
            _started = _outside.Start(executable, key is null
                ? ["--project", project] : ["--project", project, "--" + key, value]);
            _startedProject = project;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception)
        {
            return new PlayResult(PlayOutcome.Failed, $"플레이어를 켜지 못했다 — {executable}: {exception.Message}");
        }

        if (key is null)
        {
            return new PlayResult(PlayOutcome.Started, "Player를 시작합니다");
        }

        return new PlayResult(PlayOutcome.Started, key == LineKey ? $"플레이어를 켰다 — {value}에서 시작한다" : $"플레이어를 켰다 — {where}부터 튼다");
    }
}
