using System.Diagnostics;
using System.IO.Compression;
using St.Authoring.Editing;
using Vn.Authoring.Chapters;
using Vn.Authoring.Composing;
using Vn.Authoring.Editing;
using Vn.Authoring.Model;
using Vn.Authoring.Serialization;
using VnKedProject = Vn.Authoring.Serialization.KedProject;
using VnProjectFolder = Vn.Authoring.Serialization.ProjectFolder;

namespace Km.Ui.Domain;

public sealed record DomainLine(string ChapterId, string EpisodeId, string EpisodeTitle, string CardId, string LineId, int Number, string Speaker, string Text)
{
    /// <summary>합친 뒤 연출 쪽이 붙인 딱지. 「다시 볼 것」, 「다시 볼 것 · 박자」, 없으면 null.</summary>
    public string? Badge { get; init; }
}

public sealed record DomainOpen(string Name, int Chapters, int Episodes, IReadOnlyList<DomainLine> Lines, long LoadMs, long ReviewMs, string? ReviewProblem);

public sealed record DomainSave(long SaveMs, long ExportMs, long DeliverMs, long ComposeMs, string? ExportNotice, string? ComposeMessage, bool ComposeOk);

/// <summary>
/// P3 — 들여온 도메인으로 견본 프로젝트를 열고 · 한 줄을 고쳐 저장하고 · 합친다.
/// Story Director가 저장할 때 하는 차례를 그대로 따른다: 저장 → 진행 JSON과 대사 Yarn 내보내기 → 게임 폴더로 보내기 → 합치기.
/// 화면을 모른다.
/// </summary>
public sealed class DomainProbe
{
    public const string StoryName = "dune_bazaar";

    public static string ProjectsRoot => Path.Combine(AppInfo.DataDir, "projects");
    public static string SampleRoot => Path.Combine(ProjectsRoot, "sample-project");
    public static string StoryFolder => Path.Combine(SampleRoot, "stories", StoryName);
    public static string StagingFolder => Path.Combine(StoryFolder, "staging");

    StoryProject? _project;
    string? _manifest;

    /// <summary>앱에 넣어 둔 견본을 저장 자리에 푼다. 이미 있으면 두고, <paramref name="fresh"/>면 지우고 다시 푼다.</summary>
    public static long ExtractSample(bool fresh)
    {
        var watch = Stopwatch.StartNew();
        if (fresh && Directory.Exists(SampleRoot)) Directory.Delete(SampleRoot, recursive: true);
        if (!File.Exists(Path.Combine(SampleRoot, "ked-project.json"))) ExtractSampleTo(SampleRoot);
        return watch.ElapsedMilliseconds;
    }

    /// <summary>앱에 넣어 둔 견본을 <paramref name="folder"/>에 푼다.</summary>
    public static void ExtractSampleTo(string folder)
    {
        using var zip = typeof(DomainProbe).Assembly.GetManifestResourceStream("sample-project.zip")
            ?? throw new FileNotFoundException("앱 안에 견본이 없다 (sample-project.zip)");
        Directory.CreateDirectory(folder);
        new ZipArchive(zip, ZipArchiveMode.Read).ExtractToDirectory(folder, overwriteFiles: true);
    }

    public DomainOpen Open()
    {
        var watch = Stopwatch.StartNew();
        var found = VnProjectFolder.Find(StoryFolder);
        if (!found.IsFound) throw new IOException(found.Problem);
        var loaded = ProjectStore.Load(found.ManifestPath!);
        _project = loaded.Project;
        _manifest = loaded.ManifestPath;

        var lines = new List<DomainLine>();
        var episodes = 0;
        foreach (var chapter in _project.Chapters)
        {
            foreach (var episode in chapter.Episodes)
            {
                episodes++;
                if (EpisodeNaming.CardFor(_project, chapter.ChapterId, episode.EpisodeId) is not { } card) continue;
                var number = 0;
                foreach (var line in card.Script.ActiveLines)
                {
                    var text = card.Script.Text(line.Id);
                    lines.Add(new DomainLine(chapter.ChapterId, episode.EpisodeId, episode.ShownTitle, card.Id, line.Id, ++number, text.Speaker, text.Text));
                }
            }
        }
        var loadMs = watch.ElapsedMilliseconds;

        // 연출 쪽에서 본 딱지. 여는 것만으로 합치기가 한 번 돈다(EditSession.Open).
        watch.Restart();
        string? problem = null;
        try
        {
            if (Directory.Exists(StagingFolder))
            {
                var session = EditSession.Open(StagingFolder);
                problem = session.ComposeProblem;
                var badges = new Dictionary<string, string>();
                foreach (var place in session.Library.StoryLines)
                {
                    var state = session.StateOf(place.Line);
                    if (state?.Review is not null && place.Line.Id is { } id) badges[id] = state.BeatsMoved ? "다시 볼 것 · 박자" : "다시 볼 것";
                }
                for (var i = 0; i < lines.Count; i++)
                    if (badges.TryGetValue(lines[i].LineId, out var badge)) lines[i] = lines[i] with { Badge = badge };
            }
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            problem = e.Message;
        }
        // 런처의 도메인으로 같은 폴더를 프로젝트로 읽는다. 폰의 첫 화면(프로젝트 목록)이 쓸 것이다.
        var name = Kl.Core.KedProject.Read(SampleRoot).Project?.Name ?? "?";
        return new DomainOpen(name, _project.Chapters.Count, episodes, lines, loadMs, watch.ElapsedMilliseconds, problem);
    }

    /// <summary>한 줄의 글을 바꾸고 Story Director의 저장과 같은 차례를 밟는다.</summary>
    public DomainSave SaveLine(DomainLine line, string newText)
    {
        if (_project is null || _manifest is null) throw new InvalidOperationException("먼저 연다");
        var editor = new ProjectEditor(_project);
        if (editor.SetScriptLineText(line.CardId, line.LineId, line.Speaker, newText) is { } refusal) throw new InvalidDataException(refusal);

        var watch = Stopwatch.StartNew();
        ProjectStore.Save(_manifest, editor.Project);
        var saveMs = watch.ElapsedMilliseconds;

        watch.Restart();
        var entries = editor.Project.Chapters
            .Select(c => new ChapterEntry(c.ChapterId, c.ToGraphModel(c.ChapterId), ChapterBranchCards.HomesOf(editor.Project, c.ChapterId)))
            .OrderBy(e => e.ChapterId, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var run = new ChapterExportService().ExportAll(entries, _manifest, editor.Project);
        var exportMs = watch.ElapsedMilliseconds;

        watch.Restart();
        run = run with { Delivery = ExportDelivery.Deliver(_manifest, ExportDestinations.LoadBeside(_manifest)) };
        var deliverMs = watch.ElapsedMilliseconds;

        watch.Restart();
        ComposeCall? composed = VnKedProject.StoryOf(_manifest) is { HasStaging: true } story ? new StComposer(new InProcessStOutside()).Compose(story) : null;
        var composeMs = watch.ElapsedMilliseconds;

        _project = editor.Project;
        return new DomainSave(saveMs, exportMs, deliverMs, composeMs, run.Notice, composed?.Message, composed?.Ok ?? false);
    }
}
