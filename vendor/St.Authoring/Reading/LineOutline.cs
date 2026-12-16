using Ked.Presentation.Core;
using St.Authoring.Editing;

namespace St.Authoring.Reading;

/// <summary>
/// 커맨드의 인자 칸 하나 — 화면에 보이는 이름과 값, 고칠 때 쓸 명세.
/// 적지 않아 생략값으로 가는 칸은 <see cref="Written"/>이 거짓이고 <see cref="Value"/>가 생략값이다(생략값도 없으면 빈 글).
/// </summary>
public sealed record OutlineArg(string Name, string Label, string Value, bool Written, CommandArgSpec Spec)
{
    public ArgKind Kind => Spec.Kind;
}

/// <summary>스텝에 보이는 커맨드 하나. 주소로 고친다(K4-2).</summary>
/// <param name="Source">원문의 줄 번호(1부터) — 그 앞에서 슬롯에 누가 섰는가를 셀 때 쓴다(<see cref="SlotCast"/>).</param>
/// <param name="Mark">줄 끝의 접힘 표시(docs/PLAN.md §2.9) — 접기 · 꺼내기가 무엇을 적을지 가른다(<see cref="LineOutline.FoldTo"/>).</param>
public sealed record OutlineCommand(
    CommandAddress Address,
    string Name,
    string Summary,
    CommandKind Kind,
    float Delay,
    float? Duration,
    IReadOnlyList<OutlineArg> Args,
    int Source,
    FoldMark Mark = FoldMark.None);

/// <summary>줄의 스텝 하나 — 앵커 · 대사 조각 · 간격 · 고른 종류의 커맨드.</summary>
/// <param name="Gap">간격(초). 적지 않았으면 null.</param>
/// <param name="Others">고른 종류가 아니어서 보이지 않는 커맨드의 수 — 종류마다. <c>pause</c>는 세지 않는다(지연으로 보인다).</param>
/// <param name="Unknown">명세 표에 없어 종류를 모르는 커맨드의 이름.</param>
/// <param name="Folded">접어 둔 커맨드(docs/PLAN.md §2.9 N3) — 접힘을 켜고 지었을 때만 든다. 스텝마다 펴서 본다.</param>
public sealed record OutlineStep(
    string Anchor,
    LineAnchorKind Kind,
    string Text,
    float? Gap,
    IReadOnlyList<OutlineCommand> Commands,
    IReadOnlyDictionary<CommandKind, int> Others,
    IReadOnlyList<string> Unknown,
    IReadOnlyList<OutlineCommand> Folded);

/// <summary>
/// 줄 하나를 화면에 펴 보일 꼴 — 스텝의 목록에 종류 필터를 건 것(docs/PLAN.md §4.5).
/// 앵커는 커맨드가 없어도 모두 든다(거기에 더할 수 있다). <c>pause</c>는 줄로 보이지 않고 뒤 커맨드의 지연으로 보인다 —
/// 연출가는 그 낱말을 보지 않는다.
/// </summary>
public sealed class LineOutline
{
    private LineOutline(LineRead line, bool editable, string readOnlyReason, IReadOnlyList<OutlineStep> steps)
    {
        Line = line;
        Editable = editable;
        ReadOnlyReason = readOnlyReason;
        Steps = steps;
    }

    public LineRead Line { get; }

    public bool Editable { get; }

    /// <summary>고칠 수 없는 까닭. 고칠 수 있으면 빈 글.</summary>
    public string ReadOnlyReason { get; }

    public IReadOnlyList<OutlineStep> Steps { get; }

    /// <summary>보이는 커맨드의 수.</summary>
    public int ShownCommands => Steps.Sum(s => s.Commands.Count);

    /// <summary>
    /// 줄을 펴 보일 꼴로 — 고른 종류만 <see cref="OutlineStep.Commands"/>에 들고 나머지는 수로 센다.
    /// <paramref name="folding"/>이면 접힘을 따른다(docs/PLAN.md §2.9 N3): 세우기는 종류 필터를 타지 않고 표시가 없으면 접히며 <c>open</c>이면 보이고,
    /// 다른 종류는 <c>fold</c>면 접힌다 — 접힌 것은 <see cref="OutlineStep.Folded"/>에 든다. 아니면(명령줄 · 카드 읽기) 표시를 보지 않는다.
    /// </summary>
    public static LineOutline Build(string text, LineRead line, IReadOnlySet<CommandKind> kinds, bool folding = false)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(kinds);

        bool editable = LineEditor.IsEditable(line, out string reason);
        List<string> anchors = LineEditor.Anchors(text, line).Concat(line.Steps.Select(s => s.Name)).Distinct().ToList();
        int start = anchors.IndexOf(LineBeatSchedule.StartBeat);
        IReadOnlyDictionary<int, FoldMark> marks = LineEditor.FoldMarks(text, line);
        List<OutlineStep> steps = [];

        for (int i = 0; i < anchors.Count; i++)
        {
            string anchor = anchors[i];
            LineReadStep? step = line.Step(anchor);

            // 커맨드가 없는 표지는 줄 읽기의 스텝에 없다 — 갈래는 start의 앞인가 뒤인가로 가른다.
            LineAnchorKind kind = step?.Kind
                ?? (anchor == LineBeatSchedule.StartBeat ? LineAnchorKind.Start
                    : anchor == LineBeatSchedule.EndBeat ? LineAnchorKind.End
                    : i < start ? LineAnchorKind.Pre : LineAnchorKind.Text);

            List<OutlineCommand> commands = [];
            List<OutlineCommand> folded = [];
            Dictionary<CommandKind, int> others = [];
            List<string> unknown = [];

            foreach (LineReadCommand command in step?.Commands ?? [])
            {
                if (command.Spec is null || CommandAddress.Of(line, command) is not { } address)
                {
                    unknown.Add(command.Name);
                    continue;
                }

                if (command.Spec.Kind == CommandKind.Time)
                {
                    continue;
                }

                CommandKind commandKind = command.Spec.Kind;
                FoldMark mark = marks.GetValueOrDefault(command.Line);

                if (!kinds.Contains(commandKind) && !(folding && commandKind == CommandKind.Setup))
                {
                    others[commandKind] = others.GetValueOrDefault(commandKind) + 1;
                    continue;
                }

                OutlineCommand shown = new(
                    address, command.Name, command.Spec.Summary, commandKind, command.Delay, command.Duration,
                    command.Bound
                        .Select(b => new OutlineArg(b.Spec.Name, b.Spec.Label, b.Value ?? string.Empty, b.Token is not null, b.Spec))
                        .ToList(),
                    command.Line,
                    mark);

                (folding && IsFolded(commandKind, mark) ? folded : commands).Add(shown);
            }

            steps.Add(new OutlineStep(
                anchor, kind, step?.Text ?? string.Empty, step is { HasGap: true } ? step.Gap : null, commands, others, unknown, folded));
        }

        return new LineOutline(line, editable, reason, steps);
    }

    /// <summary>
    /// 편 스텝의 꼴 — <paramref name="expanded"/>가 참인 스텝은 접어 둔 것도 <see cref="OutlineStep.Commands"/>에 원문의 차례로 섞는다
    /// (<see cref="OutlineStep.Folded"/>는 그대로 남아 어느 것이 접힌 것인지 말한다). 펴는 것은 화면의 상태다 — 대본에 쓰지 않는다(§2.9 N4).
    /// </summary>
    public LineOutline Expand(Func<string, bool> expanded)
    {
        ArgumentNullException.ThrowIfNull(expanded);

        List<OutlineStep> steps =
        [
            .. Steps.Select(s => s.Folded.Count > 0 && expanded(s.Anchor)
                ? s with { Commands = [.. s.Commands.Concat(s.Folded).OrderBy(c => c.Source)] }
                : s),
        ];

        return new LineOutline(Line, Editable, ReadOnlyReason, steps);
    }

    /// <summary>접혔는가(§2.9 N3) — 세우기는 <c>open</c>이 아니면, 다른 종류는 <c>fold</c>면.</summary>
    public static bool IsFolded(CommandKind kind, FoldMark mark)
        => kind == CommandKind.Setup ? mark != FoldMark.Open : mark == FoldMark.Fold;

    /// <summary>
    /// 접거나(<paramref name="fold"/>) 꺼낼 때 적을 표시 — 기본으로 돌아가는 쪽은 표시를 걷는다:
    /// 세우기를 접으면 표시 없음 · 꺼내면 <c>open</c>, 다른 종류를 접으면 <c>fold</c> · 꺼내면 표시 없음.
    /// </summary>
    public static FoldMark FoldTo(CommandKind kind, bool fold)
        => kind == CommandKind.Setup ? (fold ? FoldMark.None : FoldMark.Open) : (fold ? FoldMark.Fold : FoldMark.None);
}
