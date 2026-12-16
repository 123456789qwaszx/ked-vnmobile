using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Km.Ui.Views;
using Km.Ui.Work;
using Sa.Core;
using ProjectView = Km.Ui.Views.ProjectView;

namespace Km.Tests;

/// <summary>본 제작 5단계 — 재료. 재료의 도메인을 폰의 바깥(앱 안의 대본 읽기 · 앱 안의 휴지통)으로 부른다. 견본으로 PC에서 본다.</summary>
public class AssetDeskTests
{
    static (ProjectEntry Project, AssetDesk Desk) Open()
    {
        TestApp.FreshDataDir();
        var project = Workspace.AddSample();
        return (project, new AssetDesk(project));
    }

    internal static string Temp(string name, string copyOf)
    {
        var folder = Path.Combine(Path.GetTempPath(), "km-intake-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, name);
        File.Copy(copyOf, path);
        return path;
    }

    [Fact]
    public void 견본의_재료를_훑고_대본과_맞댄다()
    {
        var (_, desk) = Open();
        Assert.True(desk.Match.Matched, desk.Match.Why);
        Assert.Contains(desk.Library.Characters, c => c.Key == "maru");
        Assert.NotEmpty(desk.Library.Backgrounds);
        Assert.NotEmpty(desk.Library.Sounds);
        var maru = desk.Library.Characters.First(c => c.Key == "maru");
        Assert.True(maru.ExpressionCount > 0);
        // 대본이 부르는 배경에는 「쓰는 이야기」가 붙는다.
        Assert.Contains(desk.Library.Backgrounds, b => desk.UsedIn(UseKind.Background, b.Key).Contains("dune_bazaar"));
    }

    [Fact]
    public void 그림을_넣고_같은_이름은_건너뛰거나_바꿔_넣고_PNG가_아니면_막는다()
    {
        var (project, desk) = Open();
        var some = desk.Library.Backgrounds[0];
        var source = Temp("night market.png", some.File);
        var count = desk.Library.Backgrounds.Count;

        // 빈칸은 _로 바뀐다 — 대본에 적을 수 있는 이름이어야 한다.
        var plan = AssetDesk.Plan(IntakeTarget.Pictures(desk.Library, IntakeKind.Background), [source], replace: false);
        var item = Assert.Single(plan.Items);
        Assert.Equal((IntakeState.Add, "night_market"), (item.State, item.Name));
        Assert.Contains("1개 가져옴", desk.Intake(plan));
        Assert.Equal(count + 1, desk.Library.Backgrounds.Count);
        Assert.True(File.Exists(Path.Combine(project.Folder, "assets", "backgrounds", "night_market.png")));

        // 같은 이름 — 그냥은 건너뛰고, 바꿔 넣으면 옛것이 휴지통으로 간다.
        var again = AssetDesk.Plan(IntakeTarget.Pictures(desk.Library, IntakeKind.Background), [source], replace: false);
        Assert.Equal(IntakeState.Exists, again.Items[0].State);
        Assert.Equal(0, again.PlaceCount);
        var replace = AssetDesk.Plan(IntakeTarget.Pictures(desk.Library, IntakeKind.Background), [source], replace: true);
        Assert.Equal(1, replace.PlaceCount);
        desk.Intake(replace);
        Assert.Equal(count + 1, desk.Library.Backgrounds.Count);
        Assert.Single(Directory.GetFiles(AssetDesk.TrashFolder, "night_market.png", SearchOption.AllDirectories));

        // PNG가 아닌 것.
        var fake = Path.Combine(Path.GetDirectoryName(source)!, "memo.png");
        File.WriteAllText(fake, "그림이 아니다");
        var blocked = AssetDesk.Plan(IntakeTarget.Pictures(desk.Library, IntakeKind.Background), [fake], replace: false);
        Assert.Equal(IntakeState.Blocked, blocked.Items[0].State);
        Assert.Equal(0, blocked.PlaceCount);
    }

    [Fact]
    public void 빼기_전에_대본이_부르는_곳을_세고_뺀_것은_휴지통에_남는다()
    {
        var (_, desk) = Open();
        var used = desk.Library.Backgrounds.First(b => desk.UsedIn(UseKind.Background, b.Key).Length > 0);
        var target = AssetRemoval.ForPicture(desk.Library, "배경", UseKind.Background, used);
        var (uses, text) = desk.UsesOf(target);
        Assert.NotEmpty(uses);
        Assert.Contains("대본이 아직 부른다", text);

        Assert.Null(desk.Remove(target));
        Assert.False(File.Exists(used.File));
        Assert.DoesNotContain(desk.Library.Backgrounds, b => b.Key == used.Key);
        Assert.Single(Directory.GetFiles(AssetDesk.TrashFolder, Path.GetFileName(used.File), SearchOption.AllDirectories));
        // 검사가 "대본이 부르는데 없다"를 잡는다.
        Assert.Contains(desk.Findings, f => f.Name.Contains(used.Key, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void 표정_그림으로_새_인물을_만들고_옷에_표정을_더한다()
    {
        var (project, desk) = Open();
        var faces = desk.Library.Characters.First(c => c.Key == "maru").Outfits[0].Expressions;
        var one = Temp("1.png", faces[0].File);
        var smile = Temp("smile.png", faces[1].File);

        var plan = desk.PlanCharacter("Nari", "a", [one, smile]);
        Assert.True(plan.CanCreate, plan.Problem);
        var (problem, _) = desk.CreateCharacter(plan);
        Assert.Null(problem);
        var nari = desk.Library.Characters.First(c => c.Key == "nari");
        Assert.Equal(["01", "02"], nari.Outfits[0].Expressions.Select(e => e.Code));
        Assert.True(File.Exists(Path.Combine(project.Folder, "assets", "portraits", "nari", "character.json")));

        // 이름이 겹치면 만들지 않는다.
        Assert.False(desk.PlanCharacter("maru", "a", [one]).CanCreate);

        // 새 옷.
        var next = AssetIntake.NextOutfit(nari);
        Assert.Equal("b", next);
        desk.Intake(AssetDesk.Plan(IntakeTarget.Outfit(nari, next), [one], replace: false));
        Assert.Equal(2, desk.Library.Characters.First(c => c.Key == "nari").Outfits.Count);
    }
}

/// <summary>본 제작 5단계 — 재료 화면. 화면 없이 PC에서 본다. 기기의 파일 고르기는 시험이 대신한다.</summary>
public class AssetsViewTests
{
    static (Window Window, MainView Main, ProjectView Project, AssetsView View) Open()
    {
        TestApp.FreshDataDir();
        Workspace.AddSample();
        var main = new MainView();
        var window = new Window { Width = 360, Height = 800, Content = main };
        window.Show();
        Jobs();
        Click(ByName(main, "Project-sample-project"));
        var project = (ProjectView)main.Current!;
        Click(ByText(project, "재료"));
        return (window, main, project, (AssetsView)project.Body!);
    }

    static void Jobs() => Dispatcher.UIThread.RunJobs();
    static void Click(Button button) { button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Jobs(); }
    static Button ByName(Control root, string name) => root.GetVisualDescendants().OfType<Button>().First(b => b.Name == name);
    static Button ByText(Control root, string text) => root.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == text);

    static void Shot(Window window, string name)
    {
        var dir = Environment.GetEnvironmentVariable("KM_SHOTS");
        if (string.IsNullOrEmpty(dir)) return;
        Directory.CreateDirectory(dir);
        Jobs();
        using var file = File.Create(Path.Combine(dir, name + ".png"));
        window.CaptureRenderedFrame()?.Save(file, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }

    [AvaloniaFact]
    public async Task 그림을_가져오고_쓰이는_그림을_빼면_검사에_걸린다()
    {
        var (window, main, project, view) = Open();
        var before = AssetsView.PickFiles;
        try
        {
            Shot(window, "b5-assets");
            Click(ByName(view, "Assets-Pictures"));
            Shot(window, "b5-pictures");
            var some = view.Desk.Library.Backgrounds[0];
            var source = AssetDeskTests.Temp("night market.png", some.File);
            AssetsView.PickFiles = (_, _) => Task.FromResult<IReadOnlyList<string>>([source]);

            Click(ByName(view, "AddPicture-Background"));
            await view.Working;
            Jobs();
            Assert.StartsWith("배경 가져오기", project.SheetTitle);
            Shot(window, "b5-intake");
            Click(ByName(project, "IntakeOk"));
            Assert.Contains("배경 1개 가져옴", view.NoticeText);
            Assert.Contains(view.Desk.Library.Backgrounds, b => b.Key == "night_market");

            // 쓰이는 배경을 뺀다. 시트가 부르는 곳을 알리고, 뒤로 가기는 시트부터 닫는다.
            var used = view.Desk.Library.Backgrounds.First(b => view.Desk.UsedIn(UseKind.Background, b.Key).Length > 0);
            Click(ByName(view, "Picture-Background-" + used.Key));
            Assert.Equal("배경 " + used.Key, project.SheetTitle);
            Shot(window, "b5-remove");
            Assert.True(main.Back());
            Assert.Null(project.SheetTitle);
            Click(ByName(view, "Picture-Background-" + used.Key));
            Click(ByName(project, "RemoveOk"));
            Assert.Contains("휴지통으로 보냈다", view.NoticeText);
            Assert.DoesNotContain(view.Desk.Library.Backgrounds, b => b.Key == used.Key);

            Click(ByName(view, "Assets-Checks"));
            Assert.NotEmpty(view.Desk.Findings);
            Shot(window, "b5-checks");
        }
        finally
        {
            AssetsView.PickFiles = before;
        }
    }

    [AvaloniaFact]
    public async Task 인물을_열어_표정을_더하고_뒤로_가면_인물_목록이다()
    {
        var (window, main, project, view) = Open();
        var before = AssetsView.PickFiles;
        try
        {
            Click(ByName(view, "Character-maru"));
            Shot(window, "b5-character");
            var maru = view.Desk.Library.Characters.First(c => c.Key == "maru");
            var outfit = maru.Outfits[0];
            var count = outfit.Expressions.Count;
            var source = AssetDeskTests.Temp("extra.png", outfit.Expressions[0].File);
            AssetsView.PickFiles = (_, _) => Task.FromResult<IReadOnlyList<string>>([source]);

            Click(ByName(view, "AddExpression-" + outfit.Key));
            await view.Working;
            Jobs();
            Click(ByName(project, "IntakeOk"));
            Assert.Equal(count + 1, view.Desk.Library.Characters.First(c => c.Key == "maru").Outfits[0].Expressions.Count);

            // 인물 안에서 뒤로는 인물 목록, 거기서 뒤로는 프로젝트 홈이다.
            Assert.True(main.Back());
            Jobs();
            Assert.IsType<AssetsView>(project.Body);
            Assert.NotNull(view.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == "Character-dain"));
            Assert.True(main.Back());
            Assert.Equal(ProjectTab.Home, project.Tab);
        }
        finally
        {
            AssetsView.PickFiles = before;
        }
    }
}
