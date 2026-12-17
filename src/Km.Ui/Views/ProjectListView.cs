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
    readonly SyncDesk _sync = SyncDesk.Current;
    // 목록은 맞춤 상태가 바뀔 때마다 다시 선다. 같은 틀에 담아 보던 자리를 지킨다.
    readonly ScrollViewer _scroll = new();
    int _tab;
    string? _notice;

    internal string? NoticeText => _notice;
    internal Task Working { get; private set; } = Task.CompletedTask;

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
        // 프로젝트에서 돌아오면 마지막 자리가 바뀌어 있다. 브라우저의 로그인에서 돌아온 것이면 계정을 보인다.
        Show(ServerDesk.Current.LastNotice is null ? _tab : 3);
        // 앱을 열 때와 프로젝트에서 돌아올 때 이어 둔 작품을 맞춘다 (PLATFORM S10). 원고가 닫혀 있는 자리라 받아도 된다.
        _sync.Changed += OnSync;
        _ = _sync.SyncAllAsync();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _sync.Changed -= OnSync;
        base.OnDetachedFromVisualTree(e);
    }

    void OnSync() { if (_tab == 0) _body.Content = ProjectList(); }

    void Show(int tab)
    {
        _tab = tab;
        _bar.Content = Ui.TabBar(Tabs, tab, Show);
        _body.Content = tab switch
        {
            0 => ProjectList(),
            1 => new MarketView(),
            2 => new LibraryView(_main),
            _ => new AccountView(),
        };
    }

    Control ProjectList()
    {
        Projects = Workspace.List();
        var list = new StackPanel();
        if (_notice is not null) list.Children.Add(Ui.Placeholder("서버와 맞추기", _notice));
        foreach (var project in Projects)
        {
            var place = AppState.Data.Places.GetValueOrDefault(project.Id);
            var where = project.Problem ?? place?.Where ?? (project.Stories.Count == 0 ? "이야기가 없다" : "처음부터");
            var open = Ui.Row(Ui.Bold(project.Name), Ui.Small(where), Ui.Small(_sync.StateOf(project).Text));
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
            list.Children.Add(Ui.Placeholder("작품이 없다", "위의 「＋ 견본」을 누르면 견본 작품 「모래 시장」을 받아 연다. 「＋ 새 작품」은 보관함에 담아 둔 원고와 재료로 만든다. 다른 기기에서 서버에 올린 작품은 「계정」에서 로그인하면 여기에 선다."));
        // 서버에 있고 이 기기에 없는 작품. 다른 기기에서 올린 것이다.
        var remote = _sync.RemoteOnly();
        if (remote.Count > 0)
            list.Children.Add(new TextBlock { Text = "서버에 있는 작품 — 누르면 이 기기로 가져온다", Classes = { "small" }, Margin = new Thickness(14, 14, 14, 4) });
        foreach (var work in remote)
        {
            var head = work.Head!;
            var fetch = Ui.Row(Ui.Bold(work.Name), Ui.Small($"파일 {head.FileCount}개 · {LibraryDesk.SizeText(head.TotalSize)} · {head.Device}에서 {head.CreatedAt.ToLocalTime():yyyy-MM-dd HH:mm}"));
            fetch.Name = "Fetch-" + work.Name;
            fetch.Click += (_, _) => Working = FetchAsync(work);
            list.Children.Add(fetch);
        }
        var tests = Ui.Row(Ui.Small("시험 화면 (제작 준비 P1~P4)"));
        tests.Name = "Tests";
        tests.Click += (_, _) => _main?.Go(new HomeView(_main));
        list.Children.Add(tests);
        // 내용을 갈면 틀이 맨 위로 돌아간다. 다시 놓인 뒤에 보던 자리로 돌린다.
        var offset = _scroll.Offset;
        _scroll.Content = list;
        if (offset.Y > 0) Avalonia.Threading.Dispatcher.UIThread.Post(() => _scroll.Offset = offset, Avalonia.Threading.DispatcherPriority.Loaded);
        return _scroll;
    }

    internal ScrollViewer Scroll => _scroll;

    async Task FetchAsync(Ked.Server.Client.ServerWork work)
    {
        _notice = $"「{work.Name}」을(를) 가져오는 중이다…";
        OnSync();
        var (project, problem) = await _sync.FetchAsync(work);
        _notice = project is null ? $"「{work.Name}」을(를) 가져오지 못했다. {problem}" : null;
        OnSync();
    }
}
