using Vn.Authoring.Flow;
using Vn.Authoring.Model;
using Vn.Authoring.Script;
using Vn.Authoring.Strings;

namespace Vn.Authoring.Editing;

/// <summary>
/// ScenarioOnly 붙여넣기 한 번의 결과 (X12a). 적용 여부와 이유가 전부 담긴다 —
/// 적용하지 않았다면 왜인지(충돌·삭제 확인 대기), 적용했다면 무엇이 어떻게 이어졌는지.
/// </summary>
public sealed record ScenarioPasteOutcome(
    ScenarioParseResult Parsed,
    ScriptSyncPlan? Plan,
    bool Applied,
    bool NeedsDeleteConfirmation,
    IReadOnlyList<string> Problems)
{
    public string Summary()
    {
        if (Plan is null)
        {
            return Msg.Edit_ThereAreNoDialogueLines;
        }

        if (!Applied)
        {
            return NeedsDeleteConfirmation
                ? Plural.Format(Msg.Edit_ThereAreDeletedLinesSo, Plan.Count(ScriptSyncKind.Deleted), Plan.Summary())
                : string.Format(Msg.Edit_NotAppliedBecauseConfirmationIs, Plan.Summary());
        }

        return Plan.Summary();
    }
}

/// <summary>
/// 대본을 바꾸는 편집 명령.
///
/// <b>화자와 대사를 바꾸는 코드는 이 파일 안에만 있다.</b> DialogueNode를 지나는 경로는
/// 없다. 그래야 "한 줄을 고쳤을 때 권위 있는 데이터가 하나만 바뀐다"가 코드 구조로
/// 보장된다.
/// </summary>
public sealed partial class ProjectEditor
{

    /// <summary>
    /// ScenarioOnly 텍스트를 대사 노드에 반영한다 (X12a). <b>전량 재생성은 없다</b> —
    /// 라인 매칭은 원본 대본 재동기화와 같은 <see cref="ScriptSynchronizer"/>를 지나므로
    /// 기존 라인의 LineId는 보존되고(불변식 1), 확신 없는 연결(Ambiguous)이 하나라도
    /// 있으면 아무것도 바꾸지 않는다. 삭제는 <paramref name="confirmDeletes"/>로 확인받는다.
    ///
    /// 조건 구조(<c>&lt;&lt;if&gt;&gt;</c>…)는 diff 뒤 해당 라인의 전환으로 반영하되, 식은 이 노드가
    /// 쓸 수 있는 조건과 <b>정확 일치</b>로만 역조회한다(보정 금지). 해석 못 한 것은 전부 Problems로
    /// 남는다(규칙 14). <c>-&gt;</c> 줄은 해석하지 않는다 — 선택지는 에피소드 끝 간선에서만.
    ///
    /// <b>넣기 한 번이 되돌리기 한 칸이다</b> — 줄 동기화와 전환 맞추기를
    /// <see cref="Batch"/>로 묶는다. 둘이 따로 Mutate면 한 번 물렀을 때 줄은 돌아오고 전환만
    /// 남거나 그 반대가 된다(two-graphs.md §5-8).
    ///
    /// <b>새 카드의 빈 첫 줄</b> — 대사 노드는 빈 줄 하나를 들고 태어난다. 그 줄과 새 글의 줄들은
    /// 서로 다른 문장이 한 구간에 남는 꼴이라 그대로 두면 동기화가 "확인 필요"로 거절한다(여러 줄을
    /// 처음 넣을 때 늘). 살아 있는 줄이 빈 줄 하나뿐이면 그 줄이 새 글의 첫 줄이 된다 — 빈 줄은 아직 아무것도
    /// 아니므로 잇는 데 확신이 필요 없다.
    /// </summary>
    /// <param name="strict">
    /// 참이면 <b>문제가 하나라도 있을 때 아무것도 넣지 않는다</b>(해석 못 한 줄 · 못 세운 조건). 카드의 글 칸이 쓴다 — 넣은 뒤 칸은 모델의 모습으로 다시 그려지므로, 반쯤 넣으면 넣지 못한 줄이
    /// 사람이 쓴 글에서 조용히 사라진다. 거짓이면 예전처럼 넣을 수 있는 것은 넣고 나머지를 Problems로 보인다.
    /// </param>
    /// <param name="clearWhenEmpty">
    /// 참이면 <b>대사가 하나도 없는 글</b>(다 지운 칸)을 받아 카드의 줄을 모두 은퇴시킨다(줄 없는 카드 — 게임에서는 지나간다) — 카드의 글 칸이 칸을 나올 때 · 저장할 때 쓴다.
    /// 거짓이면 예전처럼 빈 글은 넣지 않는다(쓰는 도중 · 붙여넣기 창).
    /// </param>
    public ScenarioPasteOutcome ApplyScenarioText(
        string dialogueNodeId,
        string text,
        bool confirmDeletes = false,
        bool strict = false,
        bool clearWhenEmpty = false)
    {
        DialogueNode node = RequireDialogue(dialogueNodeId);
        ScriptDocument script = node.Script;

        ScenarioParseResult parsed = ScenarioTextParser.Parse(text, Project.Speakers);
        var problems = new List<string>(parsed.UnparsedLines);

        // 손으로 적은 조건 줄은 분기 카드 첫머리의 한 쌍만 받는다(2026-11-30 소유자) — 그 밖의 것은 이유와 함께 물린다.
        // 엄격하든 아니든 아무것도 넣지 않는다: 일부만 넣으면 조건 없이 대사만 들어가 조건이 조용히 사라진다.
        List<string> misplaced = MisplacedConditionLines(node, parsed);

        if (misplaced.Count > 0)
        {
            problems.AddRange(misplaced);
            return new ScenarioPasteOutcome(parsed, null, Applied: false, NeedsDeleteConfirmation: false, problems);
        }

        // 쓸 수 없는 글자(고정 검열 문구 — DialogueForbiddenText)가 든 줄도 같다(2026-11-30 소유자) — 런타임이 그 에피소드를 통째로 굽지 않는다.
        List<string> forbidden = parsed.Lines
            .Select(line => DialogueForbiddenText.Find(line.Speaker, line.Text) is { } entry
                ? DialogueForbiddenText.Refusal(DialogueForbiddenText.LineText(line.Speaker, line.Text), entry)
                : null)
            .OfType<string>()
            .ToList();

        if (forbidden.Count > 0)
        {
            problems.AddRange(forbidden);
            return new ScenarioPasteOutcome(parsed, null, Applied: false, NeedsDeleteConfirmation: false, problems);
        }

        if (parsed.Lines.Count == 0)
        {
            // 다 지웠다 — 비울 수 있으면 줄을 모두 은퇴시켜 <b>줄 없는 카드</b>로 둔다(2026-12-14 소유자 — 「대사를 지웠는데 … 저장이 안 된다고 자꾸 경고를
            // 띄우는 게 너무 불편」 · 「빈 글도 허용을 하는 게 맞지 않을까」 · ⛔ 그 전에는 「빈 글은 넣지 않습니다 — 줄을 모두 지우려면 노드를 지우세요」로 늘
            // 물렸다). 줄 없는 카드는 게임에서 아무것도 보이지 않고 지나가고, 검증이 노란 경고로 알린다(ChapterValidator.VerifyScenesFilled). 되돌리기 한
            // 번이면 돌아온다. 해석 못 한 줄이 있거나(그것만 남은 글은 빈 글이 아니다) 대사 없는 조건 블록(분기 카드의 첫머리 조건 줄)이 남았거나 이미 줄이
            // 없으면 예전처럼 넣지 않는다.
            if (!clearWhenEmpty || problems.Count > 0 || parsed.Trailing.Count > 0 || !script.ActiveLines.Any())
            {
                return new ScenarioPasteOutcome(parsed, null, Applied: false, NeedsDeleteConfirmation: false, problems);
            }
        }

        var parsedScript = new ParsedScript(
            parsed.Lines
                // 파서가 떼어낸 #line: 신원을 그대로 넘긴다. 여기서 버리면 동기화가 ID를 못 보고
                // 내용 추정으로 되돌아간다 — 엑셀 경로에서는 그게 통째 거부의 원인이 된다.
                .Select((line, index) =>
                    new ParsedScriptLine(
                        index + 1, line.Speaker, line.Text,
                        line.LineId ?? (index == 0 ? BlankOnlyLineIdOf(script) : null)))
                .ToList(),
            Convert.ToHexString(
                System.Security.Cryptography.SHA256.HashData(
                    System.Text.Encoding.UTF8.GetBytes(text ?? string.Empty))));

        ScriptSyncPlan plan = ScriptSynchronizer.Plan(script, parsedScript, newLineId: _newLineId);

        if (plan.HasConflicts)
        {
            problems.AddRange(plan.Conflicts.Select(entry => entry.Message ?? Msg.Edit_NeedsConfirmation));
            return new ScenarioPasteOutcome(parsed, plan, Applied: false, NeedsDeleteConfirmation: false, problems);
        }

        if (plan.Count(ScriptSyncKind.Deleted) > 0 && !confirmDeletes)
        {
            return new ScenarioPasteOutcome(parsed, plan, Applied: false, NeedsDeleteConfirmation: true, problems);
        }

        // 전환은 넣기 <b>전에</b> 계획한다 — 그래야 엄격한 넣기가 문제를 보고 아무것도 안 바꾼 채 물러설 수 있다.
        // 남는 줄의 전환은 동기화가 건드리지 않으므로(은퇴한 줄만 접힌다) 넣기 전에 읽어도 같다.
        ScenarioTransitionPlan transitions = PlanScenarioTransitions(node, parsed, plan, problems);
        List<(string LineId, int Gap)> gaps = PlanWriterGaps(node, parsed, plan);

        if (strict && problems.Count > 0)
        {
            return new ScenarioPasteOutcome(parsed, plan, Applied: false, NeedsDeleteConfirmation: false, problems);
        }

        // 줄도 전환도 줄 사이(빈 줄)도 그대로면 아무것도 적지 않는다(§5-8) — 글이 모양만 다를 때다(띄어쓰기 · 첫 줄 앞 · 끝의 빈 줄).
        // 출처 해시도 안 고친다: 그 해시는 "바꿀 것이 없음"을 빨리 알려는 표지일 뿐이다(ChangesNothing).
        if (plan.IsNoOp && transitions.Lines.Count == 0 && transitions.Trailing is null && gaps.Count == 0)
        {
            return new ScenarioPasteOutcome(parsed, plan, Applied: true, NeedsDeleteConfirmation: false, problems);
        }

        Batch(() =>
        {
            ApplyScriptSync(node.Id, plan);
            ApplyScenarioTransitions(node, transitions);
            ApplyWriterGaps(node, gaps);
        });

        return new ScenarioPasteOutcome(parsed, plan, Applied: true, NeedsDeleteConfirmation: false, problems);
    }

    /// <summary>
    /// 넣기가 바꿀 <b>줄 사이</b>(<see cref="DialogueNode.WriterGaps"/> · 2026-11-25) — 글에 남는 줄마다 그 앞의 빈 줄 수가 지금과 다르면 그 수(0이면 걷는다),
    /// 글에서 빠지는 줄(은퇴)의 것은 걷는다. 아무것도 바꾸지 않는다.
    /// </summary>
    private static List<(string LineId, int Gap)> PlanWriterGaps(DialogueNode node, ScenarioParseResult parsed, ScriptSyncPlan plan)
    {
        var changes = new List<(string LineId, int Gap)>();

        foreach (ScriptSyncEntry entry in plan.Entries)
        {
            if (entry.LineId is not { } lineId)
            {
                continue;
            }

            int wanted = entry.NewIndex is { } index && index >= 0 && index < parsed.Lines.Count
                ? Math.Max(0, parsed.Lines[index].GapBefore)
                : 0;

            if (node.WriterGaps.GetValueOrDefault(lineId) != wanted)
            {
                changes.Add((lineId, wanted));
            }
        }

        return changes;
    }

    /// <summary>
    /// 계획한 줄 사이를 앉힌다 — 줄 동기화 <b>뒤</b>에 부른다(새로 끼운 줄의 Id가 있어야 한다). 줄 사이만 바뀌었으면 대사 내용의 변경으로 알린다(칸이 다시
    /// 채워지고 되돌리기가 그 칸을 다시 채운다). 묶음에 이미 든 변경이 있으면 그 종류를 따른다 — 종류가 섞이면 구조로 올라 판을 통째로 다시 짓는다.
    /// </summary>
    private void ApplyWriterGaps(DialogueNode node, IReadOnlyList<(string LineId, int Gap)> gaps)
    {
        if (gaps.Count == 0)
        {
            return;
        }

        Mutate(_batchKind ?? ProjectChangeKind.DialogueContent, () =>
        {
            foreach ((string lineId, int gap) in gaps)
            {
                if (gap > 0)
                {
                    node.WriterGaps[lineId] = gap;
                }
                else
                {
                    node.WriterGaps.Remove(lineId);
                }
            }
        }, node.Id);
    }

    /// <summary>
    /// 글에 적힌 조건 줄 가운데 받지 않는 것 — 하나마다 이유를 붙인 문구다. 비어 있으면 받을 수 있는 글이다.
    ///
    /// <b>받는 모양은 하나뿐이다</b>(2026-11-30 소유자 · 런타임 S2 — 조건은 분기 카드 전체에 건다): 분기 카드에서 첫 대사 줄 앞의
    /// <c>&lt;&lt;if …&gt;&gt;</c> 하나와 마지막 줄 뒤의 <c>&lt;&lt;endif&gt;&gt;</c> 하나가 카드 전체를 감싼다. 「⑂ 조건」이 거는 것과 같은
    /// 모양이고, 글 칸이 그 조건을 보일 때 이 두 줄로 보인다. 그 밖의 <c>&lt;&lt;if&gt;&gt;</c> · <c>&lt;&lt;elseif&gt;&gt;</c> ·
    /// <c>&lt;&lt;endif&gt;&gt;</c>는 <c>-&gt;</c>처럼 이유와 함께 물린다 — 카드 중간에 조건을 끼우는 길을 열어 두면 런타임 규칙에
    /// 안 맞는 대본이 나간다.
    /// </summary>
    private static List<string> MisplacedConditionLines(DialogueNode node, ScenarioParseResult parsed)
    {
        // 글에 나온 차례대로 — 줄마다 그 앞의 전환, 그리고 마지막 줄 뒤의 꼬리.
        List<(int Line, ScenarioStructureIntent Intent)> all =
        [
            .. parsed.Lines.SelectMany((line, index) => line.Transitions.Select(intent => (index, intent))),
            .. parsed.Trailing.Select(intent => (parsed.Lines.Count, intent))
        ];

        if (all.Count == 0)
        {
            return [];
        }

        // 첫머리 한 쌍 — 첫 대사 줄 앞의 if와 마지막 줄 뒤의 endif.
        bool headPair = node.IsBranchCard &&
                        parsed.Lines.Count > 0 &&
                        all.Count >= 2 &&
                        all[0].Line == 0 && all[0].Intent.Kind == ConditionTransitionKind.BeginIf &&
                        all[^1].Line == parsed.Lines.Count && all[^1].Intent.Kind == ConditionTransitionKind.EndIf;

        if (headPair && all.Count == 2)
        {
            return [];
        }

        // 첫머리 한 쌍은 그 자리에 있으면 받을 수 있는 줄이다 — 문제는 그 사이의 것이다. 그 두 줄까지 짚으면 작가가 지울 줄을 헷갈린다.
        IEnumerable<(int Line, ScenarioStructureIntent Intent)> blamed = headPair ? all.Skip(1).SkipLast(1) : all;

        return blamed
            .Select(item => string.Format(
                node.IsBranchCard ? Msg.Edit_ConditionsGoOnlyAtBranchHead : Msg.Edit_ConditionsAreNotWrittenInCards,
                ConditionLineText(item.Intent)))
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>조건 줄을 사람이 쓴 꼴로 — 거절 문구에 그대로 보인다.</summary>
    private static string ConditionLineText(ScenarioStructureIntent intent) => intent.Kind switch
    {
        ConditionTransitionKind.BeginIf => $"<<if {intent.Expression}>>",
        ConditionTransitionKind.BeginElseIf => $"<<elseif {intent.Expression}>>",
        _ => "<<endif>>"
    };

    /// <summary>살아 있는 줄이 <b>빈 줄 하나뿐</b>이면 그 줄의 Id — 새로 선 대사 노드의 모습이다.</summary>
    private static string? BlankOnlyLineIdOf(ScriptDocument script)
    {
        List<ScriptLine> active = script.ActiveLines.Take(2).ToList();

        return active.Count == 1 && script.Text(active[0].Id) is { } only &&
               string.IsNullOrWhiteSpace(only.Speaker) && string.IsNullOrWhiteSpace(only.Text)
            ? active[0].Id
            : null;
    }

    /// <summary>
    /// 넣기가 바꿀 전환 — 줄마다 바뀌는 것만(<see cref="Lines"/>), 그리고 마지막 줄 뒤의 꼬리(<see cref="Trailing"/>,
    /// null이면 그대로 둔다).
    /// </summary>
    private sealed record ScenarioTransitionPlan(
        IReadOnlyList<(string LineId, List<LineConditionTransition> Desired)> Lines,
        List<LineConditionTransition>? Trailing);

    /// <summary>계획한 전환을 앉힌다 — 줄 동기화 <b>뒤</b>에 부른다(새로 끼운 줄이 있어야 거기 앉는다).</summary>
    private void ApplyScenarioTransitions(DialogueNode node, ScenarioTransitionPlan transitions)
    {
        foreach ((string lineId, List<LineConditionTransition> desired) in transitions.Lines)
        {
            SetLineTransitions(node.Id, lineId, desired);
        }

        if (transitions.Trailing is { } trailing)
        {
            Mutate(() =>
            {
                node.TrailingTransitions.Clear();
                node.TrailingTransitions.AddRange(trailing);
            });
        }
    }

    /// <summary>diff가 확정한 LineId 위로 조건 전환을 맞출 계획. 아무것도 바꾸지 않는다.</summary>
    private ScenarioTransitionPlan PlanScenarioTransitions(
        DialogueNode node,
        ScenarioParseResult parsed,
        ScriptSyncPlan plan,
        List<string> problems)
    {
        AvailableConditionCatalog conditions = AvailableConditionResolver.Resolve(Project, node.Id);

        // 새 순서 인덱스 → 확정 LineId (사라진 줄 항목은 NewIndex가 없다).
        Dictionary<int, string> lineIdByNewIndex = plan.Entries
            .Where(entry => entry is { NewIndex: not null, LineId: not null })
            .ToDictionary(entry => entry.NewIndex!.Value, entry => entry.LineId!);

        var lines = new List<(string LineId, List<LineConditionTransition> Desired)>();

        for (int index = 0; index < parsed.Lines.Count; index++)
        {
            if (!lineIdByNewIndex.TryGetValue(index, out string? lineId))
            {
                continue;
            }

            // 한 줄에 전환이 여럿일 수 있다 — 겹쳐 닫기·연달아 열기.
            IReadOnlyList<ScenarioStructureIntent> intents = parsed.Lines[index].Transitions;
            IReadOnlyList<LineConditionTransition> current =
                node.FindExtension(lineId)?.Transitions ?? [];

            if (Translate(intents, conditions, problems, current) is not { } desired)
            {
                continue;
            }

            bool same = current.Count == desired.Count &&
                current.Zip(desired).All(pair =>
                    pair.First.Kind == pair.Second.Kind &&
                    string.Equals(pair.First.ConditionId, pair.Second.ConditionId, StringComparison.Ordinal));

            if (!same)
            {
                lines.Add((lineId, desired));
            }
        }

        return new ScenarioTransitionPlan(lines, PlanTrailingTransitions(node, parsed, conditions, problems));
    }

    /// <summary>
    /// 전환 뜻(텍스트) → 전환(모델). 못 세우는 것이 하나라도 있으면 <b>통째로</b> 물린다
    /// (널) — 한 자리의 전환은 묶음이라, 하나를 빠뜨리고 나머지만 반영하면 짝이 어긋난다.
    /// </summary>
    /// <param name="current">
    /// 그 자리에 지금 걸린 전환 — 같은 식의 조건이 둘 이상이면(식 미정인 조건은 모두 <c>true</c>다) 지금 걸린 쪽을 고른다. 안 그러면 글을 고쳐 넣을
    /// 때마다 갈래가 같은 식의 첫 조건으로 조용히 바뀐다.
    /// </param>
    private static List<LineConditionTransition>? Translate(
        IReadOnlyList<ScenarioStructureIntent> intents,
        AvailableConditionCatalog conditions,
        List<string> problems,
        IReadOnlyList<LineConditionTransition> current)
    {
        var held = new HashSet<string>(
            current.Select(transition => transition.ConditionId).OfType<string>(), StringComparer.Ordinal);

        var desired = new List<LineConditionTransition>(intents.Count);

        foreach (ScenarioStructureIntent intent in intents)
        {
            switch (intent.Kind)
            {
                case ConditionTransitionKind.EndIf:
                    desired.Add(LineConditionTransition.EndIf());
                    break;

                default:
                {
                    List<AvailableCondition> same = conditions.Conditions.Where(item =>
                        string.Equals(item.Expression.Trim(), intent.Expression, StringComparison.Ordinal)).ToList();
                    AvailableCondition? condition = same.FirstOrDefault(item => held.Contains(item.Id)) ?? same.FirstOrDefault();

                    if (condition is null)
                    {
                        // 비슷한 식을 추측해 잇지 않는다. 조건은 [구성] 탭의 챕터 조건에서 먼저 만들어야 한다.
                        problems.Add(
                            string.Format(Msg.Edit_NoneOfConditionsThisNode, (intent.Kind == ConditionTransitionKind.BeginIf ? "if" : "elseif"), intent.Expression));

                        return null;
                    }

                    desired.Add(intent.Kind == ConditionTransitionKind.BeginIf
                        ? LineConditionTransition.BeginIf(condition.Id)
                        : LineConditionTransition.BeginElseIf(condition.Id));
                    break;
                }
            }
        }

        return desired;
    }

    /// <summary>
    /// 마지막 줄 <b>뒤에</b> 남은 전환을 노드에 얹는다 — 대사 없는 조건 블록이
    /// 대본의 끝일 때 사는 자리다.
    ///
    /// 텍스트에 꼬리가 없으면 <b>비운다</b>. 줄에 실린 전환과 달리 이쪽은 대본이 유일한
    /// 원천이라, 안 지우면 지운 블록이 산출물에 계속 남는다.
    /// </summary>
    private static List<LineConditionTransition>? PlanTrailingTransitions(
        DialogueNode node,
        ScenarioParseResult parsed,
        AvailableConditionCatalog conditions,
        List<string> problems)
    {
        List<LineConditionTransition>? desired = parsed.Trailing.Count == 0
            ? []
            : Translate(parsed.Trailing, conditions, problems, node.TrailingTransitions);

        if (desired is null)
        {
            return null; // 못 세운 것이 있으면 지금 것을 그대로 둔다 — 위 Translate가 사유를 적었다.
        }

        bool same = node.TrailingTransitions.Count == desired.Count &&
            node.TrailingTransitions.Zip(desired).All(pair =>
                pair.First.Kind == pair.Second.Kind &&
                string.Equals(pair.First.ConditionId, pair.Second.ConditionId, StringComparison.Ordinal));

        return same ? null : desired;
    }

    /// <summary>
    /// 그 카드의 대본에 계획을 적용한다. <see cref="ScriptSyncPlan.HasConflicts"/>면 아무것도 하지 않고 거부한다.
    /// 도구가 대신 고르는 순간 작가가 쓰지 않은 연출이 다른 대사에 붙는다.
    /// </summary>
    public void ApplyScriptSync(string dialogueNodeId, ScriptSyncPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);

        DialogueNode node = RequireDialogue(dialogueNodeId);
        ScriptDocument script = node.Script;

        if (plan.HasConflicts)
        {
            throw new InvalidOperationException(
                Msg.Edit_ScriptWasnTSynchronizedBecause + Environment.NewLine +
                string.Join(
                    Environment.NewLine,
                    plan.Conflicts.Select(entry => "• " + (entry.Message ?? entry.LineId))));
        }

        // 바꿀 것이 하나도 없으면 <b>손대지 않는다</b> (성능).
        //
        // Mutate 한 번은 <b>프로젝트 전체를 되돌리기용으로 직렬화</b>하고 변경을 방송한다 —
        // 그 방송이 열려 있는 편집 화면을 통째로 다시 만들어서, 계획이 전부 "그대로"여도
        // 돌리면 사람이 <b>타이핑하던 칸이 파괴된다.</b>
        //
        // 값도 작지 않다: 에피소드 동기화는 대본 하나마다 이 길을 지나므로, 대본 64개
        // 프로젝트에서 아무것도 안 바뀐 저장 한 번이 전체 직렬화를 64번 시킨다.
        //
        // <b>동기화가 대본을 되돌리는 힘은 그대로다.</b> 여기서 거르는 것은 "결과가
        // 이미 그 모습인 경우"뿐이다 — 노드가 원본 글과 다르면 아래 항목들이 그것을
        // Modified·Deleted로 들고 오고, 그러면 이 관문을 지나간다
        // (`EpisodeLineEditorTests.노드만_고치면_다음_동기화가_지운다`가 그 힘을 붙든다).
        if (ChangesNothing(script, plan))
        {
            return;
        }

        // 글자만 바뀌었으면(줄이 생기거나 빠지거나 옮겨지지 않았다) 대사 내용의 변경이다 — 화면 구조는 그대로라 판을
        // 통째로 다시 그리지 않는다. 카드 글 칸에서 바로바로 넣는 동안 쓰던 칸이 흔들리지 않는다.
        bool textOnly =
            plan.Entries.All(entry => entry.Kind is ScriptSyncKind.Unchanged or ScriptSyncKind.Modified) &&
            plan.Entries
                .Where(entry => entry.NewIndex is not null)
                .OrderBy(entry => entry.NewIndex!.Value)
                .Select(entry => entry.LineId)
                .SequenceEqual(script.ActiveLines.Select(line => line.Id), StringComparer.Ordinal);

        // 줄이 생기거나 빠지거나 옮겨졌으면 그 노드의 줄 변경이다 — 판은 그 카드만 다시 지을 수 있다(usability UX13 · ⛔ 구조 — 판을 통째로).
        Mutate(textOnly ? ProjectChangeKind.DialogueContent : ProjectChangeKind.DialogueLines, () =>
        {
            ScriptLocale locale = script.RequireLocale(plan.Locale);
            var byId = script.Lines.ToDictionary(line => line.Id, StringComparer.Ordinal);
            var ordered = new List<ScriptLine>();
            var kept = new HashSet<string>(StringComparer.Ordinal);

            foreach (ScriptSyncEntry entry in plan.Entries.Where(item => item.NewIndex is not null))
            {
                string lineId = entry.LineId
                    ?? throw new InvalidOperationException(Msg.Edit_SynchronizationPlanHasItemWithout);

                if (!byId.TryGetValue(lineId, out ScriptLine? line))
                {
                    line = new ScriptLine(lineId);
                }

                if (entry.Kind == ScriptSyncKind.Modified)
                {
                    line.Revision++;
                }

                line.IsRetired = false;
                LocalizedLine next = entry.Next ?? LocalizedLine.Empty;
                RebaseWriterMarks(node, plan.Locale, lineId, locale.Find(lineId).Text, next.Text);
                locale.Entries[lineId] = next;
                ordered.Add(line);
                kept.Add(lineId);
            }

            // 사라진 줄은 지우지 않고 목록 뒤에 은퇴 상태로 남긴다.
            // 본문도 남긴다. 고아 연출을 볼 때 그 줄이 무엇이었는지 알 수 있어야 한다.
            foreach (ScriptLine line in script.Lines.Where(line => !kept.Contains(line.Id)))
            {
                line.IsRetired = true;
                ordered.Add(line);
            }

            // 은퇴한 줄이 소유하던 대사 논리는 함께 접는다 — 카드가 없는 줄의
            // 조건은 지울 진입점조차 없는 유령이 된다.
            PruneRetiredLineLogic(node, lineId => !kept.Contains(lineId));

            script.Lines.Clear();
            script.Lines.AddRange(ordered);
            script.SourceRevision++;
            script.SourceContentHash = plan.SourceContentHash;
        }, dialogueNodeId);
    }

    /// <summary>
    /// 이 계획을 적용해도 <b>대본이 지금 모습 그대로인가</b> (성능).
    ///
    /// <b>여기서 틀리면 조용히 틀린다</b> — 반영이 안 됐는데 됐다고 넘어가면 "대본을
    /// 고쳤는데 툴이 그대로"가 된다. 그래서 <b>바꿀 것이 없음이 확실할 때만</b> 참이고,
    /// 조금이라도 애매하면 거짓이다(그러면 평소대로 적용할 뿐 손해가 없다).
    ///
    /// 세 가지를 전부 만족해야 한다:
    ///   ① 원본 글이 지난번 반영한 것과 같은 해시
    ///   ② 모든 항목이 <c>Unchanged</c> — 하나라도 고침·끼움·지움이면 적용한다
    ///   ③ 살아 있는 줄의 <b>목록과 순서</b>가 계획이 남길 것과 정확히 같다
    ///      (은퇴한 줄이 되살아나야 하는 경우와 그 반대를 여기서 잡는다)
    /// </summary>
    private static bool ChangesNothing(ScriptDocument script, ScriptSyncPlan plan)
    {
        // ① 지난번 반영한 글과 한 글자라도 다르면 적용한다.
        if (!string.Equals(script.SourceContentHash, plan.SourceContentHash, StringComparison.Ordinal))
        {
            return false;
        }

        // ② 고침·끼움·지움·이동이 하나라도 있으면 적용한다.
        if (plan.Entries.Any(entry => entry.Kind != ScriptSyncKind.Unchanged))
        {
            return false;
        }

        // ③ 계획이 남길 줄들 — 순서까지 지금과 같아야 한다. 은퇴 상태도 함께 걸린다:
        // 되살아나야 할 줄은 지금 살아 있는 목록에 없고, 은퇴해야 할 줄은 남아 있다.
        List<string> next = plan.Entries
            .Where(entry => entry.NewIndex is not null && entry.LineId is not null)
            .OrderBy(entry => entry.NewIndex!.Value)
            .Select(entry => entry.LineId!)
            .ToList();

        List<string> now = script.ActiveLines.Select(line => line.Id).ToList();

        return next.SequenceEqual(now, StringComparer.Ordinal);
    }

    /// <summary>그 카드의 대본에 빈 줄 하나를 끼워 넣는다. 새 LineId를 발급한다.</summary>
    public ScriptLine InsertScriptLine(string dialogueNodeId, int? index = null, string? locale = null)
    {
        ScriptDocument script = RequireDialogue(dialogueNodeId).Script;
        var line = new ScriptLine(_newLineId());
        string targetLocale = locale ?? script.PrimaryLocale;

        Mutate(() =>
        {
            int at = index ?? script.Lines.Count;
            script.Lines.Insert(Math.Clamp(at, 0, script.Lines.Count), line);
            script.RequireLocale(targetLocale).Entries[line.Id] = LocalizedLine.Empty;
        });

        return line;
    }

    /// <summary>
    /// 대본에서 줄을 은퇴시킨다. 물리적으로 지우지 않는다.
    /// 지우면 그 LineId를 가리키던 연출이 왜 고아가 되었는지 물을 수조차 없게 된다.
    /// </summary>
    public void RetireScriptLine(string dialogueNodeId, string lineId)
    {
        DialogueNode node = RequireDialogue(dialogueNodeId);
        ScriptDocument script = node.Script;

        if (script.FindLine(lineId) is not { IsRetired: false } line)
        {
            return;
        }

        Mutate(() =>
        {
            line.IsRetired = true;
            PruneRetiredLineLogic(node, id => string.Equals(id, lineId, StringComparison.Ordinal));
        });
    }

    /// <summary>
    /// 줄이 대본에서 물러나면 그 줄이 소유하던 대사 논리(조건 전환 · 분기)도
    /// 접는다 — 줄 카드가 없으면 편집 진입점이 없어 지울 수도 없는 유령이 된다.
    /// 연출 바인딩은 남긴다: 고아 연출은 지우지 않고 해석기가 알리는 기존 정책 그대로다.
    /// </summary>
    private static void PruneRetiredLineLogic(DialogueNode node, Func<string, bool> retired)
    {
        node.LineExtensions.RemoveAll(extension => retired(extension.LineId));
    }

    public void MoveScriptLine(string dialogueNodeId, string lineId, int delta)
    {
        ScriptDocument script = RequireDialogue(dialogueNodeId).Script;
        List<ScriptLine> active = script.ActiveLines.ToList();
        int from = active.FindIndex(line => string.Equals(line.Id, lineId, StringComparison.Ordinal));

        if (from < 0)
        {
            return;
        }

        int to = Math.Clamp(from + delta, 0, active.Count - 1);

        if (to == from)
        {
            return;
        }

        Mutate(() =>
        {
            ScriptLine line = active[from];
            active.RemoveAt(from);
            active.Insert(to, line);

            List<ScriptLine> retired = script.Lines.Where(item => item.IsRetired).ToList();
            script.Lines.Clear();
            script.Lines.AddRange(active);
            script.Lines.AddRange(retired);
        });
    }

    /// <summary>
    /// 화자와 대사를 바꾼다. <b>도구 안에서 대사 본문을 바꾸는 유일한 명령이다.</b>
    /// 내용만 바뀌므로 편집 컨트롤을 다시 만들지 않는다.
    ///
    /// 쓸 수 없는 글자(고정 검열 문구 — <see cref="DialogueForbiddenText"/>)가 들었으면 <b>아무것도 바꾸지 않고</b> 그 사유를 돌려준다(2026-11-30 소유자).
    /// 번역 칸(<paramref name="locale"/>)도 같다. 받았거나 바꿀 것이 없으면 <c>null</c>이다.
    /// </summary>
    public string? SetScriptLineText(
        string dialogueNodeId,
        string lineId,
        string speaker,
        string text,
        string? locale = null)
    {
        ScriptDocument script = RequireDialogue(dialogueNodeId).Script;

        if (script.FindLine(lineId) is not { } line)
        {
            return null;
        }

        if (DialogueForbiddenText.Find(speaker, text) is { } forbidden)
        {
            return DialogueForbiddenText.Refusal(DialogueForbiddenText.LineText(speaker, text), forbidden);
        }

        string targetLocale = locale ?? script.PrimaryLocale;
        LocalizedLine current = script.Text(lineId, targetLocale);
        var next = new LocalizedLine(speaker, text);

        if (current == next)
        {
            return null;
        }

        Mutate(ProjectChangeKind.DialogueContent, () =>
        {
            RebaseWriterMarks(RequireDialogue(dialogueNodeId), targetLocale, lineId, current.Text, next.Text);
            script.RequireLocale(targetLocale).Entries[lineId] = next;

            // 기준 locale의 문구가 바뀌면 번역·녹음이 다시 봐야 한다는 뜻이다.
            if (string.Equals(targetLocale, script.PrimaryLocale, StringComparison.Ordinal))
            {
                line.Revision++;
            }
        });

        return null;
    }
}
