using Ked.Presentation.Core;

namespace St.Authoring.Reading;

/// <summary>점검의 규칙(docs/PLAN.md §2.8 M3) — 모두 코어의 폴드가 이미 답을 아는 것이다.</summary>
public enum CheckRule
{
    /// <summary>덮는 화면을 닫아 함께 사라진 슬롯을 부른다.</summary>
    GoneSlot,

    /// <summary>이 파일의 앞에서 세운 적 없는 슬롯을 부른다. 대사창 초상(<c>portrait</c>)은 <c>portrait</c>가 세운 뒤로 있다.</summary>
    UnspawnedSlot,

    /// <summary>덮는 화면이 열리는 줄에서 안의 인물이나 배경이 숨어 있다 — fade_in을 빼먹었다.</summary>
    HiddenInOpenedScreen,

    /// <summary>열지 않은 덮는 화면을 닫는다.</summary>
    CloseUnopened,

    /// <summary>덮는 화면에 슬롯을 세웠는데 그 화면을 여는 줄이 뒤에 없다.</summary>
    NeverOpened,
}

/// <summary>점검에 걸린 것 하나.</summary>
/// <param name="Line">걸린 커맨드의 원문 줄 번호(1부터).</param>
/// <param name="DialogueLine">그 커맨드가 딸린 대사 줄의 원문 줄 번호 — 줄 목록과 줄 화면이 이것으로 찾는다.</param>
/// <param name="Message">화면의 글 — "사라진 슬롯을 부른다 — s3: 15행의 cutin_close win에서 함께 사라졌다".</param>
public sealed record CheckFinding(int Line, int DialogueLine, CheckRule Rule, string Message);

/// <summary>
/// 대본 파일 하나의 점검(docs/PLAN.md §2.8 M3) — 커맨드를 원문의 차례로 훑어 이상한 것을 모은다.
/// 슬롯이 살아 있는지 · 숨었는지는 <see cref="SlotTimeline"/>(코어의 폴드)이 안다. 덮는 화면을 열고 닫은 차례만 여기서 센다.
/// 원문의 차례로만 센다 — 진행이 다른 노드에서 건너오는 것은 모른다.
/// </summary>
public sealed class StagingChecks
{
    private static readonly IReadOnlyList<CheckFinding> None = [];

    private readonly Dictionary<int, List<CheckFinding>> _byDialogue;
    private readonly Dictionary<int, List<CheckFinding>> _byLine;

    private StagingChecks(List<CheckFinding> all)
    {
        All = all;
        _byDialogue = all.GroupBy(f => f.DialogueLine).ToDictionary(g => g.Key, g => g.ToList());
        _byLine = all.GroupBy(f => f.Line).ToDictionary(g => g.Key, g => g.ToList());
    }

    /// <summary>걸린 것 전부 — 원문의 차례.</summary>
    public IReadOnlyList<CheckFinding> All { get; }

    /// <summary>그 대사 줄(원문의 줄 번호)에 딸린 것.</summary>
    public IReadOnlyList<CheckFinding> ForDialogue(int dialogueLine) => _byDialogue.TryGetValue(dialogueLine, out List<CheckFinding>? found) ? found : None;

    /// <summary>그 커맨드(원문의 줄 번호)에 걸린 것.</summary>
    public IReadOnlyList<CheckFinding> At(int line) => _byLine.TryGetValue(line, out List<CheckFinding>? found) ? found : None;

    public static StagingChecks Run(YarnFileRead file) => Run(file, SlotTimeline.Build(file));

    /// <summary>이미 접어 둔 슬롯의 차례(<paramref name="timeline"/>)로 점검한다 — 화면이 같은 파일을 두 번 접지 않게.</summary>
    public static StagingChecks Run(YarnFileRead file, SlotTimeline timeline)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(timeline);

        List<(LineReadCommand Command, LineRead Owner)> commands =
        [
            .. file.Lines
                .SelectMany(l => l.Steps.SelectMany(s => s.Commands).Concat(l.Immediate).Select(c => (Command: c, Owner: l)))
                .Where(p => p.Command.Line > 0 && !string.IsNullOrEmpty(p.Command.Name))
                .OrderBy(p => p.Command.Line),
        ];

        List<CheckFinding> findings = [];
        void Add(LineReadCommand command, LineRead owner, CheckRule rule, string message) => findings.Add(new CheckFinding(command.Line, owner.Line, rule, message));

        // 이 파일이 슬롯을 하나도 세우지 않으면 무대는 다른 곳에서 섰다고 보고, "세우지 않은 슬롯"을 말하지 않는다.
        bool spawns = commands.Any(p => p.Command.Name is "slot" or "bg_spawn");

        // 대사창의 초상 — portrait가 촬영소에 슬롯 portrait를 세운다. 폴드 밖이라(런타임 outsideFold) SlotTimeline은 모른다.
        // portrait_close는 그림을 흐리게 할 뿐 리그는 남으므로, 한 번 세운 뒤로는 부를 수 있다.
        bool portrait = false;

        // 덮는 화면을 여닫은 차례 — (줄, 이름, 여는가).
        List<(int Line, string Screen, bool Open)> screens = [];

        foreach ((LineReadCommand command, _) in commands)
        {
            if (ScreenEvent(command) is { } screenEvent)
            {
                screens.Add((command.Line, screenEvent.Screen, screenEvent.Open));
            }
        }

        HashSet<string> open = new(StringComparer.Ordinal);

        foreach ((LineReadCommand command, LineRead owner) in commands)
        {
            StageSlots before = timeline.Before(command.Line);

            // ① ② 부르는 슬롯이 그 자리에서 살아 있는가.
            foreach (BoundArg arg in command.Bound)
            {
                if (arg.Spec.Kind != ArgKind.Slot || arg.Token is not { Length: > 0 } token || Names(command, arg))
                {
                    continue;
                }

                if (before.Find(token) is not null || (portrait && token.Trim() == SlotCast.PortraitSlot))
                {
                    continue;
                }

                if (before.Gone(token) is { } gone)
                {
                    Add(command, owner, CheckRule.GoneSlot, $"사라진 슬롯을 부른다 — {token}: {gone.Line}행의 {gone.Command}에서 함께 사라졌다");
                }
                else if (spawns)
                {
                    Add(command, owner, CheckRule.UnspawnedSlot, $"세우지 않은 슬롯을 부른다 — {token}: 이 앞에서 slot · bg_spawn으로 세운 적이 없다");
                }
            }

            // ④ 열지 않은 화면을 닫는다 · ⑤ 세웠는데 여는 줄이 없다.
            if (ScreenEvent(command) is { } screen)
            {
                if (screen.Open)
                {
                    open.Add(screen.Screen);
                }
                else if (command.Name is "cutin_close" or "bigcard_close" or "insert_close" && !open.Remove(screen.Screen))
                {
                    Add(command, owner, CheckRule.CloseUnopened, $"열지 않은 화면을 닫는다 — {screen.Screen}: 앞에서 cutin_open · insert_open으로 연 적이 없다");
                }
            }

            if (command.Name is "slot" or "bg_spawn" && SpawnScreen(command) is { } spawnedOn)
            {
                // 이 뒤의 첫 여닫음이 여는 것이어야 한다 — 닫히거나 파일이 끝나면 한 번도 보이지 않는다.
                (int Line, string Screen, bool Open) next = screens.FirstOrDefault(s => s.Line > command.Line && s.Screen == spawnedOn);

                if (next.Screen is null || !next.Open)
                {
                    string slot = command.Args.Count > 0 ? command.Args[0] : string.Empty;
                    Add(command, owner, CheckRule.NeverOpened, $"덮는 화면에 세웠는데 열지 않았다 — {slot} ▸ {spawnedOn}: 이 뒤에 그 화면을 여는 줄이 없다");
                }
            }

            if (command.Name == "portrait" && command.Args.Count > 0 && command.Args[0].Trim().Length > 0)
            {
                portrait = true;
            }
        }

        // ③ 덮는 화면이 열리는 줄 — 그 대사 줄의 커맨드가 모두 돈 뒤에도 안의 것이 숨어 있다.
        foreach (IGrouping<LineRead, (LineReadCommand Command, LineRead Owner)> line in commands.GroupBy(p => p.Owner))
        {
            int last = line.Max(p => p.Command.Line);
            StageSlots after = timeline.Before(last + 1);

            foreach ((LineReadCommand command, LineRead owner) in line)
            {
                if (command.Name is not ("cutin_open" or "bigcard_open" or "insert_open") || ScreenEvent(command) is not { } screen)
                {
                    continue;
                }

                List<string> hidden =
                [
                    .. after.Places
                        .Where(p => p.Name == screen.Screen)
                        .SelectMany(p => p.Slots)
                        .Where(s => s.Who is not null && !s.Visible)
                        .Select(s => $"{s.Who}({s.Key})"),
                ];

                if (hidden.Count > 0)
                {
                    Add(command, owner, CheckRule.HiddenInOpenedScreen,
                        $"덮는 화면을 여는데 안의 것이 숨어 있다 — {screen.Screen}: {string.Join(" · ", hidden)} · 이 줄에 fade_in(배경은 bg_fade_in)이 없다");
                }
            }
        }

        return new StagingChecks([.. findings.OrderBy(f => f.Line).ThenBy(f => f.Rule)]);
    }

    // 새 이름을 짓는 칸 — 살아 있는지 묻지 않는다.
    private static bool Names(LineReadCommand command, BoundArg arg)
        => (command.Name is "slot" or "bg_spawn" && arg.Spec.Name == "slot") || (command.Name == "actor" && arg.Spec.Name == "alias");

    // 덮는 화면을 열거나 닫는 커맨드면 그 이름. 큰 카드(bigcard_open · bigcard_close)는 컷인처럼 여닫는다 — 이름을 비우면 stage01.
    // stage_mask에 덮는 화면을 적은 옛 대본은 여는 것으로 본다(여는지 닫는지는 프리셋이 안다).
    private static (string Screen, bool Open)? ScreenEvent(LineReadCommand command)
    {
        string first = command.Args.Count > 0 ? Normalize(command.Args[0]) : string.Empty;

        return command.Name switch
        {
            "cutin_open" or "bigcard_open" => (first.Length == 0 ? "stage01" : first, true),
            "cutin_close" or "bigcard_close" => (first.Length == 0 ? "stage01" : first, false),
            "insert_open" when first.Length > 0 => (first, true),
            "insert_close" when first.Length > 0 => (first, false),
            "stage_mask" when command.Args.Count > 1 && Normalize(command.Args[1]) is { Length: > 0 } stage && stage != StageRoles.MainStageKey => (stage, true),
            _ => null,
        };
    }

    // 덮는 화면에 세우는가 — slot(슬롯, 자리) · bg_spawn(슬롯, 배경, 자리). 본 무대면 null.
    private static string? SpawnScreen(LineReadCommand command)
    {
        int index = command.Name == "slot" ? 1 : 2;
        string stage = command.Args.Count > index ? Normalize(command.Args[index]) : string.Empty;
        return stage.Length == 0 || stage == StageRoles.MainStageKey ? null : stage;
    }

    // 런타임의 무대 키와 같게 — 다듬고 소문자로(SlotAttachment).
    private static string Normalize(string token) => token.Trim().ToLowerInvariant();
}
