using Avalonia;
using Avalonia.Controls;
using Km.Ui.Work;

namespace Km.Ui.Views;

public enum ProjectTab { Home = -1, Script = 0, Staging = 1, Casting = 2, Assets = 3 }

/// <summary>
/// 프로젝트 안. 아래 메뉴는 대본 · 연출 · 배정 · 재료다 (Q1-00 채택 3).
/// 뒤로 가기는 한 단계씩이다: 메뉴의 화면 → 프로젝트 홈 → 목록. 위쪽 ←와 기기의 뒤로가 같은 곳으로 간다 (화면 검토 R01).
/// </summary>
public sealed class ProjectView : UserControl, IBackAware, ILeave
{
    static readonly string[] Tabs = ["대본", "연출", "배정", "재료"];
    readonly MainView? _main;
    readonly ContentControl _top = new();
    readonly ContentControl _body = new();
    readonly ContentControl _bar = new();

    public ProjectEntry Project { get; }
    public ProjectTab Tab { get; private set; }
    public StoryEntry? Story { get; private set; }

    public ProjectView(MainView? main, ProjectEntry project, ProjectTab tab)
    {
        _main = main;
        Project = project;
        var place = AppState.Place(project.Id);
        Story = project.Stories.FirstOrDefault(s => s.Name == place.Story) ?? project.Stories.FirstOrDefault();
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        grid.Children.Add(_top);
        Grid.SetRow(_body, 1); grid.Children.Add(_body);
        Grid.SetRow(_bar, 2); grid.Children.Add(_bar);
        Content = grid;
        Show(tab);
    }

    public void Show(ProjectTab tab)
    {
        (_body.Content as ILeave)?.OnLeave();
        Tab = tab;
        var back = Ui.Tap("←", tab == ProjectTab.Home ? "프로젝트 목록으로" : "프로젝트 홈으로");
        back.Name = "Back";
        back.Click += (_, _) => _main?.Back();
        _top.Content = Ui.TopBar(back, Ui.Title(Project.Name, tab == ProjectTab.Home ? "프로젝트 홈" : Story?.Name), Ui.Small("기기에 저장됨"));
        _bar.Content = Ui.TabBar(Tabs, (int)tab, i => Show((ProjectTab)i));
        _body.Content = tab switch
        {
            ProjectTab.Home => Home(),
            ProjectTab.Script => Ui.Placeholder("대본", "2단계에서 짓는다."),
            ProjectTab.Staging => Ui.Placeholder("연출", "3단계에서 짓는다."),
            ProjectTab.Casting => Ui.Placeholder("배정", "인물과 장면 배정, 연출 초안 적용. 화면 검토가 끝난 뒤 짓는다."),
            _ => Ui.Placeholder("재료", "인물 · 그림 · 소리. 화면 검토가 끝난 뒤 짓는다."),
        };
    }

    Control Home()
    {
        var place = AppState.Place(Project.Id);
        var list = new StackPanel();
        var resume = Ui.Row(Ui.Bold("이어서 쓰기"), Ui.Small(place.Where ?? "처음부터"));
        resume.Name = "HomeResume";
        resume.Click += (_, _) => Show(ProjectTab.Script);
        list.Children.Add(resume);
        if (Project.Stories.Count > 1)
        {
            list.Children.Add(new TextBlock { Text = "이야기", Classes = { "small" }, Margin = new Thickness(14, 12, 14, 4) });
            foreach (var story in Project.Stories)
            {
                var pick = Ui.Row(Ui.Bold((story == Story ? "● " : "○ ") + story.Name));
                pick.Click += (_, _) => { Story = story; place.Story = story.Name; AppState.Save(); Show(ProjectTab.Home); };
                list.Children.Add(pick);
            }
        }
        else if (Story is not null)
        {
            list.Children.Add(Ui.Placeholder("이야기", Story.Name + (Story.HasStaging ? " · 연출이 붙어 있다" : " · 연출이 아직 없다")));
        }
        if (Project.Problem is not null) list.Children.Add(Ui.Placeholder("읽지 못했다", Project.Problem));
        return new ScrollViewer { Content = list };
    }

    /// <summary>메뉴의 화면에서는 홈으로 한 단계. 홈에서는 틀이 목록으로 데려간다.</summary>
    public bool HandleBack()
    {
        if (_body.Content is IBackAware inner && inner.HandleBack()) return true;
        if (Tab == ProjectTab.Home) return false;
        Show(ProjectTab.Home);
        return true;
    }

    public void OnLeave() => (_body.Content as ILeave)?.OnLeave();
}
