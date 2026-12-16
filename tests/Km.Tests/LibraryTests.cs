using Kl.Core;
using Km.Ui.Work;

namespace Km.Tests;

/// <summary>본 제작 6단계의 서버 없는 반 — 보관함과 새 작품 만들기. 런처의 도메인을 폰의 저장 자리에서 부른다.</summary>
public class LibraryDeskTests
{
    internal static (ProjectEntry Sample, LibraryDesk Desk) Open()
    {
        TestApp.FreshDataDir();
        return (Workspace.AddSample(), new LibraryDesk());
    }

    /// <summary>견본의 원고와 인물 둘, 배경 하나를 보관함에 담는다.</summary>
    internal static void Fill(ProjectEntry sample, LibraryDesk desk)
    {
        var units = desk.In(sample).Items;
        foreach (var target in new[] { "stories/dune_bazaar", "assets/portraits/maru", "assets/portraits/dain", "assets/backgrounds/bazaar_street_day.png" })
        {
            var result = desk.Store(sample, units.First(u => u.Target == target));
            Assert.True(result.Problem is null, result.Problem);
        }
    }

    [Fact]
    public void 프로젝트의_것을_보관함에_담고_다시_담으면_알린다()
    {
        var (sample, desk) = Open();
        Assert.Empty(desk.Parts().Items);
        var units = desk.In(sample).Items;
        Assert.Contains(units, u => u.Target == "stories/dune_bazaar" && u.Kind == "원고");
        Assert.Contains(units, u => u.Kind == "인물" && u.Name == "maru");
        Assert.Contains(units, u => u.Kind == "소리");

        Fill(sample, desk);
        var parts = desk.Parts();
        Assert.Empty(parts.Problems);
        Assert.Equal(["배경", "원고", "인물", "인물"], parts.Items.Select(p => p.Item.Unit.Kind).Order());
        Assert.All(parts.Items, p => Assert.Null(p.Source));
        Assert.All(parts.Items, p => Assert.True(File.Exists(LibraryDesk.PackagePath(p.Item))));
        Assert.NotNull(desk.Preview(parts.Items.First(p => p.Item.Unit.Kind == "인물").Item));

        // 같은 내용은 두 번 담기지 않는다.
        Assert.NotNull(desk.Store(sample, units.First(u => u.Target == "assets/portraits/maru")).Problem);
        Assert.Equal(4, desk.Parts().Items.Count);
    }

    [Fact]
    public async Task 보관함의_원고와_재료로_새_작품을_짓고_거기서_쓴다()
    {
        var (sample, desk) = Open();
        Fill(sample, desk);
        var parts = desk.Parts().Items;

        // 원고가 없으면 짓지 않는다. 이름이 겹쳐도 짓지 않는다.
        Assert.NotNull(desk.Create("빈 작품", [.. parts.Where(p => !LibraryDesk.IsStory(p.Item.Unit))]).Problem);
        Assert.NotNull(desk.Create("sample-project", parts).Problem);

        var (project, problem) = desk.Create("새 모래 시장", parts);
        Assert.True(project is not null, problem);
        Assert.Equal("새 모래 시장", project!.Id);
        Assert.Contains(Workspace.List(), p => p.Id == "새 모래 시장");
        var story = Assert.Single(project.Stories);
        Assert.Equal("dune_bazaar", story.Name);
        Assert.True(Directory.Exists(Path.Combine(project.Folder, "assets", "portraits", "maru")));
        Assert.False(Directory.Exists(Path.Combine(project.Folder, "assets", "portraits", "seori")));   // 고르지 않은 것은 없다

        // 새 작품을 열어 쓰고 저장한다. 원고만 온 것이라 연출은 없다.
        var session = StorySession.Open(project, story);
        Assert.Null(session.Staging);
        var first = session.FirstEpisode()!;
        var card = session.Cards(first.ChapterId, first.EpisodeId)[0].CardId;
        var row = session.Rows(card)[0];
        Assert.Null(session.SetLine(card, row.LineId, row.Speaker, row.Text + " 새 작품에서."));
        var merged = await session.MergeAsync();
        Assert.False(session.Dirty);
        var again = StorySession.Open(project, story);
        Assert.EndsWith(" 새 작품에서.", again.Rows(card)[0].Text);

        // 내보낸 대사가 섰다 — 배정이 그것을 본다.
        Assert.True(Directory.GetFiles(Path.Combine(story.Folder, "exported", "yarn"), "*.yarn").Length > 0, merged);

        // 게임 폴더에도 간다 — Player와 배정이 그것을 본다.
        var game = Path.Combine(project.Folder, "game", "story", story.Name);
        Assert.True(Directory.Exists(game) && Directory.GetFiles(game, "*.progression.json").Length > 0, "게임 폴더에 진행 데이터가 없다 · " + merged);
        Assert.True(Directory.GetFiles(game, "*.yarn").Length > 0, "게임 폴더에 대본이 없다 · " + merged);

        // 배정하고 연출 초안을 넣는다. 그러면 연출이 열린다.
        var casting = new CastingDesk();
        var (plan, why) = casting.Load(project.Folder, story.Name);
        Assert.True(plan is not null, why);
        var maru = plan!.Fields.First(f => f.Label == "마루");
        var picks = new Dictionary<string, CastingOption> { [maru.Key] = CastingDesk.OptionsFor(plan, maru)[0] };
        var drafted = casting.Save(plan, picks, draft: true);
        Assert.True(drafted.Problem is null, drafted.Problem);
        var staged = StorySession.Open(project, Workspace.Read(project.Folder)!.Stories[0]);
        Assert.NotNull(staged.Staging);
        Assert.True(staged.Mark("db01_005").HasStaging);
    }

    [Fact]
    public void 꾸러미_파일을_들이고_다른_작품에_꺼낸다()
    {
        var (sample, desk) = Open();
        Fill(sample, desk);
        var maru = desk.Parts().Items.First(p => p.Item.Unit.Name == "maru").Item;
        var file = Path.Combine(Path.GetTempPath(), "km-pack-" + Guid.NewGuid().ToString("N") + ".kedpack");
        File.Copy(LibraryDesk.PackagePath(maru), file);

        // 다른 기기의 빈 보관함에 들인다.
        TestApp.FreshDataDir();
        var other = new LibraryDesk();
        Assert.Empty(other.Parts().Items);
        var imported = other.Import(file);
        Assert.True(imported.Problem is null, imported.Problem);
        Assert.Equal(maru.Id, imported.Item!.Id);
        Assert.NotNull(other.Import(file).Problem);   // 두 번은 들이지 않는다

        // 꾸러미가 아닌 파일.
        var junk = Path.Combine(Path.GetTempPath(), "km-junk-" + Guid.NewGuid().ToString("N") + ".kedpack");
        File.WriteAllText(junk, "꾸러미가 아니다");
        Assert.NotNull(other.Import(junk).Problem);

        // 작품에 꺼낸다. 같은 이름의 것이 있으면 덮지 않는다.
        var project = Workspace.AddSample();
        Assert.NotNull(other.Apply(project, imported.Item).Problem);
        Directory.Delete(Path.Combine(project.Folder, "assets", "portraits", "maru"), recursive: true);
        Assert.Null(other.Apply(project, imported.Item).Problem);
        Assert.True(File.Exists(Path.Combine(project.Folder, "assets", "portraits", "maru", "character.json")));
    }
}

/// <summary>본 제작 6단계의 서버 없는 반 — 보관함 · 새 작품의 화면. 화면 없이 PC에서 본다. 기기의 파일 고르기는 시험이 대신한다.</summary>
public class LibraryViewTests
{
    static (Avalonia.Controls.Window Window, Km.Ui.Views.MainView Main) Open()
    {
        TestApp.FreshDataDir();
        Workspace.AddSample();
        var main = new Km.Ui.Views.MainView();
        var window = new Avalonia.Controls.Window { Width = 360, Height = 800, Content = main };
        window.Show();
        Jobs();
        return (window, main);
    }

    static void Jobs() => Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    static void Click(Avalonia.Controls.Button button) { button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent)); Jobs(); }
    static Avalonia.Controls.Button ByName(Avalonia.Controls.Control root, string name) =>
        Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(root).OfType<Avalonia.Controls.Button>().First(b => b.Name == name);
    static Avalonia.Controls.Button ByText(Avalonia.Controls.Control root, string text) =>
        Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(root).OfType<Avalonia.Controls.Button>().First(b => b.Content as string == text);
    static T Find<T>(Avalonia.Controls.Control root) where T : class =>
        Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(root).OfType<T>().First();

    static void Shot(Avalonia.Controls.Window window, string name)
    {
        var dir = Environment.GetEnvironmentVariable("KM_SHOTS");
        if (string.IsNullOrEmpty(dir)) return;
        Directory.CreateDirectory(dir);
        Jobs();
        using var file = File.Create(Path.Combine(dir, name + ".png"));
        Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(window)?.Save(file, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public void 작품의_것을_담고_새_작품을_만들어_연다()
    {
        var (window, main) = Open();

        // 프로젝트 홈 → 보관함에 담기.
        Click(ByName(main, "Project-sample-project"));
        Click(ByName(main, "HomeStore"));
        var store = Assert.IsType<Km.Ui.Views.StoreView>(main.Current);
        Shot(window, "b6-store");
        Click(ByName(store, "Store-stories/dune_bazaar"));
        Click(ByName(store, "Store-assets/portraits/maru"));
        Click(ByName(store, "Store-assets/backgrounds/bazaar_street_day.png"));
        Assert.Equal("보관함에 담았다", store.Results["stories/dune_bazaar"]);
        Click(ByName(store, "Store-assets/portraits/maru"));
        Assert.NotEqual("보관함에 담았다", store.Results["assets/portraits/maru"]);   // 같은 내용은 두 번 담기지 않는다
        Assert.True(main.Back());   // 프로젝트 홈
        Assert.True(main.Back());   // 목록
        Jobs();

        // 보관함 탭.
        Click(ByText(main, "보관함"));
        var library = Find<Km.Ui.Views.LibraryView>(main);
        Assert.Equal(3, library.Parts.Count);
        Shot(window, "b6-library");

        // 새 작품 — 이름이 없으면, 이름이 겹치면 만들지 않는다.
        Click(ByName(library, "LibraryNew"));
        var create = Assert.IsType<Km.Ui.Views.NewProjectView>(main.Current);
        Click(ByName(create, "NewMake"));
        Assert.NotNull(create.Problem);
        Find<Avalonia.Controls.TextBox>(create).Text = "sample-project";
        Click(ByName(create, "NewMake"));
        Assert.NotNull(create.Problem);
        Assert.Null(create.Made);

        Find<Avalonia.Controls.TextBox>(create).Text = "첫 작품";
        Click(ByName(create, "NewAsset-assets/portraits/maru"));
        Shot(window, "b6-new");
        Click(ByName(create, "NewMake"));
        Jobs();

        // 새 작품의 프로젝트 홈에 선다. 뒤로 가면 목록이고 거기 새 작품이 있다.
        var project = Assert.IsType<Km.Ui.Views.ProjectView>(main.Current);
        Assert.Equal("첫 작품", project.Project.Id);
        Assert.Equal(ProjectTabHome, project.Tab);
        Assert.True(Directory.Exists(Path.Combine(project.Project.Folder, "assets", "portraits", "maru")));
        Assert.False(File.Exists(Path.Combine(project.Project.Folder, "assets", "backgrounds", "bazaar_street_day.png")));   // 고르지 않았다
        Click(ByName(project, "HomeResume"));
        var script = Assert.IsType<Km.Ui.Views.ScriptView>(project.Body);
        Assert.StartsWith("모래 언덕 너머", script.Boxes[0].Text);
        Assert.True(main.Back());
        Assert.True(main.Back());
        Jobs();
        // 보관함 탭에서 떠났으니 보관함 탭으로 돌아온다. 프로젝트 탭에 새 작품이 서 있다.
        Click(ByText(main, "프로젝트"));
        Assert.NotNull(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(main).OfType<Avalonia.Controls.Button>().FirstOrDefault(b => b.Name == "Project-첫 작품"));
    }

    const Km.Ui.Views.ProjectTab ProjectTabHome = Km.Ui.Views.ProjectTab.Home;

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public async Task 꾸러미_파일을_들이고_꺼내고_내보낸다()
    {
        // 다른 기기에서 낸 꾸러미 파일 하나를 마련한다.
        var (sample, desk) = LibraryDeskTests.Open();
        LibraryDeskTests.Fill(sample, desk);
        var item = desk.Parts().Items.First(p => p.Item.Unit.Name == "dain").Item;
        var pack = Path.Combine(Path.GetTempPath(), "km-pack-" + Guid.NewGuid().ToString("N") + ".kedpack");
        File.Copy(LibraryDesk.PackagePath(item), pack);
        var junk = Path.Combine(Path.GetTempPath(), "km-junk-" + Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllText(junk, "꾸러미가 아니다");

        var (window, main) = Open();
        var (pick, save) = (Km.Ui.Views.DeviceFiles.PickPackages, Km.Ui.Views.DeviceFiles.Save);
        try
        {
            string? savedFrom = null;
            Km.Ui.Views.DeviceFiles.PickPackages = _ => Task.FromResult<IReadOnlyList<string>>([pack, junk]);
            Km.Ui.Views.DeviceFiles.Save = (_, name, from) => { savedFrom = from; return Task.FromResult(true); };

            Click(ByText(main, "보관함"));
            var library = Find<Km.Ui.Views.LibraryView>(main);
            Assert.Empty(library.Parts);
            Click(ByName(library, "LibraryImport"));
            await library.Working;
            Jobs();
            Assert.Single(library.Parts);
            Assert.Contains("꾸러미 1개를 들였다", library.NoticeText);
            Assert.Contains("꾸러미 파일(.kedpack)이 아니다", library.NoticeText);

            // 누르면 할 일이 펴진다. 견본에는 같은 인물이 있어 덮지 않는다.
            Click(ByName(library, "Pack-assets/portraits/dain"));
            Shot(window, "b6-pack");
            Click(ByName(library, "Apply-sample-project"));
            Assert.Contains("꺼내지 못했다", library.NoticeText);
            var folder = Path.Combine(Workspace.Find("sample-project")!.Folder, "assets", "portraits", "dain");
            Directory.Delete(folder, recursive: true);
            Click(ByName(library, "Apply-sample-project"));
            Assert.Contains("꺼냈다", library.NoticeText);
            Assert.True(Directory.Exists(folder));

            Click(ByName(library, "PackExport"));
            await library.Working;
            Jobs();
            Assert.Equal(LibraryDesk.PackagePath(library.Parts[0].Item), savedFrom);
            Assert.Contains("내보냈다", library.NoticeText);
        }
        finally
        {
            (Km.Ui.Views.DeviceFiles.PickPackages, Km.Ui.Views.DeviceFiles.Save) = (pick, save);
        }
    }
}
