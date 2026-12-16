using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kl.Core;
using Km.Ui.Views;
using Km.Ui.Work;
using ProjectView = Km.Ui.Views.ProjectView;

namespace Km.Tests;

/// <summary>본 제작 5단계 — 배정 화면. 화면 없이 PC에서 본다.</summary>
public class CastingViewTests
{
    static (Window Window, MainView Main, ProjectView Project) Open(bool strip)
    {
        var project = CastingDeskTests.Sample();
        if (strip) CastingDeskTests.StripStaging(project);
        var main = new MainView();
        var window = new Window { Width = 360, Height = 800, Content = main };
        window.Show();
        Jobs();
        Click(ByName(main, "Project-sample-project"));
        return (window, main, (ProjectView)main.Current!);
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

    static async Task<CastingView> Casting(ProjectView project)
    {
        Click(ByText(project, "배정"));
        var view = (CastingView)project.Body!;
        await view.Loading;
        Jobs();
        return view;
    }

    [AvaloniaFact]
    public async Task 인물과_장면을_골라_배정만_저장한다()
    {
        var (window, main, project) = Open(strip: false);
        var view = await Casting(project);
        var plan = view.Plan!;
        Assert.Empty(view.Picked);
        Shot(window, "b5-casting");

        // 화자를 누르면 고를 것이 시트로 뜬다. 뒤로 가기는 시트부터 닫는다.
        var maru = plan.Fields.First(f => f.Label == "마루");
        Click(ByName(view, "Cast-" + maru.Key));
        Assert.Equal("마루 — 인물", project.SheetTitle);
        Shot(window, "b5-casting-pick");
        Assert.True(main.Back());
        Assert.Null(project.SheetTitle);
        Assert.IsType<CastingView>(project.Body);

        Click(ByName(view, "Cast-" + maru.Key));
        Click(ByName(project, "CastOption-0"));
        Assert.Null(project.SheetTitle);
        Assert.Equal(CastingDesk.OptionsFor(plan, maru)[0], view.Picked[maru.Key]);

        Click(ByName(view, "CastSave"));
        await view.Loading;
        Jobs();
        Assert.Contains("배정을 저장했다", view.NoticeText);
        Assert.Equal(DraftState.Pending, view.Plan!.State);
        Assert.Equal(CastingDesk.OptionsFor(plan, maru)[0].Path, view.Plan.Saved[maru.Key]);

        // 손으로 지은 연출이 있는 견본이다 — 초안은 덮지 않고 까닭을 알린다.
        Click(ByName(view, "CastDraft"));
        Assert.Contains("연출 초안을 넣지 못했다", view.NoticeText);

        // 고르지 않는다.
        Click(ByName(view, "Cast-" + maru.Key));
        Click(ByName(project, "CastNone"));
        Assert.Empty(view.Picked);
    }

    [AvaloniaFact]
    public async Task 연출이_없는_작품에_초안을_넣으면_연출_메뉴에서_그_초안이_열린다()
    {
        var (window, _, project) = Open(strip: true);
        var view = await Casting(project);
        var plan = view.Plan!;
        foreach (var field in plan.Fields.Where(f => f.Kind == CastingKind.Portrait && f.Label is "마루" or "다인"))
            view.Pick(field.Key, CastingDesk.OptionsFor(plan, field).First(o => o.Path.Contains("/" + (field.Label == "마루" ? "maru" : "dain") + "/")));
        var scene = plan.Fields.First(f => f.Kind == CastingKind.Background);
        view.Pick(scene.Key, CastingDesk.OptionsFor(plan, scene)[0]);
        Jobs();

        Click(ByName(view, "CastDraft"));
        await view.Loading;
        Jobs();
        Assert.Contains("연출 초안을 넣었다", view.NoticeText);
        Assert.Equal(DraftState.Applied, view.Plan!.State);
        Shot(window, "b5-casting-applied");

        // 연출 메뉴 — 초안이 지은 연출이 그 줄에 서 있다.
        Click(ByText(project, "연출"));
        var list = Assert.IsType<StagingListView>(project.Body);
        Click(ByName(list, "Line-db01_005"));
        var line = (StagingLineView)project.Body!;
        Assert.Contains(line.View!.Bars, b => b.Name == "cast");
        Shot(window, "b5-draft-line");
    }
}
