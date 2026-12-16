using System.Text;
using Ked.Presentation.Core;

namespace St.Authoring.Reading;

/// <summary>그 자리에서 살아 있는 슬롯 하나 — 어디에 섰고 누구인가.</summary>
/// <param name="Key">슬롯 키.</param>
/// <param name="Place">선 자리 — 본 무대의 키이거나 덮는 화면의 이름.</param>
/// <param name="Character">세운 캐릭터. 아직 <c>cast</c>하지 않았으면 null.</param>
/// <param name="Background">배경 슬롯이면 그 배경의 이름(<c>bg_spawn</c> · <c>bg_sprite</c>). 아니면 null.</param>
/// <param name="Visible">보이는가 — 리그는 숨은 채 서고 <c>fade_in</c> · <c>bg_fade_in</c>으로 드러난다.</param>
/// <param name="Line">세운 줄(<c>slot</c> · <c>bg_spawn</c>의 원문 줄 번호).</param>
public sealed record PlacedSlot(string Key, string Place, string? Character, string? Background, bool Visible, int Line)
{
    /// <summary>누구인가 — 캐릭터의 이름이거나 "배경 이름". 아무도 세우지 않은 슬롯이면 null.</summary>
    public string? Who => Character ?? (Background is { } background ? $"배경 {background}" : null);
}

/// <summary>자리 하나와 거기 살아 있는 슬롯 — 인물, 빈 슬롯, 배경의 차례.</summary>
/// <param name="Name">본 무대의 키이거나 덮는 화면의 이름.</param>
/// <param name="Main">본 무대인가.</param>
public sealed record SlotPlace(string Name, bool Main, IReadOnlyList<PlacedSlot> Slots);

/// <summary>사라진 슬롯 — 덮는 화면을 닫아 함께 걷혔다.</summary>
/// <param name="Place">서 있던 자리.</param>
/// <param name="Line">걷은 커맨드의 원문 줄 번호.</param>
/// <param name="Command">걷은 커맨드의 글 — "cutin_close win".</param>
public sealed record GoneSlot(string Key, string Place, int Line, string Command);

/// <summary>대본의 한 자리에서 본 무대의 슬롯들 — 자리별로 묶은 것.</summary>
public sealed class StageSlots
{
    public static readonly StageSlots Empty = new([], new Dictionary<string, PlacedSlot>(), new Dictionary<string, GoneSlot>());

    private readonly IReadOnlyDictionary<string, PlacedSlot> _byWritten;
    private readonly IReadOnlyDictionary<string, GoneSlot> _gone;

    internal StageSlots(
        IReadOnlyList<SlotPlace> places, IReadOnlyDictionary<string, PlacedSlot> byWritten, IReadOnlyDictionary<string, GoneSlot> gone)
    {
        Places = places;
        _byWritten = byWritten;
        _gone = gone;
    }

    /// <summary>슬롯이 살아 있는 자리들 — 본 무대가 맨 앞, 덮는 화면은 이름 순.</summary>
    public IReadOnlyList<SlotPlace> Places { get; }

    /// <summary>살아 있는 슬롯의 수.</summary>
    public int Count => Places.Sum(p => p.Slots.Count);

    /// <summary>
    /// 대본에 쓴 글이 가리키는 살아 있는 슬롯 — 슬롯 키 · 별칭 · 캐릭터 키를 런타임과 같은 차례로 푼다.
    /// 여기서 살아 있지 않으면 null.
    /// </summary>
    public PlacedSlot? Find(string written)
    {
        string key = written.Trim();

        if (key.Length == 0)
        {
            return null;
        }

        return _byWritten.TryGetValue(key, out PlacedSlot? found)
            ? found
            : Places.SelectMany(p => p.Slots).FirstOrDefault(s => s.Key == key);
    }

    /// <summary>그 슬롯 키가 앞에서 걷혔으면 누가 걷었는가. 걷힌 적이 없거나 다시 세웠으면 null.</summary>
    public GoneSlot? Gone(string written) => _gone.GetValueOrDefault(written.Trim());
}

/// <summary>
/// 대본 파일 하나에서 줄마다 살아 있는 슬롯(docs/PLAN.md §2.7 L1) — 커맨드를 원문의 차례로 코어의 폴드(<see cref="StageReducer"/>)에 접어 안다.
/// 덮는 화면을 닫으면 그 안의 슬롯이 사라지는 것 · 숨은 채 서는 것 · 별칭과 캐릭터 키를 푸는 차례는 모두 폴드의 것이다 — 여기서 규칙을 따로 적지 않는다.
/// 여기서 세는 것은 폴드가 들지 않는 이름표 둘뿐이다: 세운 줄과 배경의 이름.
/// 원문의 차례로만 센다 — 진행이 다른 노드에서 건너오는 것은 모른다(<see cref="SlotCast"/>와 같다).
/// </summary>
public sealed class SlotTimeline
{
    // 슬롯들이 달라진 자리만 든다 — (그렇게 만든 커맨드의 줄, 그 뒤의 모습).
    private readonly List<(int Line, StageSlots Slots)> _changes;

    private SlotTimeline(List<(int Line, StageSlots Slots)> changes) => _changes = changes;

    /// <summary>파일의 커맨드를 처음부터 끝까지 접는다. 파일이 바뀌면 다시 짓는다.</summary>
    public static SlotTimeline Build(YarnFileRead file)
    {
        ArgumentNullException.ThrowIfNull(file);

        StageReducerTuning tuning = BuiltinTuning.Reducer;

        List<LineReadCommand> commands =
        [
            .. file.Lines
                .SelectMany(l => l.Steps.SelectMany(s => s.Commands).Concat(l.Immediate))
                .Where(c => c.Line > 0 && !string.IsNullOrEmpty(c.Name))
                .OrderBy(c => c.Line),
        ];

        // 대본이 슬롯 칸에 쓴 글 — 슬롯 키 · 별칭 · 캐릭터 키. 자리마다 이것들이 어느 슬롯을 가리키는지 풀어 둔다.
        SortedSet<string> written = new(StringComparer.Ordinal);

        foreach (LineReadCommand command in commands)
        {
            foreach (BoundArg arg in command.Bound)
            {
                if (arg.Spec.Kind == ArgKind.Slot && arg.Token is { Length: > 0 } token)
                {
                    written.Add(token);
                }
            }
        }

        StageState state = StageReducer.CreateInitialState(tuning);
        Dictionary<string, string> alive = new(StringComparer.Ordinal);
        Dictionary<string, int> stoodAt = new(StringComparer.Ordinal);
        Dictionary<string, string> backgrounds = new(StringComparer.Ordinal);
        Dictionary<string, GoneSlot> gone = new(StringComparer.Ordinal);
        List<(int Line, StageSlots Slots)> changes = [];
        string last = string.Empty;

        foreach (LineReadCommand command in commands)
        {
            state = StageReducer.Apply(state, new StageCommand(command.Name, command.Args), tuning);

            // 이 커맨드가 걷은 슬롯 — 덮는 화면을 닫았다.
            foreach ((string key, string place) in alive)
            {
                if (!state.HasSlot(key))
                {
                    gone[key] = new GoneSlot(key, place, command.Line, $"{command.Name} {string.Join(" ", command.Args)}".TrimEnd());
                    stoodAt.Remove(key);
                    backgrounds.Remove(key);
                }
            }

            Label(command, state, stoodAt, backgrounds, gone);

            alive.Clear();

            foreach (string key in state.Slots)
            {
                alive[key] = state.GetAttachment(key).StageKey;
            }

            Dictionary<string, PlacedSlot> slots = new(StringComparer.Ordinal);

            foreach ((string key, string place) in alive)
            {
                slots[key] = new PlacedSlot(
                    key,
                    place,
                    state.TryGetCharacter(key, out string character) ? character : null,
                    backgrounds.GetValueOrDefault(key),
                    state.GetAlpha(StageState.NodeKeyOf(key, NodeTargets.PortraitParentNodeId)) > 0f,
                    stoodAt.GetValueOrDefault(key));
            }

            Dictionary<string, PlacedSlot> byWritten = new(StringComparer.Ordinal);

            foreach (string token in written.Concat(slots.Values.Select(s => s.Character).OfType<string>()))
            {
                if (state.TryResolveSlot(token, out string resolved) && slots.TryGetValue(resolved, out PlacedSlot? slot))
                {
                    byWritten[token] = slot;
                }
            }

            string now = Signature(slots, byWritten, gone);

            if (now != last)
            {
                last = now;
                changes.Add((command.Line, new StageSlots(Group(slots.Values), byWritten, new Dictionary<string, GoneSlot>(gone, StringComparer.Ordinal))));
            }
        }

        return new SlotTimeline(changes);
    }

    /// <summary>
    /// 원문의 그 줄(1부터) 앞까지 접은 모습 — 그 줄의 커맨드는 아직 돌지 않았다.
    /// 어떤 커맨드 바로 뒤의 모습은 그 커맨드의 줄 + 1로 묻는다(더하기 칸 — 앵커의 마지막 커맨드 뒤에 넣는다).
    /// </summary>
    public StageSlots Before(int line)
    {
        for (int i = _changes.Count - 1; i >= 0; i--)
        {
            if (_changes[i].Line < line)
            {
                return _changes[i].Slots;
            }
        }

        return StageSlots.Empty;
    }

    // 폴드가 들지 않는 이름표 — 세운 줄과 배경의 이름. 세우는 커맨드가 접힌 뒤에 적는다.
    private static void Label(
        LineReadCommand command, StageState state, Dictionary<string, int> stoodAt, Dictionary<string, string> backgrounds, Dictionary<string, GoneSlot> gone)
    {
        string first = command.Args.Count > 0 ? command.Args[0] : string.Empty;
        string second = command.Args.Count > 1 ? command.Args[1] : string.Empty;

        switch (command.Name)
        {
            case "slot" when state.HasSlot(first):
                stoodAt[first] = command.Line;
                backgrounds.Remove(first);
                gone.Remove(first);
                break;

            case "bg_spawn" when state.HasSlot(first):
                stoodAt[first] = command.Line;
                backgrounds[first] = second;
                gone.Remove(first);
                break;

            case "bg_sprite" when second.Length > 0 && state.TryResolveSlot(first, out string slot) && backgrounds.ContainsKey(slot):
                backgrounds[slot] = second;
                break;
        }
    }

    private static IReadOnlyList<SlotPlace> Group(IEnumerable<PlacedSlot> slots)
        =>
        [
            .. slots
                .GroupBy(s => s.Place, StringComparer.Ordinal)
                .Select(g => new SlotPlace(
                    g.Key,
                    g.Key == StageRoles.MainStageKey,
                    [.. g.OrderBy(Rank).ThenBy(s => s.Line).ThenBy(s => s.Key, StringComparer.Ordinal)]))
                .OrderBy(p => p.Main ? 0 : 1)
                .ThenBy(p => p.Name, StringComparer.Ordinal),
        ];

    // 인물 → 아직 아무도 세우지 않은 슬롯 → 배경.
    private static int Rank(PlacedSlot slot) => slot.Character is not null ? 0 : slot.Background is not null ? 2 : 1;

    // 달라졌는가를 가리는 글 — 슬롯의 모습 · 쓴 글이 가리키는 슬롯 · 걷힌 것.
    private static string Signature(
        Dictionary<string, PlacedSlot> slots, Dictionary<string, PlacedSlot> byWritten, Dictionary<string, GoneSlot> gone)
    {
        StringBuilder text = new();

        foreach (PlacedSlot slot in slots.Values.OrderBy(s => s.Key, StringComparer.Ordinal))
        {
            text.Append(slot).Append('\n');
        }

        foreach ((string token, PlacedSlot slot) in byWritten.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            text.Append(token).Append('>').Append(slot.Key).Append('\n');
        }

        foreach (GoneSlot slot in gone.Values.OrderBy(s => s.Key, StringComparer.Ordinal))
        {
            text.Append(slot).Append('\n');
        }

        return text.ToString();
    }
}
