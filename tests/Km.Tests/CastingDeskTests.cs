using Kl.Core;
using Km.Ui.Work;

namespace Km.Tests;

/// <summary>본 제작 5단계 — 배정. 런처의 도메인을 폰의 저장 자리에서 부른다. 견본으로 PC에서 본다.</summary>
public class CastingDeskTests
{
    internal static ProjectEntry Sample()
    {
        TestApp.FreshDataDir();
        return Workspace.AddSample();
    }

    /// <summary>
    /// 연출 층이 아직 없는 작품의 꼴로 만든다: 연출 원고를 걷고, 게임 폴더의 대본을 내보낸 대사 그대로로 둔다
    /// (연출 층이 없을 때 PC의 Story Director가 그렇게 둔다).
    /// </summary>
    internal static void StripStaging(ProjectEntry project)
    {
        var story = project.Stories[0];
        var staging = Path.Combine(story.Folder, "staging");
        foreach (var file in Directory.GetFiles(staging)) File.Delete(file);
        var game = Path.Combine(project.Folder, "game", "story", story.Name);
        foreach (var file in Directory.GetFiles(Path.Combine(story.Folder, "exported", "yarn"), "*.yarn"))
            File.Copy(file, Path.Combine(game, Path.GetFileName(file)), overwrite: true);
    }

    [Fact]
    public void 견본의_배정할_자리와_고를_재료를_읽는다()
    {
        var project = Sample();
        var desk = new CastingDesk();
        var (plan, problem) = desk.Load(project.Folder, project.Stories[0].Name);
        Assert.True(plan is not null, problem);
        Assert.True(CastingDesk.CanCompose);

        var speakers = plan!.Fields.Where(f => f.Kind == CastingKind.Portrait).Select(f => f.Label).ToList();
        Assert.Contains("마루", speakers);
        Assert.Contains("다인", speakers);
        Assert.Equal(plan.Fields.Count(f => f.Kind == CastingKind.Background), plan.Fields.Count(f => f.Kind == CastingKind.Music));
        Assert.Contains(plan.Options, o => o.Kind == CastingKind.Portrait && o.Path.StartsWith("assets/portraits/maru/"));
        Assert.Contains(plan.Options, o => o.Kind == CastingKind.Background);
        Assert.True(plan.HasDialogue);

        var rows = CastingDesk.Rows(plan);
        Assert.Equal(plan.Fields.Count, rows.Count);
        var maru = plan.Fields.First(f => f.Label == "마루");
        Assert.All(CastingDesk.OptionsFor(plan, maru), o => Assert.Equal(CastingKind.Portrait, o.Kind));
        // 그 화자의 인물이 앞에 선다.
        if (maru.Detail.Length > 0) Assert.StartsWith($"assets/portraits/{maru.Detail}/", CastingDesk.OptionsFor(plan, maru)[0].Path);
    }

    [Fact]
    public void 배정만_저장하면_배정표가_남고_연출은_그대로다()
    {
        var project = Sample();
        var story = project.Stories[0];
        var desk = new CastingDesk();
        var plan = desk.Load(project.Folder, story.Name).Plan!;
        var maru = plan.Fields.First(f => f.Label == "마루");
        var face = CastingDesk.OptionsFor(plan, maru).First(o => o.Path.StartsWith("assets/portraits/maru/"));
        var staging = Directory.GetFiles(Path.Combine(story.Folder, "staging"), "*.yarn").ToDictionary(f => f, File.ReadAllText);

        var result = desk.Save(plan, new Dictionary<string, CastingOption> { [maru.Key] = face }, draft: false);
        Assert.Null(result.Problem);
        Assert.True(File.Exists(Path.Combine(story.Folder, "casting.json")));
        Assert.All(staging, pair => Assert.Equal(pair.Value, File.ReadAllText(pair.Key)));

        var again = desk.Load(project.Folder, story.Name).Plan!;
        Assert.Equal(face.Path, again.Saved[maru.Key]);
        Assert.Equal(face, CastingDesk.Rows(again).First(r => r.Field.Key == maru.Key).Picked);
        Assert.Equal(DraftState.Pending, again.State);

        // 옛 판으로 저장하려 하면 거절한다 — 그 사이에 배정표가 바뀌었다.
        Assert.NotNull(desk.Save(plan, new Dictionary<string, CastingOption>(), draft: false).Problem);
    }

    [Fact]
    public void 손으로_지은_연출이_있는_작품에는_초안을_덮지_않는다()
    {
        var project = Sample();
        var story = project.Stories[0];
        var desk = new CastingDesk();
        var plan = desk.Load(project.Folder, story.Name).Plan!;
        var maru = plan.Fields.First(f => f.Label == "마루");
        var face = CastingDesk.OptionsFor(plan, maru).First(o => o.Path.StartsWith("assets/portraits/maru/"));
        var staging = Directory.GetFiles(Path.Combine(story.Folder, "staging"), "*.yarn").ToDictionary(f => f, File.ReadAllText);

        var result = desk.Save(plan, new Dictionary<string, CastingOption> { [maru.Key] = face }, draft: true);
        Assert.NotNull(result.Problem);
        Assert.All(staging, pair => Assert.Equal(pair.Value, File.ReadAllText(pair.Key)));
        Assert.False(File.Exists(Path.Combine(story.Folder, "casting.json")));
    }

    [Fact]
    public void 연출이_없는_작품에_초안을_넣으면_연출_층과_게임_대본이_선다()
    {
        var project = Sample();
        var story = project.Stories[0];
        StripStaging(project);
        var desk = new CastingDesk();
        var (plan, problem) = desk.Load(project.Folder, story.Name);
        Assert.True(plan is not null, problem);

        var picks = new Dictionary<string, CastingOption>();
        foreach (var field in plan!.Fields.Where(f => f.Kind == CastingKind.Portrait && f.Label is "마루" or "다인"))
            picks[field.Key] = CastingDesk.OptionsFor(plan, field).First(o => o.Path.Contains("/" + (field.Label == "마루" ? "maru" : "dain") + "/"));
        var scene = plan.Fields.First(f => f.Kind == CastingKind.Background);
        picks[scene.Key] = CastingDesk.OptionsFor(plan, scene).First();

        var result = desk.Save(plan, picks, draft: true);
        Assert.Null(result.Problem);
        Assert.True(result.Scenes > 0);

        var staged = Directory.GetFiles(Path.Combine(story.Folder, "staging"), "*.yarn");
        Assert.Equal(result.Scenes, staged.Length);
        Assert.Contains(staged, f => File.ReadAllText(f).Contains("<<at start cast s1 maru "));
        var game = Directory.GetFiles(Path.Combine(project.Folder, "game", "story", story.Name), "*.yarn");
        Assert.Contains(game, f => File.ReadAllText(f).Contains("cast s1 maru "));
        Assert.Contains(game, f => File.ReadAllText(f).Contains("bg_spawn bg_main "));
        Assert.Equal(DraftState.Applied, desk.Load(project.Folder, story.Name).Plan!.State);

        // 연출 화면이 그 초안을 연다.
        var session = StorySession.Open(project, new StoryEntry(story.Name, story.Folder, true));
        var staging = new StagingDesk(session);
        Assert.True(staging.Available, session.StagingProblem);
        var line = staging.Read("db01_005")!;
        Assert.Contains(line.Bars, b => b.Name == "cast");

        // 배정을 바꿔 다시 넣는다. 런처가 낸 초안 그대로면 덮는다.
        var next = desk.Load(project.Folder, story.Name).Plan!;
        var maru = next.Fields.First(f => f.Label == "마루");
        var other = CastingDesk.OptionsFor(next, maru).Last(o => o.Path.Contains("/maru/"));
        var changed = CastingDesk.Rows(next).Where(r => r.Picked is not null).ToDictionary(r => r.Field.Key, r => r.Picked!);
        changed[maru.Key] = other;
        Assert.Null(desk.Save(next, changed, draft: true).Problem);
    }
}
