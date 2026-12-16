using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Km.Ui.Views;
using Km.Ui.Work;

namespace Km.Tests;

/// <summary>본 제작 1단계 — 뼈대. 프로젝트 목록 → 프로젝트 홈 → 아래 메뉴, 뒤로 가기는 한 단계씩.</summary>
public class ShellTests
{
    static (Window window, MainView main) Show()
    {
        TestApp.FreshDataDir();
        var main = new MainView();
        var window = new Window { Width = 360, Height = 800, Content = main };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, main);
    }

    static Button Button(Control root, string name) => root.GetVisualDescendants().OfType<Button>().First(b => b.Name == name);

    static void Click(Button button)
    {
        button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public void 견본을_받으면_프로젝트로_읽히고_있는_것을_덮지_않는다()
    {
        TestApp.FreshDataDir();
        Assert.Empty(Workspace.List());
        var a = Workspace.AddSample();
        var b = Workspace.AddSample();
        Assert.Equal("sample-project", a.Id);
        Assert.Equal("sample-project-2", b.Id);
        Assert.Equal("견본 작품", a.Name);
        var story = Assert.Single(a.Stories);
        Assert.Equal("dune_bazaar", story.Name);
        Assert.True(story.HasStaging);
        Assert.Equal(2, Workspace.List().Count);
        Assert.Null(Workspace.Read(Path.Combine(Workspace.Root, "없는-폴더")));
    }

    [Fact]
    public void 마지막_자리는_프로젝트_폴더_밖에_적는다()
    {
        var dir = TestApp.FreshDataDir();
        var project = Workspace.AddSample();
        var place = AppState.Place(project.Id);
        place.Story = "dune_bazaar";
        place.LineId = "db01_024";
        place.CaretStart = 3;
        place.Where = "1장 › 캠프 › 돌아온 대장 · 2번째 줄";
        AppState.Save();
        AppState.Reset();
        Assert.Equal("db01_024", AppState.Place(project.Id).LineId);
        Assert.Equal(3, AppState.Place(project.Id).CaretStart);
        Assert.True(File.Exists(Path.Combine(dir, "state.json")));
        Assert.DoesNotContain(Directory.EnumerateFiles(project.Folder, "*", SearchOption.AllDirectories), f => f.EndsWith("state.json"));
    }

    [AvaloniaFact]
    public void 목록에서_홈으로_메뉴로_가고_뒤로는_한_단계씩_돌아온다()
    {
        var (window, main) = Show();
        Assert.IsType<ProjectListView>(main.Current);
        Click(Button(main, "AddSample"));
        var list = (ProjectListView)main.Current!;
        Assert.Single(list.Projects);

        Click(Button(main, "Project-sample-project"));
        var project = Assert.IsType<ProjectView>(main.Current);
        Assert.Equal(ProjectTab.Home, project.Tab);

        project.Show(ProjectTab.Staging);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(ProjectTab.Staging, project.Tab);

        // 위쪽 ←와 기기의 뒤로가 같은 길이다: 메뉴의 화면 → 홈 → 목록
        Click(Button(main, "Back"));
        Assert.Equal(ProjectTab.Home, ((ProjectView)main.Current!).Tab);
        Assert.True(main.Back());
        Dispatcher.UIThread.RunJobs();
        Assert.IsType<ProjectListView>(main.Current);
        Assert.False(main.Back());

        // 「이어서 쓰기」는 대본으로 바로 간다
        Click(Button(main, "Resume-sample-project"));
        Assert.Equal(ProjectTab.Script, ((ProjectView)main.Current!).Tab);
        Assert.True(main.Back());
        Assert.Equal(ProjectTab.Home, ((ProjectView)main.Current!).Tab);
        Assert.True(main.Back());
        Assert.IsType<ProjectListView>(main.Current);
    }
}
