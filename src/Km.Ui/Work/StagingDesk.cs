using System.Globalization;
using Ked.Presentation.Core;
using St.Authoring.Catalog;
using St.Authoring.Composing;
using St.Authoring.Editing;
using St.Authoring.Reading;
using St.Authoring.Settings;

namespace Km.Ui.Work;

/// <summary>연출의 줄 목록에 보이는 줄 하나. 번호는 에피소드 안의 차례이고 거르더라도 바뀌지 않는다.</summary>
public sealed record StagingRow(string LineId, int Number, string Speaker, string Body, string? Badge, bool NoStaging, IReadOnlyList<(CommandKind Kind, int Count)> Counts);

public sealed record StagingEpisodeRef(string EpisodeId, string Title, int Lines, int Review);
public sealed record StagingScene(string Chapter, string Scene, IReadOnlyList<StagingEpisodeRef> Episodes);

/// <summary>대사의 낱말 하나. <see cref="Position"/>은 화자를 뺀 글에서 그 낱말의 첫 글자의 자리다.</summary>
public sealed record WordChip(int Position, string Label, string Text);

/// <summary>
/// 연출을 걸 수 있는 자리 하나 — 열리기 전 · 시작 · 글 안의 박자 · 끝.
/// <see cref="At"/>은 줄이 도착한 때부터의 초다. 시간축에 서지 못하면 null.
/// <see cref="Lost"/>는 작가가 글을 고쳐 걸려 있던 낱말이 사라진 박자다 — 글 끝으로 밀려나 있다.
/// </summary>
public sealed record AnchorView(string Name, LineAnchorKind Kind, string Label, float? At, bool Estimated, int Commands, int? WordPosition, bool Lost);

/// <summary>타임라인의 막대 하나 — 커맨드 하나. 시간은 줄이 도착한 때부터의 초다.</summary>
public sealed record BarView(
    CommandAddress Address, CommandKind Kind, string Name, string Short, string Detail, string Summary, string Anchor,
    float Start, float? Duration, float Delay, float Floor, bool Resizable, IReadOnlyList<OutlineArg> Args)
{
    public bool IsPoint => Duration is null or 0f;
    public string Title => Detail.Length > 0 ? $"{Short} {Detail}" : Short;
}

public sealed record ReviewView(string OldText, string NewText, bool BeatsMoved);

/// <summary>한 줄을 연출 화면이 그릴 꼴로 편 것. 고칠 때마다 다시 읽는다.</summary>
public sealed record LineView(
    string LineId, string FullLineId, int Number, int Count, string EpisodeId, string EpisodeTitle, string Speaker, string Body,
    bool Editable, string? ReadOnlyReason,
    IReadOnlyList<WordChip> Words, IReadOnlyList<AnchorView> Anchors, IReadOnlyList<BarView> Bars,
    float Origin, float End, ReviewView? Review,
    StagingRow? Prev, StagingRow? Next, int Revision)
{
    public const float FramesPerSecond = DurationToken.FramesPerSecond;

    /// <summary>눈금의 프레임 — 대사창이 열리는 때(「시작」)가 0이다. 그 앞은 음수다.</summary>
    public int Frame(float seconds) => (int)MathF.Round((seconds - Origin) * FramesPerSecond);
    public float Seconds(int frame) => Origin + frame / FramesPerSecond;
    public int FirstFrame => Frame(0f);
    public int LastFrame => Math.Max(Frame(End), 1);
    public AnchorView? Anchor(string name) => Anchors.FirstOrDefault(a => a.Name == name);
    public BarView? Bar(CommandAddress address) => Bars.FirstOrDefault(b => b.Address == address);
}

/// <summary>연출을 걸 자리를 가리킨다. 이미 있는 자리의 이름이거나, 아직 박자가 없는 낱말이다.</summary>
public readonly record struct Spot(string? Anchor, int? Word)
{
    public static Spot At(string anchor) => new(anchor, null);
    public static Spot Before(int wordPosition) => new(null, wordPosition);
}

public sealed record StagingResult(bool Ok, string? Problem, CommandAddress? Target, bool Changed)
{
    public static StagingResult Fail(string problem) => new(false, problem, null, false);
}

/// <summary>커맨드의 칸 하나를 화면이 물을 꼴로.</summary>
public sealed record ArgField(string Name, string Label, ArgKind Kind, string? Default, bool Optional, bool Flag,
    IReadOnlyList<string> Choices, IReadOnlyList<string> Candidates, string? Note, float? Min, float? Max, bool IsDuration);

public sealed record CatalogItem(CommandKind Kind, string Id, string Short, string Summary);

/// <summary>Player에 「이 시각」을 물을 때 보내는 값. 시각은 줄이 도착한 때가 0이다.</summary>
public sealed record SeekPoint(string Line, long AtUs, int Revision);

/// <summary>
/// 연출 화면의 화면을 모르는 쪽. 들여온 연출 도메인(St.Authoring)의 편집 묶음을 한 줄씩 펴고 고친다.
/// 대본 화면과 같은 묶음(<see cref="StorySession.Staging"/>)을 쓴다 — 고칠 때마다 도메인이 게임 폴더까지 다시 쓴다.
/// 앵커의 이름과 커맨드의 짧은 이름은 PC의 화면 코드에 있던 것을 옮겼다(St.App의 MainWindow.Beats · TimelineView).
/// </summary>
public sealed class StagingDesk
{
    public static readonly IReadOnlySet<CommandKind> AllKinds = CommandKinds.All.ToHashSet();
    public static readonly IReadOnlyList<CommandKind> DirectorKinds = [.. CommandKinds.All.Where(CommandKinds.IsDirectorKind)];

    readonly StorySession _story;
    readonly Dictionary<string, MotionLibrary> _motions = new(StringComparer.Ordinal);
    (int Revision, ValueCandidates Values)? _candidates;

    public StagingDesk(StorySession story) => _story = story;

    EditSession? Session => _story.Staging;
    public bool Available => Session is not null;
    public string? Problem => _story.StagingProblem;
    public int Revision => Session?.Revision ?? 0;
    public bool CanUndo => Session?.CanUndo == true;
    public bool CanRedo => Session?.CanRedo == true;

    // ── 줄 목록 ──
    public IReadOnlyList<StagingScene> Scenes()
    {
        if (Session is not { } session) return [];
        return [.. session.Library.Chapters.SelectMany(c => c.Scenes.Select(s => new StagingScene(c.Name, s.Name,
            [.. s.Episodes.Select(e => new StagingEpisodeRef(e.Id, e.Title, e.Lines.Count, e.Lines.Count(l => session.StateOf(l)?.Review is not null)))])))];
    }

    public string? FirstEpisodeId => Session?.Library.Chapters.SelectMany(c => c.Scenes).SelectMany(s => s.Episodes).FirstOrDefault()?.Id;

    public string? EpisodeOf(string lineId) => Place(lineId)?.Episode.Id;

    public string EpisodeTitle(string episodeId) => Episode(episodeId)?.Title ?? episodeId;

    public IReadOnlyList<StagingRow> Rows(string episodeId)
    {
        if (Session is not { } session || Episode(episodeId) is not { } episode) return [];
        return [.. episode.Lines.Select((line, i) => Row(session, line, i))];
    }

    static StagingRow Row(EditSession session, LibraryLine line, int index)
    {
        var state = session.StateOf(line);
        var badge = state?.Review is null ? null : state.BeatsMoved ? "다시 볼 것 · 박자" : "다시 볼 것";
        var counts = CommandKinds.All.Select(k => (k, line.Count(k))).Where(c => c.Item2 > 0).ToList();
        var staged = counts.Any(c => CommandKinds.IsDirectorKind(c.k));
        return new StagingRow(line.Id ?? "", index + 1, line.Read.Speaker, session.BeatsOf(line)?.Body ?? line.Read.Body, badge, !staged, counts);
    }

    StoryEpisode? Episode(string episodeId) =>
        Session?.Library.Chapters.SelectMany(c => c.Scenes).SelectMany(s => s.Episodes).FirstOrDefault(e => e.Id == episodeId);

    StoryPlace? Place(string lineId) => Session?.Library.StoryLines.FirstOrDefault(p => p.Line.Id == lineId);

    // ── 한 줄 ──
    public LineView? Read(string lineId)
    {
        if (Session is not { } session || Place(lineId) is not { } place) return null;
        var line = place.Line;
        var read = line.Read;
        var beats = session.BeatsOf(line);
        var body = beats?.Body ?? read.Body;
        var words = BeatWords.Split(body);
        var outline = LineOutline.Build(line.File.Script.Text, read, AllKinds);
        var timeline = Timeline(line);
        var state = session.StateOf(line);

        var anchors = new List<AnchorView>();
        foreach (var step in outline.Steps)
        {
            var at = timeline.Anchors.FirstOrDefault(a => a.Name == step.Anchor);
            var beat = beats?.Beats.FirstOrDefault(b => b.Name == step.Anchor);
            int? word = null;
            var lost = false;
            var label = step.Kind switch
            {
                LineAnchorKind.Pre => "열리기 전",
                LineAnchorKind.Start => "시작",
                LineAnchorKind.End => "끝",
                _ => null,
            };
            if (label is null)
            {
                if (beat is not null)
                {
                    var spot = BeatWords.WordAt(words, beat.Position);
                    label = spot?.Label ?? "글 끝";
                    word = spot?.Position;
                    lost = spot is null && state?.BeatsMoved == true;
                }
                else
                {
                    label = BeatWords.FirstLabel(step.Text) ?? step.Anchor;
                }
            }
            anchors.Add(new AnchorView(step.Anchor, step.Kind, label, at?.Open, at?.Estimated ?? false, step.Commands.Count, word, lost));
        }

        var commands = outline.Steps.SelectMany(s => s.Commands).ToDictionary(c => c.Address);
        var bars = timeline.Bars.Select(b =>
        {
            commands.TryGetValue(b.Address, out var command);
            IReadOnlyList<OutlineArg> args = command?.Args ?? [];
            return new BarView(b.Address, b.Kind, b.Name, ShortName(b.Name), Detail(args), command?.Summary ?? "", b.Anchor,
                b.Start, b.Duration, b.Delay, b.Floor, b.Resizable, args);
        }).ToList();

        var rows = Rows(place.Episode.Id);
        var review = state?.Review is { } r ? new ReviewView(r.OldText, r.NewText, r.BeatsMoved) : null;
        return new LineView(lineId, read.LineId ?? "", place.Index + 1, rows.Count, place.Episode.Id, place.Episode.Title, read.Speaker, body,
            outline.Editable, outline.Editable ? null : outline.ReadOnlyReason,
            [.. words.Select(w => new WordChip(w.Position, w.Label, w.Text))], anchors, bars,
            timeline.DialogueStart, timeline.End, review,
            place.Index > 0 ? rows[place.Index - 1] : null, place.Index + 1 < rows.Count ? rows[place.Index + 1] : null, session.Revision);
    }

    LineTimeline Timeline(LibraryLine line)
    {
        var path = line.File.Script.Path;
        if (!_motions.TryGetValue(path, out var motions)) _motions[path] = motions = MotionLibrary.Load(path);
        return LineTimeline.Build(line.Read, AllKinds, new TypewriterPacing { UnitsPerSecond = ToolSettings.DefaultTypewriterSpeed }, motions);
    }

    /// <summary>막대에 덧붙일 핵심 값 — 적어 둔 칸에서 길이와 이징을 뺀 앞의 둘.</summary>
    static string Detail(IReadOnlyList<OutlineArg> args) =>
        string.Join(" ", args.Where(a => a.Written && a.Kind is not (ArgKind.Duration or ArgKind.Ease)).Take(2).Select(a => a.Value));

    /// <summary>낱말을 누르면 가리키는 자리. 그 낱말에 박자가 있으면 그 박자, 첫 낱말이면 「시작」, 아니면 새 박자가 설 자리.</summary>
    public static Spot SpotOfWord(LineView view, WordChip word)
    {
        if (view.Anchors.FirstOrDefault(a => a.Kind == LineAnchorKind.Text && a.WordPosition == word.Position) is { } anchor) return Spot.At(anchor.Name);
        if (word.Position == 0 || (view.Words.Count > 0 && view.Words[0].Position == word.Position)) return Spot.At(LineBeatSchedule.StartBeat);
        return Spot.Before(word.Position);
    }

    public static string SpotLabel(LineView view, Spot spot)
    {
        if (spot.Anchor is { } name) return view.Anchor(name)?.Label ?? name;
        return view.Words.FirstOrDefault(w => w.Position == spot.Word)?.Label ?? "글";
    }

    // ── 고치기 ──
    /// <summary>도메인의 결과와, 조작 뒤에 고른 것이 설 주소. 주소를 주지 않으면 도메인이 알려 준 것을 쓴다.</summary>
    readonly record struct Step(EditOutcome? Outcome, CommandAddress? Target, string? Refusal = null)
    {
        public static implicit operator Step(EditOutcome outcome) => new(outcome, null);
    }

    static Step Refuse(string why) => new(null, null, why);
    static Step Unchanged(CommandAddress address) => new(null, address);
    static Step Keep(EditOutcome outcome, CommandAddress address) => new(outcome, address);

    StagingResult Run(string lineId, Func<EditSession, LibraryLine, string, Step> edit)
    {
        if (Session is not { } session) return StagingResult.Fail("이 이야기에는 연출 층이 없다.");
        if (Place(lineId)?.Line is not { } line || line.Read.LineId is null) return StagingResult.Fail("그 줄을 찾지 못했다. 대본에서 지워졌을 수 있다.");
        Step step;
        try
        {
            step = edit(session, line, line.File.Script.Path);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return StagingResult.Fail("기기에 적지 못했다. " + e.Message);
        }
        if (step.Refusal is { } refusal) return StagingResult.Fail(refusal);
        if (step.Outcome is not { } outcome) return new StagingResult(true, null, step.Target, false);
        if (!outcome.Ok) return StagingResult.Fail(outcome.Error);
        if (outcome.Changed) _story.NoteStagingChanged();
        return new StagingResult(true, session.ComposeProblem, step.Target ?? outcome.Target, outcome.Changed);
    }

    /// <summary>자리에 커맨드 하나를 더한다. 박자가 없는 낱말이면 박자를 놓는 것까지 한 덩이(되돌리기 한 칸)다.</summary>
    public StagingResult Add(string lineId, Spot spot, string command, IReadOnlyList<string?> values) => Run(lineId, Step (session, line, path) =>
    {
        if (!session.Specs.TryGet(command, out var spec)) return Refuse($"{command}은 모르는 커맨드다");
        if (!LineEditor.TryComposeArguments(spec, values, out var arguments, out var why)) return Refuse(why);
        var id = line.Read.LineId!;
        if (spot.Anchor is { } anchor) return session.Apply(path, new AddCommand(id, anchor, command, arguments));
        if (spot.Word is not { } position || session.PrepareBeat(line, position) is not { } prepared)
            return Refuse("그 자리에는 박자를 놓을 수 없다");
        return session.Apply(path, [prepared.Edit, new AddCommand(id, prepared.Name, command, arguments)]);
    });

    /// <summary>
    /// 지연을 프레임으로 정한다. 그 막대만 옮기고 같은 자리의 뒤 커맨드는 제자리에 둔다.
    /// 앞선 커맨드의 기다림보다 당길 수는 없다.
    /// </summary>
    public StagingResult SetDelay(CommandAddress address, int frames) => Run(CommandAddress.ShortLineId(address.LineId), Step (session, line, path) =>
    {
        var bar = Timeline(line).Bars.FirstOrDefault(b => b.Address == address);
        if (bar is null) return Refuse("그 연출을 찾지 못했다");
        var seconds = Math.Max(0, frames) / LineView.FramesPerSecond;
        if (seconds < bar.Floor - 0.0005f)
            return Refuse($"앞선 연출의 기다림이 {TimeText.Token(bar.Floor)}이다. 그보다 당기려면 앞의 것을 먼저 당긴다.");
        var edits = TimelineEdits.MoveBar(line.Read, address, seconds, alone: true);
        return edits.Count == 0 ? Unchanged(address) : Keep(session.Apply(path, edits), address);
    });

    /// <summary>길이를 프레임으로 정한다. 길이 칸이 없는 커맨드(바로 바뀌는 것, 모션)는 받지 않는다.</summary>
    public StagingResult SetLength(CommandAddress address, int frames) => Run(CommandAddress.ShortLineId(address.LineId), Step (session, line, path) =>
    {
        var bar = Timeline(line).Bars.FirstOrDefault(b => b.Address == address);
        if (bar is null) return Refuse("그 연출을 찾지 못했다");
        if (!bar.Resizable) return Refuse("이 연출에는 길이 칸이 없다");
        var edit = TimelineEdits.ResizeBar(line.Read, address, Math.Max(0, frames) / LineView.FramesPerSecond);
        return edit is null ? Unchanged(address) : session.Apply(path, edit);
    });

    /// <summary>칸의 값을 바꾼다. 여러 칸이면 한 덩이다. 값이 null이면 그 칸을 비운다.</summary>
    public StagingResult SetValues(CommandAddress address, IReadOnlyList<(string Arg, string? Value)> values) => Run(CommandAddress.ShortLineId(address.LineId), Step (session, line, path) =>
        values.Count == 0 ? Unchanged(address) : session.Apply(path, [.. values.Select(v => (LineEdit)new SetValue(address, v.Arg, v.Value))]));

    /// <summary>커맨드를 뺀다. 그 박자에 남는 것이 없으면 박자도 같이 걷는다.</summary>
    public StagingResult Remove(CommandAddress address) => Run(CommandAddress.ShortLineId(address.LineId), Step (session, line, path) =>
        session.Apply(path, session.RemovingEmptiedBeats(line, CommandClips.Remove([address]))));

    /// <summary>같은 자리 · 같은 때에 하나 더 세운다.</summary>
    public StagingResult Duplicate(CommandAddress address) => Run(CommandAddress.ShortLineId(address.LineId), Step (session, line, path) =>
    {
        var edits = CommandClips.Duplicate(line.File.Script.Text, line.Read, address, null, out var copy);
        return edits.Count == 0 ? Refuse("복제하지 못했다") : Keep(session.Apply(path, edits), copy);
    });

    /// <summary>
    /// 그 커맨드 하나만 다른 자리로 옮긴다. 비게 된 박자는 걷는다. 지연은 따라가지 않는다(새 자리의 맨 뒤에 선다) — 도메인이 그렇게 한다.
    /// </summary>
    public StagingResult MoveTo(CommandAddress address, Spot spot) => Run(CommandAddress.ShortLineId(address.LineId), Step (session, line, path) =>
    {
        var text = line.File.Script.Text;
        var picked = new HashSet<CommandAddress> { address };
        if (spot.Anchor is { } anchor)
        {
            var move = CommandClips.Move(text, line.Read, picked, anchor);
            if (move.Count == 0) return Unchanged(address);
            var count = line.Read.Step(anchor)?.Commands.Count(c => c.Spec?.Kind == address.Kind) ?? 0;
            return Keep(session.Apply(path, session.RemovingEmptiedBeats(line, move)), address with { Anchor = anchor, Index = count });
        }
        if (spot.Word is not { } position || session.PrepareBeat(line, position) is not { } prepared)
            return Refuse("그 자리에는 박자를 놓을 수 없다");
        IReadOnlyList<LineEdit> edits = [prepared.Edit, .. CommandClips.Move(text, line.Read, picked, prepared.Name)];
        return Keep(session.Apply(path, session.RemovingEmptiedBeats(line, edits)), address with { Anchor = prepared.Name, Index = 0 });
    });

    /// <summary>박자를 통째로 다른 낱말로 옮긴다. 그 박자에 걸린 커맨드가 모두 따라간다. 밀려난 박자를 되찾는 길이기도 하다.</summary>
    public StagingResult PlaceBeat(string lineId, string anchor, int wordPosition) => Run(lineId, Step (session, line, _) =>
        session.BeatsOf(line)?.Beats.FirstOrDefault(b => b.Name == anchor) is { } beat
            ? session.PlaceBeat(line, beat.Index, wordPosition)
            : Refuse("그 박자를 찾지 못했다"));

    /// <summary>바뀐 글을 그대로 받아들인다. 박자를 옮길 것이 없는 줄의 「다시 볼 것」을 끈다.</summary>
    public StagingResult Accept(string lineId) => Run(lineId, Step (session, line, _) => session.Accept(line));


    public bool Undo()
    {
        if (Session?.Undo() != true) return false;
        _story.NoteStagingChanged();
        return true;
    }

    public bool Redo()
    {
        if (Session?.Redo() != true) return false;
        _story.NoteStagingChanged();
        return true;
    }

    // ── 카탈로그 ──
    public IReadOnlyList<CatalogItem> Catalog(CommandKind kind, string? query = null)
    {
        if (Session is not { } session) return [];
        return [.. CatalogIndex.Find(session.Specs, null, kind, DirectorKinds, query).Select(e => new CatalogItem(e.Kind, e.Id, ShortName(e.Id), e.Summary))];
    }

    public IReadOnlyList<ArgField> Fields(string command)
    {
        if (Session is not { } session || !session.Specs.TryGet(command, out var spec)) return [];
        var values = Candidates(session);
        var duration = spec.DurationArgIndex;
        return [.. spec.Args.Select((a, i) => new ArgField(a.Name, a.Label, a.Kind, a.Default, a.Optional, a.Flag, a.Choices ?? [], values.For(a), a.Note, a.Min, a.Max, i == duration))];
    }

    ValueCandidates Candidates(EditSession session)
    {
        if (_candidates is { } kept && kept.Revision == session.Revision) return kept.Values;
        var first = session.Library.Files.FirstOrDefault()?.Script.Path;
        var values = ValueCandidates.Collect(session.Library.StoryLines.Select(p => p.Line.Read), first is null ? null : ProjectPictures.NamesFor(first));
        _candidates = (session.Revision, values);
        return values;
    }

    // ── Player에 물을 값 ──
    public SeekPoint Seek(LineView view, int frame) =>
        new(view.FullLineId, (long)Math.Round(Math.Max(0f, view.Seconds(frame)) * 1_000_000d, MidpointRounding.AwayFromZero), Revision);

    // ── 이름 ──
    /// <summary>커맨드의 짧은 우리말 이름. PC의 타임라인이 쓰는 것과 같다. 없으면 커맨드 이름 그대로다.</summary>
    public static string ShortName(string name) => name switch
    {
        "shot_dolly" => "돌리", "shot_track" => "트랙", "shot_zoom" => "줌", "shot_pan" => "팬",
        "shot_focus" => "초점", "shot_roll" => "롤", "shot_shake" => "흔들기",
        "shot_reset" => "샷 초기화", "shot_reset_all" => "전체 초기화",
        "face" => "표정 변경", "face_swap" => "표정 전환", "motion" => "모션", "pose" => "포즈",
        "left" => "왼쪽 배치", "right" => "오른쪽 배치", "up" => "위로", "down" => "아래로",
        "place" => "배치", "depth" => "깊이", "mirror" => "뒤집기",
        "fade_in" => "등장", "fade_out" => "퇴장", "fade" => "투명도",
        "char_move_to" => "이동", "char_scale_to" => "크기 변경", "char_rotate_to" => "회전",
        "char_visual_clear" => "효과 해제", "bg_sprite" => "배경 변경", "bg_move" => "배경 이동",
        "bg_fade_in" => "배경 등장", "bg_fade_out" => "배경 퇴장", "bg_scale" => "배경 확대",
        "screen_cover" => "화면 덮기", "screen_cover_clear" => "덮기 해제",
        "screen_bars" => "화면 띠", "screen_bars_clear" => "띠 해제",
        "screen_flash" => "섬광", "screen_flash_clear" => "섬광 해제",
        "emoji" => "이모지", "emoji_off" => "이모지 끄기",
        _ => name,
    };

    /// <summary>종류의 짧은 이름 — 좁은 화면의 트랙 이름표.</summary>
    public static string KindShort(CommandKind kind) => kind == CommandKind.Placement ? "자리" : CommandKinds.Label(kind);

    public static string FrameText(int frame) => frame.ToString(CultureInfo.InvariantCulture) + "f";
    public static string SecondsText(float seconds) => seconds.ToString("0.00", CultureInfo.InvariantCulture) + "초";
}
