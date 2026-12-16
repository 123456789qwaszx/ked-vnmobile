using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Km.Ui.Views;
using Km.Ui.Work;
using ProjectView = Km.Ui.Views.ProjectView;

namespace Km.Tests;

/// <summary>본 제작 8단계 — 넓은 화면(태블릿)의 두 기둥. 화면 없이 PC에서 본다. 태블릿에서는 보지 않았다.</summary>
public class WideLayoutTests
{
    static (Window Window, MainView Main, ProjectView Project) Open(double width, string button = "Resume-sample-project")
    {
        TestApp.FreshDataDir();
        Workspace.AddSample();
        var main = new MainView();
        var window = new Window { Width = width, Height = 800, Content = main };
        window.Show();
        Jobs();
        Click(ByName(main, button));
        Jobs();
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

    static void Resize(Window window, double width)
    {
        window.Width = width;
        Jobs();
        Jobs();
    }

    [AvaloniaFact]
    public void 넓으면_대본_옆에_목차가_서고_고르면_옆의_대본이_바뀐다()
    {
        var (window, main, project) = Open(1280);
        Assert.True(project.Wide);
        var script = Assert.IsType<ScriptView>(project.Body);
        var toc = Assert.IsType<TocView>(project.Side);
        Assert.Equal("dune_bazaar_01_bazaar_01", script.Episode);
        Shot(window, "b8-script");

        Click(ByName(toc, "Ep-dune_bazaar_01_bazaar_02"));
        Jobs();
        Assert.Equal("dune_bazaar_01_bazaar_02", script.Episode);
        Assert.Same(script, project.Body);   // 목차는 그대로 서 있고 대본만 넘어갔다
        Assert.Same(toc, project.Side);

        // 폰의 폭에서는 목차가 접힌다.
        Resize(window, 400);
        Assert.False(project.Wide);
        Assert.Null(project.Side);
        Assert.IsType<ScriptView>(project.Body);
    }

    [AvaloniaFact]
    public void 넓으면_줄_목록과_한_줄이_나란히_서고_폭이_줄어도_고치던_줄이_남는다()
    {
        var (window, main, project) = Open(1280, "Project-sample-project");
        Click(ByText(project, "연출"));
        var list = Assert.IsType<StagingListView>(project.Side);
        var line = Assert.IsType<StagingLineView>(project.Body);
        Assert.Equal("db01_001", line.LineId);
        Shot(window, "b8-staging");

        // 목록에서 다른 줄을 누르면 오른쪽만 바뀐다.
        Click(ByName(list, "Line-db01_005"));
        Assert.Same(list, project.Side);
        line = Assert.IsType<StagingLineView>(project.Body);
        Assert.Equal("db01_005", line.LineId);
        Assert.NotNull(project.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == "StageAtTime"));

        // 막대 하나를 고르고 바늘을 옮겨 둔다.
        line.Strip.Tap(new Point(line.Strip.Tracks[0].Items[0].X + 3, line.Strip.Tracks[0].Top + 10));
        Jobs();
        var picked = line.Selected;
        Assert.NotNull(picked);
        Click(ByName(line, "NeedleNext"));
        var needle = line.Needle;

        // Player와 화면을 나눠 폭이 줄었다 — 줄 목록이 접히고 고치던 줄 · 고른 것 · 바늘은 그대로다.
        Resize(window, 600);
        Assert.Null(project.Side);
        line = Assert.IsType<StagingLineView>(project.Body);
        Assert.Equal(("db01_005", picked, needle), (line.LineId, line.Selected, line.Needle));
        Shot(window, "b8-staging-narrow");

        // 다시 넓어지면 나란히 선다.
        Resize(window, 1280);
        Assert.IsType<StagingListView>(project.Side);
        line = Assert.IsType<StagingLineView>(project.Body);
        Assert.Equal(("db01_005", picked, needle), (line.LineId, line.Selected, line.Needle));

        // 넓을 때 한 줄에서 뒤로는 프로젝트 홈이다(줄 목록은 이미 옆에 있다).
        Assert.True(main.Back());
        Assert.Equal(ProjectTab.Home, project.Tab);
    }
}
