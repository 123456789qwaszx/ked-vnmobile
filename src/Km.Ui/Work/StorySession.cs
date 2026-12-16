using Ked.Presentation.Core;
using St.Authoring.Editing;
using Vn.Authoring.Chapters;
using Vn.Authoring.Editing;
using Vn.Authoring.Model;
using Vn.Authoring.Script;
using Vn.Authoring.Serialization;
using VnProjectFolder = Vn.Authoring.Serialization.ProjectFolder;

namespace Km.Ui.Work;

public sealed record TocEpisode(string ChapterId, string EpisodeId, string Title, bool Home, IReadOnlyList<string> BranchTitles);
public sealed record TocScene(string SceneId, string Name, IReadOnlyList<TocEpisode> Episodes);
public sealed record TocChapter(string ChapterId, string Name, IReadOnlyList<TocScene> Scenes);

/// <summary>에피소드에 딸린 카드 하나. 에피소드의 카드가 먼저, 거기서 부르는 분기 카드가 부르는 차례로 뒤따른다.</summary>
public sealed record CardRef(string CardId, string Label, bool IsBranch, bool Guarded);

public sealed record ScriptRow(string CardId, string LineId, string Speaker, string Text);

/// <summary>연출 쪽에서 본 그 줄. 연출이 붙어 있는지와 「다시 볼 것」 딱지.</summary>
public sealed record LineMark(bool HasStaging, string? Badge);

public enum SaveState { Saved, Failed, ChangedOutside }
public sealed record SaveResult(SaveState State, string? Problem);

/// <summary>
/// 열어 둔 이야기 하나. 들여온 도메인을 폰의 화면이 쓰기 좋은 꼴로 감싼다. 화면을 모른다.
///
/// 차례는 Story Director와 같다: 고친다(ProjectEditor) → 저장한다(ProjectStore.Save) → 내보낸다(ExportAll · Deliver) → 합친다.
/// 다른 것은 때다. 저장은 멈출 때마다, 내보내기와 합치기는 그 줄을 떠날 때 한다 (결정 D9).
/// 합치기는 연출 쪽 세션(EditSession)의 Refresh가 한다 — 연출 화면과 같은 세션을 써야 되돌리기와 딱지가 어긋나지 않는다.
/// </summary>
public sealed class StorySession
{
    readonly ChapterExportService _export = new();   // 장마다의 검사를 기억한다. 하나를 계속 쓴다.
    readonly SemaphoreSlim _exportGate = new(1, 1);
    ProjectDiskStamp _stamp;
    bool _dirty;
    Dictionary<string, LineMark> _marks = [];

    public ProjectEntry ProjectEntry { get; }
    public StoryEntry Story { get; }
    public string Manifest { get; }
    public ProjectEditor Editor { get; }
    public StoryProject Project => Editor.Project;
    /// <summary>연출 층이 없는 이야기면 null.</summary>
    public EditSession? Staging { get; private set; }
    public string? StagingProblem { get; private set; }
    public bool Dirty => _dirty;
    public string Title => string.IsNullOrWhiteSpace(Project.Title) ? Story.Name : Project.Title;

    /// <summary>합치기가 끝나 딱지가 바뀌었을 수 있다.</summary>
    public event Action? Merged;

    StorySession(ProjectEntry project, StoryEntry story, string manifest, StoryProject loaded)
    {
        ProjectEntry = project;
        Story = story;
        Manifest = manifest;
        Editor = new ProjectEditor(loaded);
        Editor.Changed += (_, _) => _dirty = true;
        _stamp = ProjectDiskStamp.Read(manifest);
        OpenStaging();
    }

    public static StorySession Open(ProjectEntry project, StoryEntry story)
    {
        var found = VnProjectFolder.Find(story.Folder);
        if (!found.IsFound) throw new IOException(found.Problem);
        var loaded = ProjectStore.Load(found.ManifestPath!);
        return new StorySession(project, story, loaded.ManifestPath, loaded.Project);
    }

    string StagingFolder => Path.Combine(Story.Folder, "staging");

    void OpenStaging()
    {
        try
        {
            if (!Directory.Exists(StagingFolder)) return;
            Staging = EditSession.Open(StagingFolder);
            StagingProblem = Staging.ComposeProblem;
            ReadMarks();
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Staging = null;
            StagingProblem = e.Message;
        }
    }

    // ── 목차 ──
    public IReadOnlyList<TocChapter> Toc()
    {
        var chapters = new List<TocChapter>();
        foreach (var chapter in Project.Chapters.OrderBy(c => c.ChapterId, StringComparer.OrdinalIgnoreCase))
        {
            var homes = ChapterBranchCards.HomesOf(Project, chapter.ChapterId);
            var scenes = new List<TocScene>();
            foreach (var scene in ChapterSceneGrouping.Of(chapter.ToGraphModel(chapter.ChapterId)))
            {
                var episodes = scene.Episodes.Select(e => new TocEpisode(chapter.ChapterId, e.EpisodeId, e.ShownTitle,
                    string.Equals(scene.RootEpisodeId, e.EpisodeId, StringComparison.Ordinal),
                    [.. homes.Where(h => h.EpisodeId == e.EpisodeId).Select(h => EpisodeNaming.BranchTitleOf(h.Card))])).ToList();
                scenes.Add(new TocScene(scene.SceneId, scene.DisplayName, episodes));
            }
            chapters.Add(new TocChapter(chapter.ChapterId, chapter.ShownName, scenes));
        }
        return chapters;
    }

    public TocEpisode? FirstEpisode() => Toc().SelectMany(c => c.Scenes).SelectMany(s => s.Episodes).FirstOrDefault();

    public TocEpisode? FindEpisode(string? chapterId, string? episodeId) =>
        Toc().SelectMany(c => c.Scenes).SelectMany(s => s.Episodes).FirstOrDefault(e => e.ChapterId == chapterId && e.EpisodeId == episodeId);

    /// <summary>「1장 › 장면 › 에피소드 · n번째 줄」. 목록과 「쓰던 곳」에 보인다.</summary>
    public string Where(string chapterId, string episodeId, string? lineId)
    {
        foreach (var chapter in Toc())
            foreach (var scene in chapter.Scenes)
                foreach (var episode in scene.Episodes)
                {
                    if (chapter.ChapterId != chapterId || episode.EpisodeId != episodeId) continue;
                    var label = $"{chapter.Name} › {scene.Name} › {episode.Title}";
                    if (lineId is null) return label;
                    var number = 0;
                    foreach (var card in Cards(chapterId, episodeId))
                        foreach (var row in Rows(card.CardId))
                        {
                            number++;
                            if (row.LineId == lineId) return $"{label} · {number}번째 줄";
                        }
                    return label;
                }
        return episodeId;
    }

    // ── 카드와 줄 ──
    public IReadOnlyList<CardRef> Cards(string chapterId, string episodeId)
    {
        var cards = new List<CardRef>();
        if (EpisodeNaming.CardFor(Project, chapterId, episodeId) is not { } main) return cards;
        cards.Add(new CardRef(main.Id, EpisodeNaming.ShownNameOf(Project, main), false, false));
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in main.Script.ActiveLines)
            foreach (var target in main.FindExtension(line.Id)?.DetourTargetNodeIds ?? [])
                if (Project.FindDialogue(target) is { IsBranchCard: true } branch && seen.Add(branch.Id))
                    cards.Add(new CardRef(branch.Id, "⑂ " + EpisodeNaming.BranchTitleOf(branch), true, BranchEntryCondition.IsGuarded(Project, branch.Id)));
        return cards;
    }

    public IReadOnlyList<ScriptRow> Rows(string cardId)
    {
        if (Project.FindDialogue(cardId) is not { } card) return [];
        return [.. card.Script.ActiveLines.Select(l => { var t = card.Script.Text(l.Id); return new ScriptRow(cardId, l.Id, t.Speaker, t.Text); })];
    }

    public LineMark Mark(string lineId) => _marks.GetValueOrDefault(lineId) ?? new LineMark(false, null);
    public int ReviewCount => _marks.Values.Count(m => m.Badge is not null);

    // ── 고치기 ──
    /// <summary>글과 화자를 바꾼다. 못 받는 글자가 있으면 까닭을 돌려준다. 바뀌면 되돌리기 한 칸이다.</summary>
    public string? SetLine(string cardId, string lineId, string speaker, string text) => Editor.SetScriptLineText(cardId, lineId, speaker, text);

    /// <summary><paramref name="lineId"/> 바로 아래에 빈 줄을 세운다. 새 줄의 ID.</summary>
    public string InsertBelow(string cardId, string lineId)
    {
        var card = Project.FindDialogue(cardId) ?? throw new InvalidOperationException("카드가 없다");
        var at = card.Script.Lines.FindIndex(l => l.Id == lineId) + 1;
        return Editor.InsertScriptLine(cardId, at <= 0 ? null : at).Id;
    }

    /// <summary>줄을 지운다. 되살리는 길은 되돌리기뿐이다. 조건이 걸린 분기 카드의 첫 줄은 지우지 않는다.</summary>
    public string? Retire(string cardId, string lineId)
    {
        if (BranchEntryCondition.IsGuarded(Project, cardId) && Rows(cardId).FirstOrDefault()?.LineId == lineId)
            return "이 분기 카드의 첫 줄에는 들어오는 조건이 걸려 있어 지울 수 없다.";
        if (Rows(cardId).Count <= 1) return "카드의 마지막 줄은 지우지 않는다. 글을 비워 둔다.";
        Editor.RetireScriptLine(cardId, lineId);
        return null;
    }

    // ── 글 서식 ──
    /// <summary>그 줄의 작가용 글 서식. 자리는 대사 글의 글자 자리다. 게임에는 나가지 않는다.</summary>
    public IReadOnlyList<WriterSpan> Marks(string cardId, string lineId) =>
        Project.FindDialogue(cardId)?.WriterMarks.GetValueOrDefault(lineId) ?? [];

    /// <summary>
    /// 고른 글자에 모양 하나를 입힌다. 굵게 · 기울임 · 취소선은 고른 글자가 모두 그 모양이면 끄고 아니면 켠다(도메인이 가른다).
    /// 되돌리기 한 칸이다.
    /// </summary>
    public void ApplyStyle(string cardId, string lineId, int start, int length, WriterStyleChange change) =>
        Editor.ApplyWriterStyle(cardId, [new WriterRange(lineId, start, length)], change);

    /// <summary>
    /// 고른 글자의 서식을 모두 걷는다. 걷을 것이 있었으면 true.
    /// 도메인에는 한 번에 걷는 길이 없어 모양마다 따로 걷는다 — 되돌리기는 걷은 모양의 수만큼이다.
    /// </summary>
    public bool ClearStyle(string cardId, string lineId, int start, int length)
    {
        if (Project.FindDialogue(cardId) is not { } card) return false;
        var size = card.Script.Text(lineId).Text.Length;
        var before = Marks(cardId, lineId).ToList();
        foreach (var kind in new[] { WriterStyleKind.Bold, WriterStyleKind.Italic, WriterStyleKind.Strike })
        {
            var now = Marks(cardId, lineId);
            var looks = WriterMarkMath.Expand(now, size);
            if (!Enumerable.Range(start, Math.Max(0, Math.Min(start + length, size) - start)).Any(i => WriterMarkMath.Has(looks[i], kind))) continue;
            // 켜고 끄기는 "모두 켜져 있으면 끈다"다 — 일부만 켜져 있으면 한 번 눌러 모두 켠 뒤에 끈다.
            if (!WriterMarkMath.IsAll(now, size, start, start + length, look => WriterMarkMath.Has(look, kind)))
                ApplyStyle(cardId, lineId, start, length, WriterStyleChange.Toggle(kind));
            ApplyStyle(cardId, lineId, start, length, WriterStyleChange.Toggle(kind));
        }
        foreach (var kind in new[] { WriterStyleKind.Color, WriterStyleKind.Fill, WriterStyleKind.Font, WriterStyleKind.Size })
            ApplyStyle(cardId, lineId, start, length, new WriterStyleChange(kind));
        return !before.SequenceEqual(Marks(cardId, lineId));
    }

    public bool CanUndo => Editor.CanUndo;
    public bool CanRedo => Editor.CanRedo;
    public void Undo() => Editor.Undo();
    public void Redo() => Editor.Redo();

    public IReadOnlyList<string> Speakers => [.. Project.Speakers.Select(s => s.Name)];
    public IReadOnlyList<string> UnlistedSpeakerNames => [.. UnlistedSpeakers.Of(Project).Select(e => e.Name)];

    // ── 저장 ──
    /// <summary>기기에 적는다. 다른 곳이 그 사이에 파일을 바꿨으면 덮지 않는다.</summary>
    public SaveResult Save(bool overwrite = false)
    {
        if (!_dirty) return new SaveResult(SaveState.Saved, null);
        try
        {
            if (!overwrite && ProjectDiskStamp.Read(Manifest).ChangedFrom(_stamp) is { Count: > 0 } changed)
                return new SaveResult(SaveState.ChangedOutside, string.Join(", ", changed));
            ProjectStore.Save(Manifest, Editor.Project);
            _stamp = ProjectDiskStamp.Read(Manifest);
            _dirty = false;
            return new SaveResult(SaveState.Saved, null);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return new SaveResult(SaveState.Failed, e.Message);
        }
    }

    // ── 내보내고 합치기 ──
    /// <summary>
    /// 저장된 것을 내보내고(진행 JSON · 대사 Yarn) 게임 폴더로 보낸 뒤 연출과 합친다. 저장부터 한다.
    /// 내보내기는 디스크에서 따로 읽은 사본으로 뒤에서 돈다 — 그 사이에 글을 계속 쳐도 서로 건드리지 않는다.
    /// 합치기(연출 쪽 세션의 Refresh)는 부른 쪽의 스레드에서 돈다.
    /// </summary>
    public async Task<string?> MergeAsync()
    {
        var saved = Save();
        if (saved.State != SaveState.Saved) return saved.Problem ?? "저장하지 못했다";
        string? notice;
        await _exportGate.WaitAsync();
        try
        {
            notice = await Task.Run(() =>
            {
                var copy = ProjectStore.Load(Manifest).Project;
                var entries = copy.Chapters
                    .Select(c => new ChapterEntry(c.ChapterId, c.ToGraphModel(c.ChapterId), ChapterBranchCards.HomesOf(copy, c.ChapterId)))
                    .OrderBy(e => e.ChapterId, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                var run = _export.ExportAll(entries, Manifest, copy);
                run = run with { Delivery = ExportDelivery.Deliver(Manifest, ExportDestinations.LoadBeside(Manifest)) };
                return run.Notice;
            });
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return e.Message;
        }
        finally
        {
            _exportGate.Release();
        }
        RefreshStaging();
        Merged?.Invoke();
        return notice ?? StagingProblem;
    }

    /// <summary>돌고 있는 내보내기가 끝나기를 기다린다.</summary>
    public async Task SettleAsync()
    {
        await _exportGate.WaitAsync();
        _exportGate.Release();
    }

    /// <summary>연출 쪽이 대사 층의 바뀐 것을 읽고 합친다. 딱지를 다시 읽는다.</summary>
    public void RefreshStaging()
    {
        if (Staging is null) { OpenStaging(); return; }
        try
        {
            Staging.Refresh();
            StagingProblem = Staging.ComposeProblem;
            ReadMarks();
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            StagingProblem = e.Message;
        }
    }

    /// <summary>연출 화면이 연출을 고쳤다. 대본의 점과 딱지를 다시 읽는다.</summary>
    public void NoteStagingChanged()
    {
        StagingProblem = Staging?.ComposeProblem;
        ReadMarks();
        Merged?.Invoke();
    }

    void ReadMarks()
    {
        var marks = new Dictionary<string, LineMark>(StringComparer.Ordinal);
        if (Staging is { } session)
        {
            foreach (var place in session.Library.StoryLines)
            {
                if (place.Line.Id is not { } id) continue;
                var staged = place.Line.Read.Steps.SelectMany(s => s.Commands).Any(c => c.Spec is { } spec && CommandKinds.IsDirectorKind(spec.Kind));
                var state = session.StateOf(place.Line);
                var badge = state?.Review is null ? null : state.BeatsMoved ? "다시 볼 것 · 박자" : "다시 볼 것";
                marks[id] = new LineMark(staged, badge);
            }
        }
        _marks = marks;
    }
}
