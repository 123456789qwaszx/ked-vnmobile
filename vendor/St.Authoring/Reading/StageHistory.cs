using System.Globalization;
using Ked.Presentation.Core;
using St.Authoring.Editing;

namespace St.Authoring.Reading;

/// <summary>속성의 표시값, 이 값을 만든 원본, 현재 줄에 새로 넣을 커맨드와 초기 인자.</summary>
public sealed record StageProperty(string Label, string Value, LineRead Source, LineReadCommand Change,
    string Command, params string[] Arguments)
{
    // 첫 카메라 지시에서 건드리지 않은 축은 기본값이다.
    public bool HasSource => !Command.StartsWith("shot_", StringComparison.Ordinal) ||
        Command == Change.Name || Change.Name == "shot_reset_all" ||
        (Change.Name == "shot_reset" && Command is "shot_zoom" or "shot_pan" or "shot_focus");
    public CommandAddress? Address => HasSource ? CommandAddress.Of(Source, Change) : null;
}

public enum StageTarget { Character, Background, Camera }

public sealed record StageRow(string Target, string? Slot, StageTarget Kind, IReadOnlyList<StageProperty> Properties)
{
    public StageProperty? Find(string label) => Properties.FirstOrDefault(p => p.Label == label);
    public bool Visible => Find("불투명도")?.Value != "0%";
}

public sealed record StageSnapshot(IReadOnlyList<StageRow> Before, IReadOnlyList<StageRow> After,
    IReadOnlyList<StageRow> Removed)
{
    public static readonly StageSnapshot Empty = new([], [], []);

    public StageRow? Previous(StageRow row) => Before.FirstOrDefault(r => r.Slot == row.Slot && r.Kind == row.Kind);

    public bool Changed(StageRow row, StageProperty property)
        => property.HasSource && (Previous(row) is not { } old || old.Target != row.Target
            || old.Find(property.Label)?.Value != property.Value);
}

/// <summary>같은 파일의 줄을 앵커 순서로 접는다. 줄 사이에는 달라진 슬롯만 새로 만든다.</summary>
public sealed class StageHistory
{
    private readonly Dictionary<LineRead, StageSnapshot> _lines = [];
    public StageSnapshot At(LineRead line) => _lines.GetValueOrDefault(line) ?? StageSnapshot.Empty;
    public IReadOnlyList<StageRow> After(LineRead line) => At(line).After;

    public StageHistory(YarnFileRead file)
    {
        var fold = new Fold();
        IReadOnlyList<StageRow> before = [];
        foreach (var line in file.Lines)
        {
            fold.Removed.Clear();
            foreach (var cmd in line.Immediate.Concat(line.Steps.SelectMany(s => s.Commands)))
            {
                fold.Apply(line, cmd);
            }
            var after = fold.Rows.Values.OrderBy(r => r.Kind).ToArray();
            // 같은 줄에서 걷었다 다시 세운 대상은 최종값으로 한 번만 비교한다.
            var removed = fold.Removed.Where(r => before.Any(b => b.Slot == r.Slot)
                && !after.Any(a => a.Slot == r.Slot)).DistinctBy(r => r.Slot).ToArray();
            _lines[line] = new StageSnapshot(before, after, removed);
            before = after;
        }
    }

    private static string N(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);
    private static string U(float value) => UnitToken.FormatUnits(value, BuiltinTuning.Reducer.ReferenceStageWidth) + "u";
    private static string XY(Vec2 point) => $"X {U(point.X)}  Y {U(point.Y)}";

    private sealed class Fold
    {
        private StageState _state = StageReducer.CreateInitialState(BuiltinTuning.Reducer);
        // Unity CastRegistry는 같은 인물의 여러 바인딩을 유지한다. 코어의 인물 역조회는 가장 최근 슬롯만 가리킨다.
        private readonly Dictionary<string, string> _cast = [];
        private readonly Dictionary<string, string> _faces = [];
        private readonly Dictionary<string, string> _backgrounds = [];
        private readonly Dictionary<string, float> _depth = [];
        public Dictionary<string, StageRow> Rows { get; } = [];
        public List<StageRow> Removed { get; } = [];

        public void Apply(LineRead line, LineReadCommand c)
        {
            string name = c.Name;
            bool camera = name is "shot_zoom" or "shot_pan" or "shot_focus" or "shot_track" or "shot_dolly"
                or "shot_roll" or "shot_reset" or "shot_reset_all";
            bool overlay = name is "cutin_open" or "cutin_close" or "popup" or "popup_close" or "insert_close"
                or "bigcard_open" or "bigcard_close";
            if (!camera && !overlay && name is not ("slot" or "actor" or "cast" or "pose" or "face" or "face_swap"
                or "fade" or "fade_in" or "fade_out" or "bg_spawn" or "bg_sprite" or "bg_fade_in" or "bg_fade_out"
                or "place" or "left" or "right" or "up" or "down" or "move_reset" or "depth"
                or "focus_scale" or "focus_move" or "focus_reset" or "focus_rotate" or "char_scale_to"
                or "bg_move" or "bg_scale"))
            {
                return;
            }

            StageCommand cmd = new(name, c.Args);
            string key = cmd.Arg(0);
            if (!camera && !overlay && name is not ("slot" or "bg_spawn" or "actor")
                && !_state.TryResolveSlot(key, out key))
            {
                return;
            }

            // 깊이는 숫자 자체가 저작값이다. 그림 치수나 프로젝트의 깊이 곡선 없이도 읽을 수 있다.
            int errors = _state.Unhandled.Count;
            if (name == "depth")
            {
                if (!NumberToken.TryParseFloat(cmd.Arg(1), out float level)) return;
                _depth[key] = level;
            }
            else
            {
                _state = StageReducer.Apply(_state, cmd, BuiltinTuning.Reducer);
            }
            if (camera)
            {
                if (_state.Unhandled.Count == errors) Camera(line, c);
                return;
            }
            if (overlay)
            {
                foreach (string gone in _depth.Keys.Where(k => !_state.HasSlot(k)).ToArray())
                {
                    _depth.Remove(gone);
                    _cast.Remove(gone);
                    _faces.Remove(gone);
                    _backgrounds.Remove(gone);
                    Remove(gone, line, c);
                }
                return;
            }
            if (name == "actor" || !_state.HasSlot(key)) return;

            switch (name)
            {
                case "slot":
                case "bg_spawn":
                    bool bg = name == "bg_spawn";
                    _depth[key] = NumberToken.TryParseFloat(cmd.Arg(bg ? 3 : 2), out float start)
                        ? start : bg ? DepthLevelLabels.Far : DepthLevelLabels.Mid;
                    if (bg)
                    {
                        _cast.Remove(key);
                        _faces.Remove(key);
                        _backgrounds[key] = cmd.Arg(1, "미지정");
                    }
                    else _backgrounds.Remove(key);
                    break;
                case "cast" when !string.IsNullOrEmpty(cmd.Arg(1)):
                    _backgrounds.Remove(key);
                    _cast[key] = cmd.Arg(1);
                    _faces[key] = cmd.Arg(3, "1");
                    break;
                case "face" or "face_swap" when !string.IsNullOrEmpty(cmd.Arg(1)):
                    _faces[key] = cmd.Arg(1);
                    break;
                case "bg_sprite" when _backgrounds.ContainsKey(key):
                    _backgrounds[key] = cmd.Arg(1, "미지정");
                    break;
            }
            Slot(line, c, key);
        }

        private void Remove(string key, LineRead line, LineReadCommand c)
        {
            if (Rows.Remove(key, out var previous))
            {
                Removed.Add(previous with { Properties = [new("등장", "퇴장", line, c, "")] });
            }
        }

        private void Slot(LineRead line, LineReadCommand c, string key)
        {
            StageProperty Prop(string label, string text, string command, params string[] args)
                => new(label, text, line, c, command, [key, .. args]);
            RectNodeState Node(string id) => _state.Nodes.GetState(StageState.NodeKeyOf(key, id));
            string Percentage(float scale) => N(scale * 100f) + "%";

            var fields = new List<StageProperty>();
            var track = Node(NodeTargets.SlotTrackNodeId).AnchoredPosition;
            var move = Node(NodeTargets.SlotMoveXNodeId).AnchoredPosition + Node(NodeTargets.SlotMoveYNodeId).AnchoredPosition;
            var focus = Node(NodeTargets.FocusTrackNodeId);
            float scale = Node(NodeTargets.FocusScaleNodeId).LocalScale.X;
            float acting = Node("CharacterPortrait_ActingScale").LocalScale.X;
            float alpha = _state.GetAlpha(StageState.NodeKeyOf(key, NodeTargets.PortraitParentNodeId));
            bool background = _backgrounds.TryGetValue(key, out string? image);
            string target = _cast.GetValueOrDefault(key) ?? (background ? "배경" : "빈 슬롯");
            if (background)
            {
                fields.Add(Prop("배경", image!, "bg_sprite", image!));
                fields.Add(Prop("위치", XY(track), "bg_move", "0u", "0u"));
                fields.Add(Prop("크기", Percentage(acting), "bg_scale", N(acting)));
            }
            else
            {
                if (_cast.ContainsKey(key))
                {
                    string pose = _state.GetVariant(key);
                    string face = _faces[key];
                    fields.Add(Prop("표정", face, "face", face));
                    fields.Add(Prop("포즈", pose, "pose", pose));
                }
                fields.Add(Prop("위치", XY(track + move), "place", U(track.X), U(track.Y)));
                fields.Add(Prop("기본 위치", XY(track), "place", U(track.X), U(track.Y)));
                fields.Add(Prop("누적 이동", XY(move), "move_reset"));
                fields.Add(Prop("크기", Percentage(scale), "focus_scale", N(scale)));
                fields.Add(Prop("연기 배율", Percentage(acting), "char_scale_to", N(acting)));
                fields.Add(Prop("포커스 위치", XY(focus.AnchoredPosition), "focus_move",
                    U(focus.AnchoredPosition.X), U(focus.AnchoredPosition.Y)));
                float angle = Node(NodeTargets.FocusRotationNodeId).LocalEulerAngles.Z;
                fields.Add(Prop("포커스 회전", N(angle) + "°", "focus_rotate", N(angle)));
            }
            string depth = N(_depth[key]);
            fields.Add(Prop("깊이", depth, "depth", depth));
            fields.Add(Prop("불투명도", Percentage(alpha), background ? alpha > 0 ? "bg_fade_out" : "bg_fade_in" : "fade",
                background ? [] : [N(alpha)]));
            Save(new StageRow(target, key, background ? StageTarget.Background : StageTarget.Character, fields));
        }

        private void Camera(LineRead line, LineReadCommand c)
        {
            var shot = _state.Shot;
            StageProperty Pair(string label, Vec2 point, string command)
                => new(label, XY(point), line, c, command, U(point.X), U(point.Y));
            StageProperty Number(string label, float value, string command)
                => new(label, N(value), line, c, command, N(value));
            Save(new StageRow("카메라", null, StageTarget.Camera,
            [
                Number("달리", shot.Dolly, "shot_dolly"),
                Pair("트랙", shot.Track, "shot_track"),
                Number("줌", shot.Zoom, "shot_zoom"),
                Pair("팬", shot.PanInRigSpace, "shot_pan"),
                Pair("초점", shot.FocusPointInRigSpace, "shot_focus"),
                Number("롤", shot.Roll, "shot_roll"),
            ]));
        }

        private void Save(StageRow row)
        {
            string key = row.Slot ?? "";
            if (Rows.TryGetValue(key, out var previous) && previous.Kind == row.Kind)
            {
                var fields = row.Properties.Select(field =>
                {
                    var old = previous.Find(field.Label);
                    bool recast = field.Label is "포즈" or "표정" && previous.Target != row.Target;
                    if (old == null || recast || (!old.HasSource && field.HasSource)) return field;
                    return old.Value == field.Value && old.Arguments.SequenceEqual(field.Arguments) ? old : field;
                }).ToArray();
                row = row with { Properties = fields };
            }
            Rows[key] = row;
        }
    }
}
