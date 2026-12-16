using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Km.Ui.Work;

namespace Km.Ui.Views;

/// <summary>
/// 첫 화면 — 프로젝트 목록. 프로젝트를 고르기 전의 아래 메뉴는 프로젝트 · 마켓 · 보관함 · 계정이다 (Q1-00 채택 3).
/// 「이어서 쓰기」는 마지막으로 고치던 자리로 바로 간다. 이름을 누르면 프로젝트 홈이다.
/// </summary>
public sealed class ProjectListView : UserControl
{
    static readonly string[] Tabs = ["프로젝트", "마켓", "보관함", "계정"];
    readonly MainView? _main;
    readonly ContentControl _body = new();
    readonly ContentControl _bar = new();
    int _tab;

    internal IReadOnlyList<ProjectEntry> Projects { get; private set; } = [];

    public ProjectListView() : this(null) { }

    public ProjectListView(MainView? main)
    {
        _main = main;
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        var add = Ui.Tap("＋ 견본", "견본 작품을 받아 새 프로젝트로 연다");
        add.Name = "AddSample";
        add.Click += (_, _) => { Workspace.AddSample(); Show(0); };
        var create = Ui.Tap("＋ 새 작품", "보관함의 원고와 재료로 새 작품을 만든다");
        create.Name = "NewProject";
        create.Click += (_, _) => _main?.Go(new NewProjectView(_main));
        grid.Children.Add(Ui.TopBar(null, Ui.Title("KED 모바일"), create, add));
        Grid.SetRow(_body, 1); grid.Children.Add(_body);
        Grid.SetRow(_bar, 2); grid.Children.Add(_bar);
        Content = grid;
        Show(0);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Show(_tab);   // 프로젝트에서 돌아오면 마지막 자리가 바뀌어 있다
    }

    void Show(int tab)
    {
        _tab = tab;
        _bar.Content = Ui.TabBar(Tabs, tab, Show);
        _body.Content = tab switch
        {
            0 => ProjectList(),
            1 => Ui.Placeholder("마켓", "둘러보고 담기와 등록하기는 서버가 선 뒤에 짓는다."),
            2 => new LibraryView(_main),
            _ => Ui.Placeholder("계정", "초대 코드와 로그인은 서버가 선 뒤에 짓는다. 지금은 작품이 이 기기에만 있다."),
        };
    }

    Control ProjectList()
    {
        Projects = Workspace.List();
        var list = new StackPanel();
        foreach (var project in Projects)
        {
            var place = AppState.Data.Places.GetValueOrDefault(project.Id);
            var where = project.Problem ?? place?.Where ?? (project.Stories.Count == 0 ? "이야기가 없다" : "처음부터");
            var open = Ui.Row(Ui.Bold(project.Name), Ui.Small(where), Ui.Small("● 이 기기에만 있다"));
            open.Name = "Project-" + project.Id;
            open.Click += (_, _) => _main?.Go(new ProjectView(_main, project, ProjectTab.Home));
            list.Children.Add(open);
            if (project.Problem is null && project.Stories.Count > 0)
            {
                var resume = Ui.Tap("이어서 쓰기 →", $"{project.Name} 이어서 쓰기");
                resume.Name = "Resume-" + project.Id;
                resume.Margin = new Thickness(14, 0, 14, 12);
                resume.HorizontalAlignment = HorizontalAlignment.Left;
                resume.Click += (_, _) => _main?.Go(new ProjectView(_main, project, ProjectTab.Script));
                list.Children.Add(resume);
            }
        }
        if (Projects.Count == 0)
            list.Children.Add(Ui.Placeholder("작품이 없다", "위의 「＋ 견본」을 누르면 견본 작품 「모래 시장」을 받아 연다. 「＋ 새 작품」은 보관함에 담아 둔 원고와 재료로 만든다. PC와 작품을 맞추는 것은 서버가 선 뒤다."));
        var tests = Ui.Row(Ui.Small("시험 화면 (제작 준비 P1~P4)"));
        tests.Name = "Tests";
        tests.Click += (_, _) => _main?.Go(new HomeView(_main));
        list.Children.Add(tests);
        return new ScrollViewer { Content = list };
    }
}
