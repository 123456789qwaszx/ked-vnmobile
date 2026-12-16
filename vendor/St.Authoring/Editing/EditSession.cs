using Ked.Presentation.Core;
using St.Authoring.Composing;
using St.Authoring.Reading;
using St.Authoring.Scripts;

namespace St.Authoring.Editing;

/// <summary>
/// 열어 둔 대본을 고치는 자리 — 화면이 쥔다(docs/PLAN.md U1).
///
///   조작마다 바로 파일에 쓴다 — Unity에서 되감아 바로 보는 것이 고치는 고리다. 되돌리기 · 다시 하기도 파일에 쓴다.
///   되돌리기는 파일을 넘나드는 한 줄이다 — 조작 하나(또는 한 덩이)가 한 칸.
///   보관소의 연출을 줄로 옮기면 보관소 파일도 함께 쓴다 — 대본의 조작과 한 칸으로 되돌린다.
///   바깥에서 파일이 바뀌었으면 그 파일의 되돌리기를 비우고 디스크의 글에서 다시 시작한다 — 바깥의 고침을 덮어쓰지 않는다.
///
///   연 폴더가 연출 층이면(<c>compose.json</c>이 있다 — docs/PLAN.md §2.5 C5) 열 때 · 고칠 때마다 · 다시 볼 때 대사 층이 바뀌었으면
///   합친다(<see cref="ComposeFolder"/>). 게임 yarn은 그 결과물이다 — 되돌리면 다시 합쳐 따라온다. 합치기가 들인 대사 층의 변화는
///   바깥의 고침과 같다 — 되돌리기 칸이 아니고, 그 파일의 되돌리기를 비운다.
///
/// 고치는 길은 <see cref="LineEditor"/> 하나다 — 여기는 파일과 되돌리기의 살림만 한다.
/// 고칠 때마다 폴더를 다시 읽지 않는다: 바뀐 파일 하나만 다시 읽어 갈아 끼우고(<see cref="ScriptLibrary.WithFile"/>),
/// 바깥의 고침은 파일의 때와 크기로 먼저 가린다.
/// </summary>
public sealed class EditSession
{
    /// <summary>보관소의 줄 하나와 그것이 든 보관소 파일.</summary>
    public sealed record ShelfEntry(string Path, ShelvedLine Line);

    private readonly Dictionary<string, FileState> _files = new(StringComparer.Ordinal);
    private readonly Dictionary<string, FileStamp> _stamps = new(StringComparer.Ordinal);
    private readonly List<UndoStep> _undo = [];
    private readonly List<UndoStep> _redo = [];
    private readonly Dictionary<string, FileStamp> _dialogue = new(StringComparer.Ordinal);

    private EditSession(string root, StageCommandSpecTable? specs, ComposeSettings? layers)
    {
        Root = root;
        Specs = specs ?? StageCommandSpecTable.Default;
        Layers = layers;

        // 먼저 합친다 — 대사 층의 새 줄 · 지운 줄이 연출 층에 들어온 뒤에 읽는다.
        Compose();
        Library = Read();
        Adopt();
    }

    /// <summary>연 폴더가 연출 층이면 그 짝(대사 층 · 게임 폴더). 층을 두지 않은 대본이면 null.</summary>
    public ComposeSettings? Layers { get; }

    /// <summary>마지막 합치기의 결과 — 줄마다의 알림과 쓴 파일. 층이 없거나 합치기가 돌지 못했으면 null.</summary>
    public ComposeOutcome? Composed { get; private set; }

    /// <summary>마지막 합치기가 게임에 들이지 못한 까닭 — 거절 · 멈춘 파일 · 없는 폴더. 다 들어갔으면 null.</summary>
    public string? ComposeProblem { get; private set; }

    // 진행 파일이 있는 곳 — 대사 층(exported/yarn)의 위.
    private string? ProgressionFolder => Layers is null ? null : Path.GetDirectoryName(Layers.DialogueFolder(Root));

    /// <summary>연 경로 — 파일이나 폴더.</summary>
    public string Root { get; }

    /// <summary>이 대본을 읽는 명세 표 — 주지 않으면 이 저장소의 표다.</summary>
    public StageCommandSpecTable Specs { get; }

    /// <summary>지금의 대본. 고치면 바뀐 파일만 갈아 끼운 새것이 된다.</summary>
    public ScriptLibrary Library { get; private set; }

    /// <summary>대본이 바뀔 때마다 하나 오른다 — 조작 · 되돌리기 · 다시 하기 · 바깥의 고침을 읽어 들였을 때.</summary>
    public int Revision { get; private set; }

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    /// <summary>파일이나 폴더를 연다.</summary>
    public static EditSession Open(string path, StageCommandSpecTable? specs = null)
    {
        ArgumentNullException.ThrowIfNull(path);

        try
        {
            return new EditSession(path, specs, Directory.Exists(path) ? ComposeSettings.Load(path) : null);
        }
        catch (InvalidDataException exception)
        {
            // 깨진 compose.json — 여는 쪽은 읽지 못한 폴더로 다룬다.
            throw new IOException(exception.Message, exception);
        }
    }

    /// <summary>그 파일의 줄에 조작 하나를 하고, 바뀌었으면 바로 파일에 쓴다.</summary>
    public EditOutcome Apply(string path, LineEdit edit) => Apply(path, [edit]);

    /// <summary>그 파일에 조작 여럿을 한 덩이로 한다 — 모두 받아들여져야 쓰고, 되돌리기 한 칸이다.</summary>
    public EditOutcome Apply(string path, IReadOnlyList<LineEdit> edits)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(edits);

        FileState state;

        try
        {
            state = Current(path);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return EditOutcome.Refused(string.Empty, $"파일을 읽지 못했다 — {exception.Message}");
        }

        EditOutcome outcome = state.Editor.Apply(edits);

        if (outcome is not { Ok: true, Changed: true })
        {
            return outcome;
        }

        if (Save(state) is { } failure)
        {
            state.Editor.Undo();
            return EditOutcome.Refused(state.Editor.Text, failure);
        }

        _undo.Add(new UndoStep(path, null));
        _redo.Clear();
        Swap(state);
        Recompose();
        return outcome;
    }

    private static string? ReadOrNull(string path) => File.Exists(path) ? File.ReadAllText(path) : null;

    // 비운 보관소는 파일을 걷는다 — 그 밖에는 쓴다.
    private static void WriteOrRemove(string path, string text)
    {
        if (text.Length == 0 && LayerComposer.IsRetiredName(Path.GetFileName(path)))
        {
            File.Delete(path);
        }
        else
        {
            AtomicFile.WriteAllText(path, text);
        }
    }

    // 보관소 파일을 고치기 전으로 — 그때 파일이 없었으면 지운다.
    private static void Restore(ShelfChange change)
    {
        if (change.Before is null)
        {
            File.Delete(change.Path);
        }
        else
        {
            AtomicFile.WriteAllText(change.Path, change.Before);
        }
    }

    /// <summary>마지막 조작을 되돌려 파일에 쓴다. 되돌릴 것이 없으면 false.</summary>
    public bool Undo() => Step(_undo, _redo, undo: true);

    /// <summary>되돌린 조작을 다시 해 파일에 쓴다.</summary>
    public bool Redo() => Step(_redo, _undo, undo: false);

    /// <summary>
    /// 디스크를 다시 본다 — 바깥에서 바뀐 것이 있으면 다시 읽고, 바뀐 파일의 되돌리기를 비운다. 바뀐 것이 있었으면 true.
    /// 파일의 때와 크기가 그대로면 읽지 않는다(창으로 돌아올 때마다 부른다).
    /// </summary>
    public bool Refresh()
    {
        // 대사 층이 바뀌었으면 먼저 들인다(C5) — 무엇이 바뀌었는지는 Composed에 있다.
        bool merged = DialogueStale();

        if (merged)
        {
            Compose();
        }

        if (!Stale())
        {
            if (merged)
            {
                Revision++;
            }

            return merged;
        }

        ScriptLibrary fresh = Read();
        bool changed = fresh.Files.Count != Library.Files.Count
            || fresh.Chapters.Count != Library.Chapters.Count
            || fresh.Files.Any(f => !_files.TryGetValue(f.Script.Path, out FileState? state) || state.Editor.Text != f.Script.Text)
            || !fresh.SourcePaths.SequenceEqual(Library.SourcePaths);

        Library = fresh;
        Adopt();

        if (changed || merged)
        {
            Revision++;
        }

        return changed || merged;
    }

    // ── 층 (docs/PLAN.md §2.5) ──────────────────────────────────────────────

    private ScriptLibrary Read() => ScriptLibrary.Open(Root, Specs, ProgressionFolder);

    /// <summary>
    /// 이 줄의 할 일(C7) — 대사 층의 그 줄과 견준 것과, 연출이 하나도 없는가. 층이 없거나 줄 ID가 없으면 null.
    /// </summary>
    public LineState? StateOf(LibraryLine line)
    {
        ArgumentNullException.ThrowIfNull(line);

        if (Layers is null || line.Read.LineId is not { } lineId)
        {
            return null;
        }

        LineRead read = line.Read;
        bool bare = read.Immediate.Count == 0 && read.Unanchored.Count == 0 && read.Steps.All(s => s.Commands.Count == 0 && !s.HasGap);

        // 대사 층에 없는 줄은 다음 합치기에서 보관소로 간다 — 견줄 것이 없다.
        LineCompare? compare = Composed?.DialogueLines.TryGetValue(lineId, out string? dialogue) == true
            ? LayerComposer.CompareLine(RawLine(line.File.Script.Text, read), dialogue)
            : null;

        return new LineState(compare is { Same: false } ? compare : null, bare);
    }

    /// <summary>
    /// 확인(C7) — 그 줄의 연출 층 대사를 대사 층의 새 글로 갈아 적는다. 되돌리기 한 칸이다. 다시 볼 것이 없는 줄이면 바뀌지 않는다.
    /// </summary>
    public EditOutcome Accept(LibraryLine line)
    {
        ArgumentNullException.ThrowIfNull(line);

        return StateOf(line)?.Review is { Accepted: { } accepted }
            ? Apply(line.File.Script.Path, new AcceptText(line.Read.LineId, accepted))
            : EditOutcome.Unchanged(line.File.Script.Text, line.Read, null);
    }

    /// <summary>
    /// 이 줄의 글과 그 안의 박자 — 박자를 놓을 때 보이는 것(L5). 다시 볼 줄이면 **새 글**이다(놓으면 그 줄은 확인된다 — C7).
    /// 줄 ID가 없으면 null.
    /// </summary>
    public BeatLine? BeatsOf(LibraryLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return line.Read.LineId is null ? null : BeatPlacement.Read(BeatSource(line));
    }

    /// <summary>
    /// 박자 놓기(L5) — 그 줄의 박자 하나를 글의 다른 자리로 옮긴다. 되돌리기 한 칸이다.
    /// <paramref name="position"/>은 화자를 뺀 글에서 "이 글자가 드러나기 직전"(1 ~ 글의 길이 — 길이면 글 끝).
    /// </summary>
    public EditOutcome PlaceBeat(LibraryLine line, int beat, int position)
    {
        ArgumentNullException.ThrowIfNull(line);

        if (line.Read.LineId is not { } lineId)
        {
            return EditOutcome.Refused(line.File.Script.Text, "LineId(#line:…)가 없는 줄이다 — 주소가 없어 고칠 수 없다");
        }

        return BeatPlacement.Move(BeatSource(line), beat, position) is { } moved
            ? Apply(line.File.Script.Path, new PlaceBeat(lineId, moved))
            : EditOutcome.Refused(line.File.Script.Text, "그 자리에는 박자를 놓을 수 없다 — 글 첫머리의 박자는 옮기지 않고, 글 첫머리에는 놓지 않는다");
    }

    /// <summary>
    /// 이 줄에 새 박자를 놓으면 붙을 이름(§2.5 I8 — <see cref="BeatPlacement.NextName"/>). 줄 ID가 없거나 붙일 이름이 없으면 null.
    /// </summary>
    public string? NextBeatName(LibraryLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return line.Read.LineId is null ? null : BeatPlacement.NextName(BeatSource(line), Lead(line));
    }

    /// <summary>파일과 편집 기록을 건드리지 않고, 첫 커맨드와 함께 적용할 박자 조작을 만든다.</summary>
    public (string Name, PlaceBeat Edit)? PrepareBeat(LibraryLine line, int position)
        => line.Read.LineId is { } id && BeatPlacement.Add(BeatSource(line), Lead(line), position) is { } added
            ? (added.Name, new PlaceBeat(id, added.Line)) : null;

    /// <summary>
    /// 이 줄의 빈 박자 — 묶음의 <c>&lt;&lt;at&gt;&gt;</c> · <c>&lt;&lt;gap&gt;&gt;</c>이 하나도 가리키지 않는, 글 첫머리가 아닌 박자의 이름(§2.5 I8).
    /// 줄 ID가 없으면 빈 목록.
    /// </summary>
    public IReadOnlySet<string> EmptyBeats(LibraryLine line)
    {
        ArgumentNullException.ThrowIfNull(line);

        if (BeatsOf(line) is not { } beats)
        {
            return new HashSet<string>();
        }

        string lead = Lead(line);
        return beats.Beats.Where(b => b.Movable && !BeatPlacement.IsReferenced(lead, b.Name)).Select(b => b.Name).ToHashSet();
    }

    /// <summary>
    /// 빈 박자 걷기(§2.5 I8) — 커맨드도 간격도 걸리지 않은 박자 표시를 뺀다. 글은 그대로이고 되돌리기 한 칸이다.
    /// 무엇이든 걸린 박자는 걷지 않는다 — 커맨드를 먼저 뺀다. 다시 볼 줄에서는 새 글에서 뺀다 — 그 줄은 확인된다.
    /// </summary>
    public EditOutcome RemoveBeat(LibraryLine line, int beat)
    {
        ArgumentNullException.ThrowIfNull(line);

        if (line.Read.LineId is not { } lineId)
        {
            return EditOutcome.Refused(line.File.Script.Text, "LineId(#line:…)가 없는 줄이다 — 주소가 없어 고칠 수 없다");
        }

        string source = BeatSource(line);

        if (BeatPlacement.Read(source).Beats.FirstOrDefault(b => b.Index == beat) is not { } spot)
        {
            return EditOutcome.Refused(line.File.Script.Text, "그런 박자가 없다");
        }

        if (!spot.Movable)
        {
            return EditOutcome.Refused(line.File.Script.Text, "글 첫머리의 박자는 걷지 않는다");
        }

        if (BeatPlacement.IsReferenced(Lead(line), spot.Name))
        {
            return EditOutcome.Refused(line.File.Script.Text, $"박자 {spot.Name}에는 커맨드나 간격이 걸려 있다 — 그것을 먼저 뺀다");
        }

        return BeatPlacement.Remove(source, beat) is { } removed
            ? Apply(line.File.Script.Path, new PlaceBeat(lineId, removed))
            : EditOutcome.Refused(line.File.Script.Text, "그 박자를 걷으면 글이 달라진다 — 쓰지 않았다");
    }

    /// <summary>
    /// 조작들을 하면 비게 되는 박자를 걷는 조작을 덧붙인다(docs/PLAN.md §2.22 R5) — 조작 앞에 커맨드나 간격이 걸려 있던 박자에
    /// 조작 뒤에 아무것도 걸리지 않으면(연출을 다른 글자로 옮기거나 마지막 것을 뺐다) 그 표지를 뺀다. 한 덩이(되돌리기 한 칸)로 쓸 목록이다.
    /// 처음부터 빈 박자는 건드리지 않는다. 다시 볼 줄 · 줄 ID가 없는 줄 · 받아들여지지 않는 조작은 그대로 돌려준다.
    /// </summary>
    public IReadOnlyList<LineEdit> RemovingEmptiedBeats(LibraryLine line, IReadOnlyList<LineEdit> edits)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(edits);

        if (edits.Count == 0 || line.Read.LineId is not { } lineId || StateOf(line)?.Review is not null)
        {
            return edits;
        }

        EditOutcome after = LineEditor.ApplyAll(line.File.Script.Text, edits);

        if (!after.Ok || !after.Changed || YarnLineReader.Read(after.Text, lineId) is not { } read)
        {
            return edits;
        }

        string before = Lead(line);
        string lead = after.Text.Substring(read.Block.Start, read.Block.Length);
        string original = RawLine(after.Text, read).TrimEnd('\n', '\r');
        string source = original;

        // 뒤의 박자부터 — 앞 박자의 차례가 당겨지지 않게.
        foreach (BeatSpot beat in BeatPlacement.Read(original).Beats.Where(b => b.Movable).OrderByDescending(b => b.Index))
        {
            if (BeatPlacement.IsReferenced(before, beat.Name) && !BeatPlacement.IsReferenced(lead, beat.Name)
                && BeatPlacement.Remove(source, beat.Index) is { } removed)
            {
                source = removed;
            }
        }

        return source == original ? edits : [.. edits, new PlaceBeat(lineId, source)];
    }

    // 그 줄의 커맨드 묶음의 원문 — 대사 줄은 들지 않는다.
    private static string Lead(LibraryLine line)
        => line.File.Script.Text.Substring(line.Read.Block.Start, line.Read.Block.Length);

    // 박자를 놓을 줄(줄 끝 문자 없이) — 다시 볼 줄이면 확인하면 설 줄(새 글), 아니면 연출 층의 그 줄.
    private string BeatSource(LibraryLine line)
        => StateOf(line)?.Review?.Accepted ?? RawLine(line.File.Script.Text, line.Read).TrimEnd('\n', '\r');

    /// <summary>보관소의 줄 — 대사 층에서 사라진 줄과 그 연출(C3). 층이 없으면 빈 목록.</summary>
    public IReadOnlyList<ShelfEntry> Shelved()
    {
        if (Layers is null || !Directory.Exists(Root))
        {
            return [];
        }

        try
        {
            return Directory.GetFiles(Root, "*" + LayerComposer.RetiredSuffix)
                .Order(StringComparer.Ordinal)
                .SelectMany(path => Shelf.Read(File.ReadAllText(path)).Select(line => new ShelfEntry(path, line)))
                .ToList();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>
    /// 이 줄로 옮기기(C3) — 보관한 연출을 그 줄의 묶음 뒤에 덧붙이고 보관소에서 뺀다. 두 파일이 되돌리기 한 칸이다.
    /// 묶음이 가리키는 박자가 그 줄에 없으면 표지가 줄 끝에 선다 — 박자 놓기로 다시 놓는다.
    /// </summary>
    public EditOutcome Adopt(LibraryLine target, ShelfEntry entry)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(entry);

        string path = target.File.Script.Path;

        if (target.Read.LineId is not { } lineId)
        {
            return EditOutcome.Refused(target.File.Script.Text, "LineId(#line:…)가 없는 줄이다 — 주소가 없어 고칠 수 없다");
        }

        try
        {
            FileState state = Current(path);

            if (ReadOrNull(entry.Path) is not { } before || Shelf.Read(before).All(l => l.LineId != entry.Line.LineId))
            {
                return EditOutcome.Refused(state.Editor.Text, "보관소에 그 줄이 없다 — 다시 읽는다(F5)");
            }

            if (!YarnLineReader.ReadFile(state.Editor.Text, path, Specs).TryGet(lineId, out LineRead now))
            {
                return EditOutcome.Refused(state.Editor.Text, "옮겨 붙일 줄이 대본에 없다");
            }

            (string lead, string line) = Shelf.Onto(RawLine(state.Editor.Text, now), entry.Line);
            EditOutcome outcome = state.Editor.Apply([new AdoptStaging(lineId, lead, line)]);

            if (outcome is not { Ok: true, Changed: true })
            {
                return outcome;
            }

            if (Save(state) is { } failure)
            {
                state.Editor.Undo();
                return EditOutcome.Refused(state.Editor.Text, failure);
            }

            string after = Shelf.Without(before, entry.Line.LineId);
            WriteOrRemove(entry.Path, after);

            _undo.Add(new UndoStep(path, new ShelfChange(entry.Path, before, after)));
            _redo.Clear();
            Swap(state);
            Recompose();
            return outcome;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return EditOutcome.Refused(string.Empty, $"보관소에서 옮기지 못했다 — {exception.Message}");
        }
    }

    /// <summary>
    /// 덮어쓰기(C6) — 손으로 고친 게임 yarn도 덮어 다시 합친다. 사람이 고른 때에만 부른다. 다 들어갔으면 true.
    /// </summary>
    public bool Overwrite()
    {
        if (Layers is null)
        {
            return false;
        }

        Recompose(force: true);
        Revision++;
        return ComposeProblem is null;
    }

    // 그 대사 줄의 물리 줄 — 줄 끝 문자까지.
    private static string RawLine(string text, LineRead read)
    {
        int start = read.Block.Start + read.Block.Length;
        int end = text.IndexOf('\n', start);
        return end < 0 ? text[start..] : text[start..(end + 1)];
    }

    /// <summary>합친다 — 층이 없으면 아무것도 하지 않는다. 합치기가 연출 층의 파일을 고쳤으면(대사 층이 바뀌었다) true.</summary>
    private bool Compose(bool force = false)
    {
        if (Layers is null)
        {
            return false;
        }

        try
        {
            Composed = ComposeFolder.Run(Root, Layers, force, specs: Specs);
            ComposeProblem = !Composed.Result.Ok
                ? $"합치지 못했다 — {string.Join(" · ", Composed.Result.Errors)}"
                : Composed.Files.FirstOrDefault(f => f.Change == FileChange.Held) is { } held
                    ? $"게임 yarn {held.Name}에 쓰지 않았다 — {held.Reason}. 대사는 디렉터에서, 연출은 이 툴에서 고친다"
                    : null;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Composed = null;
            ComposeProblem = $"합치지 못했다 — {exception.Message}";
        }

        _dialogue.Clear();

        foreach (string path in DialoguePaths())
        {
            _dialogue[path] = FileStamp.Of(path);
        }

        return Composed?.Files.Any(f => f.Layer != ComposeFolder.GameLayer && f.Change != FileChange.Held) == true;
    }

    // 연출 층을 고친 뒤 — 게임 yarn이 따라온다. 그 김에 대사 층의 변화가 들어왔으면 바깥의 고침처럼 다시 읽는다.
    private void Recompose(bool force = false)
    {
        if (Compose(force))
        {
            Library = Read();
            Adopt();
            Revision++;
        }
    }

    private IEnumerable<string> DialoguePaths()
    {
        if (Layers is null)
        {
            return [];
        }

        try
        {
            string folder = Layers.DialogueFolder(Root);
            return Directory.Exists(folder) ? Directory.GetFiles(folder, "*.yarn") : [];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    // 대사 층이 마지막으로 합친 뒤에 바뀌었는가 — 때 · 크기 · 파일의 집합.
    private bool DialogueStale()
    {
        if (Layers is null)
        {
            return false;
        }

        List<string> paths = DialoguePaths().ToList();
        return paths.Count != _dialogue.Count || paths.Any(p => !_dialogue.TryGetValue(p, out FileStamp stamp) || stamp != FileStamp.Of(p));
    }

    // 이 대본을 이루는 디스크의 파일 — 대본과 진행 파일. 읽는 쪽(ScriptLibrary)과 같은 것을 센다.
    private IEnumerable<string> DiskPaths()
        => Directory.Exists(Root)
            ? ScriptSet.Open(Root).Paths.Concat(ScriptLibrary.ProgressionPaths(Root, ProgressionFolder))
            : Library.SourcePaths;

    /// <summary>이 줄이 연 뒤로 고쳐졌는가 — 그 줄의 커맨드 묶음이 처음 읽은 것과 다르다.</summary>
    public bool IsEdited(LibraryLine line) => Original(line) is { } original && !Block(original.Text, original.Line).SequenceEqual(Block(line.File.Script.Text, line.Read));

    /// <summary>
    /// 이 줄을 처음 읽었을 때의 모습(그 파일의 글과 줄) — 고치기 전과 맞대어 볼 때 쓴다.
    /// 그때 이 줄이 없었으면(LineId가 없거나 바깥에서 새로 생겼다) null.
    /// </summary>
    public (string Text, LineRead Line)? Original(LibraryLine line)
    {
        ArgumentNullException.ThrowIfNull(line);

        return line.Read.LineId is not null
            && _files.TryGetValue(line.File.Script.Path, out FileState? state)
            && state.OriginalRead.TryGet(line.Read.LineId, out LineRead original)
                ? (state.Original, original)
                : null;
    }

    private static ReadOnlySpan<char> Block(string text, LineRead line) => text.AsSpan(line.Block.Start, line.Block.Length);

    private bool Step(List<UndoStep> from, List<UndoStep> to, bool undo)
    {
        while (from.Count > 0)
        {
            UndoStep step = from[^1];
            from.RemoveAt(from.Count - 1);

            // 보관소 파일이 바깥에서 바뀌었으면(우리가 쓴 글이 아니다) 그 칸은 건너뛴다 — 덮어쓰지 않는다.
            if (step.Shelf is { } shelf)
            {
                try
                {
                    // 없는 파일과 빈 파일은 같게 본다 — 비운 보관소는 합치기가 걷는다.
                    if ((ReadOrNull(shelf.Path) ?? string.Empty) != ((undo ? shelf.After : shelf.Before) ?? string.Empty))
                    {
                        continue;
                    }
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    continue;
                }
            }

            FileState? state = null;

            if (step.Yarn is { } path)
            {
                try
                {
                    state = Current(path);
                }
                catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
                {
                    continue;
                }

                // 바깥에서 바뀐 파일은 Current가 되돌리기를 비웠다 — 그 칸은 건너뛴다.
                if (!(undo ? state.Editor.Undo() : state.Editor.Redo()))
                {
                    continue;
                }

                if (Save(state) is not null)
                {
                    Forget(path);
                    return false;
                }
            }

            try
            {
                if (step.Shelf is { } change)
                {
                    if (undo)
                    {
                        Restore(change);
                    }
                    else
                    {
                        WriteOrRemove(change.Path, change.After);
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return false;
            }

            to.Add(step);

            if (state is not null)
            {
                Swap(state);
                Recompose();
            }
            else
            {
                Revision++;
            }

            return true;
        }

        return false;
    }

    /// <summary>그 파일의 지금 상태 — 디스크의 글이 우리가 마지막에 쓴 것과 다르면 디스크에서 다시 시작한다.</summary>
    private FileState Current(string path)
    {
        // 쓰기 앞에서는 언제나 글을 읽어 견준다 — 때와 크기가 같아도 글이 다를 수 있고, 틀리면 바깥의 고침을 덮어쓴다.
        ScriptFile disk = ScriptFile.Load(path);
        _stamps[path] = FileStamp.Of(path);

        if (_files.TryGetValue(path, out FileState? state) && state.Editor.Text == disk.Text)
        {
            return state;
        }

        // 바깥에서 바뀌었다 — 그 파일의 되돌리기를 비우고 디스크의 글을 읽은 대본으로 삼는다.
        Forget(path);
        state = new FileState(disk, Specs);
        _files[path] = state;
        Library = Library.WithFile(new LibraryFile(disk, state.OriginalRead));
        Revision++;
        return state;
    }

    private void Forget(string path)
    {
        _files.Remove(path);
        _undo.RemoveAll(step => step.Yarn == path);
        _redo.RemoveAll(step => step.Yarn == path);
    }

    private string? Save(FileState state)
    {
        try
        {
            state.Script.Save(state.Editor.Text);
            _stamps[state.Script.Path] = FileStamp.Of(state.Script.Path);
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return $"파일에 쓰지 못했다 — {exception.Message}";
        }
    }

    // 고친 파일 하나만 다시 읽어 대본에 갈아 끼운다 — 폴더를 다시 읽지 않는다.
    private void Swap(FileState state)
    {
        string text = state.Editor.Text;
        Library = Library.WithFile(new LibraryFile(state.Script.WithText(text), YarnLineReader.ReadFile(text, state.Script.Path, Specs)));
        Revision++;
    }

    // 디스크의 파일이 우리가 아는 것과 달라졌는가 — 때 · 크기 · 파일의 집합.
    private bool Stale()
    {
        try
        {
            HashSet<string> known = Library.SourcePaths.ToHashSet(StringComparer.Ordinal);

            if (Directory.Exists(Root))
            {
                HashSet<string> disk = DiskPaths().ToHashSet(StringComparer.Ordinal);

                // 읽지 못해 건너뛴 파일은 아는 집합에 없다 — 그 수가 달라졌을 때만 다시 읽는다.
                if (disk.Count != _stamps.Count || !disk.SetEquals(_stamps.Keys))
                {
                    return true;
                }
            }

            return known.Any(path => !_stamps.TryGetValue(path, out FileStamp stamp) || stamp != FileStamp.Of(path));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    // 읽은 대본을 받아들인다 — 처음 보는 파일은 지금의 글이 "처음 읽은 것"이고,
    // 우리가 쓴 것과 다른 글이 디스크에 있으면 바깥에서 바뀐 것이다(그 파일의 되돌리기를 비운다).
    private void Adopt()
    {
        foreach (LibraryFile file in Library.Files)
        {
            string path = file.Script.Path;

            if (_files.TryGetValue(path, out FileState? state) && state.Editor.Text == file.Script.Text)
            {
                continue;
            }

            Forget(path);
            _files[path] = new FileState(file.Script, Specs, file.Read);
        }

        _stamps.Clear();

        foreach (string path in DiskPaths().ToList())
        {
            _stamps[path] = FileStamp.Of(path);
        }
    }

    /// <summary>되돌리기 한 칸 — 대본의 조작 하나(한 덩이)와, 그것이 보관소에서 옮긴 것이면 보관소 파일의 고침.</summary>
    private sealed record UndoStep(string? Yarn, ShelfChange? Shelf);

    /// <summary>대본 곁의 파일(보관소)의 고침 — 앞의 글이 null이면 그때 파일이 없었다.</summary>
    private sealed record ShelfChange(string Path, string? Before, string After);

    /// <summary>파일의 때와 크기 — 글을 읽지 않고 "바뀌었는가"를 가리는 표.</summary>
    private readonly record struct FileStamp(DateTime WrittenUtc, long Length)
    {
        public static FileStamp Of(string path)
        {
            FileInfo info = new(path);
            return info.Exists ? new FileStamp(info.LastWriteTimeUtc, info.Length) : default;
        }
    }

    private sealed class FileState
    {
        public FileState(ScriptFile script, StageCommandSpecTable specs, YarnFileRead? read = null)
        {
            Script = script;
            Editor = new StagingEditor(script.Text, specs);
            Original = script.Text;
            OriginalRead = read ?? YarnLineReader.ReadFile(script.Text, script.Path, specs);
        }

        public ScriptFile Script { get; }

        public StagingEditor Editor { get; }

        /// <summary>이 파일을 처음 읽은(또는 바깥에서 바뀐 뒤 다시 읽은) 글 — 고친 줄을 가리는 기준.</summary>
        public string Original { get; }

        public YarnFileRead OriginalRead { get; }
    }
}
