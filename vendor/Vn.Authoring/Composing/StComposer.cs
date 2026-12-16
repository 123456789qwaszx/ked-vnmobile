using System.ComponentModel;
using System.Text.Json;
using Vn.Authoring.Serialization;
using Vn.Authoring.Strings;

namespace Vn.Authoring.Composing;

/// <summary><c>st</c>를 한 번 돌린 결과 — 종료 코드와 두 출력. 제한 시간을 넘겨 끊었으면 <see cref="TimedOut"/>.</summary>
public sealed record StRun(int ExitCode, string Output, string Error, bool TimedOut = false);

/// <summary>
/// Story Tools의 명령줄(<c>st</c>)의 바깥 둘 — 자리를 읽는 것 · 프로세스를 돌리는 것. 진짜는 <see cref="StOutside"/>이고,
/// 시험은 가짜로 갈아 끼운다(진짜 <c>st</c>를 켜지 않는다).
/// </summary>
public interface IStOutside
{
    /// <summary><c>st</c> 실행 파일의 자리. 모르면 null — <paramref name="why"/>에 까닭.</summary>
    string? FindSt(out string why);

    /// <summary>그 실행 파일을 인자와 함께 돌리고 끝날 때까지 기다린다(<paramref name="limit"/>까지). 켜지 못하면 던진다.</summary>
    StRun Run(string executable, IReadOnlyList<string> arguments, TimeSpan limit);
}

/// <summary>합치기를 부른 결과.</summary>
public enum ComposeCallOutcome
{
    /// <summary>합쳤다 — 게임 Yarn이 지금의 대사 · 연출과 같다.</summary>
    Composed,

    /// <summary>합쳤지만 멈춘 게임 Yarn이 있다 — 손으로 고친 파일이라 덮지 않았다(Story Tools에서 정한다).</summary>
    Held,

    /// <summary>합치기가 거절했다 — 아무것도 쓰지 않았다.</summary>
    Refused,

    /// <summary><c>st</c>의 자리를 모른다.</summary>
    NoSt,

    /// <summary>켜지 못했거나 알 수 없는 꼴로 끝났다.</summary>
    Failed,

    /// <summary>제한 시간을 넘겨 끊었다.</summary>
    TimedOut
}

/// <param name="Message">검증 보고 · 상태줄에 그대로 보일 글.</param>
public sealed record ComposeCall(ComposeCallOutcome Outcome, string Message)
{
    /// <summary>게임 Yarn이 지금의 대사를 담고 있다.</summary>
    public bool Ok => Outcome == ComposeCallOutcome.Composed;
}

/// <summary>
/// <b>저장한 뒤 합치기를 부른다</b>(2026-12-10 · 런타임 docs/PLAN_player.md D8 · §6 · §7.4의 5). 연출 층이 있는 이야기는 게임 Yarn의
/// 주인이 합치기(ked-story-tools)라, 이 툴은 대사 Yarn을 게임 폴더로 보내지 않는다(<see cref="Vn.Authoring.Chapters.ExportDelivery"/>). 대신 저장할 때마다
/// <c>st compose &lt;연출 층 폴더&gt; --json --utf8</c>을 불러, Story Tools를 켜 두지 않아도 고친 대사가 플레이어에 나오게 한다.
///
///   <c>st</c>의 자리는 PC의 한 곳(<c>%LOCALAPPDATA%\Ked\programs\st.txt</c>)에서 읽는다 — Story Tools가 켜질 때 적는다. 모르면 <b>알린다</b> —
///   옛 대사를 조용히 틀지 않는다.
///   덮어쓰기(<c>--force</c>)는 주지 않는다 — 손으로 고친 게임 Yarn을 덮을지는 Story Tools에서 사람이 정한다.
///   읽는 것은 종료 코드와 JSON의 <c>errors</c> · <c>files[].change</c>(<c>written</c> · <c>held</c>)뿐이다(그쪽 <c>docs/CLI.md</c>가 약속한다).
///   제한 시간(<see cref="Limit"/>)을 넘기면 끊고 알린다 — 저장이 그 자리에서 기다리기 때문이다.
/// </summary>
public sealed class StComposer
{
    /// <summary>합치기를 기다리는 시간 — 견본(장면 4 · 92줄)은 0.13초였다(2026-12-10).</summary>
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(15);

    private const string GameLayer = "게임";   // st compose --json의 files[].layer — 게임 Yarn
    private const string Written = "written";
    private const string HeldChange = "held";

    private readonly IStOutside _outside;

    public StComposer(IStOutside outside)
    {
        ArgumentNullException.ThrowIfNull(outside);
        _outside = outside;
    }

    /// <summary>그 이야기의 연출 층을 대사 층과 합쳐 게임 폴더에 쓴다 — 던지지 않고 결과로 답한다.</summary>
    public ComposeCall Compose(KedStory story)
    {
        ArgumentNullException.ThrowIfNull(story);

        if (_outside.FindSt(out string why) is not { } executable)
        {
            return new ComposeCall(ComposeCallOutcome.NoSt, string.Format(Msg.Compose_NoSt, why));
        }

        StRun run;

        try
        {
            run = _outside.Run(executable, ["compose", story.StagingFolder, "--json", "--utf8"], Limit);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception)
        {
            return new ComposeCall(ComposeCallOutcome.Failed, string.Format(Msg.Compose_CouldNotRun, executable, exception.Message));
        }

        if (run.TimedOut)
        {
            return new ComposeCall(ComposeCallOutcome.TimedOut, string.Format(Msg.Compose_TimedOut, (int)Limit.TotalSeconds));
        }

        if (Report.Read(run.Output) is not { } report)
        {
            // JSON이 없다 — 쓰는 법이 틀렸거나(옛 st) 시작도 못 했다. 표준 오류의 첫 줄이 까닭이다.
            string reason = FirstLine(run.Error) ?? FirstLine(run.Output) ?? string.Format(Msg.Compose_ExitCode, run.ExitCode);
            return new ComposeCall(ComposeCallOutcome.Failed, string.Format(Msg.Compose_Refused, reason));
        }

        if (report.Errors.Count > 0)
        {
            return new ComposeCall(ComposeCallOutcome.Refused, string.Format(Msg.Compose_Refused, string.Join(" · ", report.Errors)));
        }

        if (report.Held.Count > 0)
        {
            return new ComposeCall(ComposeCallOutcome.Held, string.Format(Msg.Compose_Held, string.Join(" · ", report.Held)));
        }

        if (run.ExitCode != 0)
        {
            return new ComposeCall(ComposeCallOutcome.Failed, string.Format(Msg.Compose_Refused, FirstLine(run.Error) ?? string.Format(Msg.Compose_ExitCode, run.ExitCode)));
        }

        return new ComposeCall(
            ComposeCallOutcome.Composed,
            report.GameWritten == 0 ? Msg.Compose_NothingChanged : string.Format(Msg.Compose_Composed, report.GameWritten));
    }

    private static string? FirstLine(string text) =>
        text.Split('\n').Select(line => line.Trim()).FirstOrDefault(line => line.Length > 0);

    /// <summary><c>st compose --json</c>의 출력에서 이 툴이 읽는 것.</summary>
    private sealed record Report(IReadOnlyList<string> Errors, IReadOnlyList<string> Held, int GameWritten)
    {
        public static Report? Read(string output)
        {
            try
            {
                using JsonDocument json = JsonDocument.Parse(output);
                JsonElement root = json.RootElement;

                if (root.ValueKind != JsonValueKind.Object)
                {
                    return null;
                }

                List<string> errors = root.TryGetProperty("errors", out JsonElement errorList) && errorList.ValueKind == JsonValueKind.Array
                    ? [.. errorList.EnumerateArray().Select(error => error.ToString())]
                    : [];

                var held = new List<string>();
                int written = 0;

                if (root.TryGetProperty("files", out JsonElement files) && files.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement file in files.EnumerateArray().Where(file => file.ValueKind == JsonValueKind.Object))
                    {
                        string change = Text(file, "change");
                        string name = Text(file, "name");

                        if (change == HeldChange)
                        {
                            string reason = Text(file, "reason");
                            held.Add(reason.Length == 0 ? name : $"{name} — {reason}");
                        }
                        else if (change == Written && Text(file, "layer") == GameLayer)
                        {
                            written++;
                        }
                    }
                }

                return new Report(errors, held, written);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private static string Text(JsonElement item, string name) =>
            item.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : string.Empty;
    }
}
