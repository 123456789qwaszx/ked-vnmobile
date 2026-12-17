using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Ked.Server.Client;
using Km.Ui.Work;

namespace Km.Ui.Views;

public enum ProjectTab { Home = -1, Script = 0, Staging = 1, Casting = 2, Assets = 3 }

/// <summary>
/// 프로젝트 안. 아래 메뉴는 대본 · 연출 · 배정 · 재료다 (Q1-00 채택 3).
/// 뒤로 가기는 한 단계씩이다: 메뉴의 화면 → 프로젝트 홈 → 목록. 위쪽 ←와 기기의 뒤로가 같은 곳으로 간다 (화면 검토 R01).
/// 키보드가 올라와 있는 동안에는 아래 메뉴를 감춘다.
/// </summary>
public sealed class ProjectView : UserControl, IBackAware, ILeave
{
    readonly Border _shade = new() { IsVisible = false, Background = new SolidColorBrush(Colors.Black, 0.35) };
    readonly Border _sheet = new() { IsVisible = false, VerticalAlignment = VerticalAlignment.Bottom, BorderThickness = new Thickness(0, 1, 0, 0), CornerRadius = new CornerRadius(12, 12, 0, 0) };
    PlayerLink? _player;
    readonly SyncDesk _sync = SyncDesk.Current;
    readonly TextBox _publishName = new() { Name = "HomePublishName", PlaceholderText = "서버에 올릴 이름", FontSize = 15, Margin = new Thickness(14, 0, 14, 8) };
    string? _syncNotice;
    bool _renaming;

    internal string? SyncNotice => _syncNotice;
    internal Task Syncing { get; private set; } = Task.CompletedTask;

    static readonly string[] Tabs = ["대본", "연출", "배정", "재료"];
    readonly ContentControl _top = new();
    readonly ContentControl _body = new();
    readonly ContentControl _bar = new();
    IInputPane? _pane;

    public MainView? Main { get; }
    public ProjectEntry Project { get; }
    public ProjectTab Tab { get; private set; }
    public StoryEntry? Story { get; private set; }
    public StorySession? Session { get; private set; }
    /// <summary>연출의 화면을 모르는 쪽. 이야기를 연 뒤에 있다.</summary>
    public StagingDesk? Desk { get; private set; }
    public string? SessionProblem { get; private set; }
    /// <summary>대본에서 「연출 →」이나 점, 딱지로 넘어올 때의 줄. 연출 화면이 받아 간다.</summary>
    public (string LineId, bool Lost)? StagingTarget { get; set; }
    /// <summary>이 폭부터 두 기둥으로 선다. 그보다 좁으면(폰 · Player와 나눈 태블릿) 화면 하나다.</summary>
    public const double WideAt = 840;
    bool _wide;
    (string LineId, bool FromScript)? _keepLine;

    /// <summary>지금 고치는 화면. 두 기둥이면 오른쪽 것이다.</summary>
    Control? Active => _body.Content is SplitView split ? split.Primary : _body.Content as Control;
    internal Control? Body => Active;
    internal Control? Side => (_body.Content as SplitView)?.Secondary;
    internal bool Wide => _wide;

    public ProjectView(MainView? main, ProjectEntry project, ProjectTab tab)
    {
        Main = main;
        Project = project;
        var place = AppState.Place(project.Id);
        Story = project.Stories.FirstOrDefault(s => s.Name == place.Story) ?? project.Stories.FirstOrDefault();
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        grid.Children.Add(_top);
        Grid.SetRow(_body, 1); grid.Children.Add(_body);
        Grid.SetRow(_bar, 2); grid.Children.Add(_bar);
        Grid.SetRowSpan(_shade, 3); grid.Children.Add(_shade);
        Grid.SetRowSpan(_sheet, 3); grid.Children.Add(_sheet);
        _shade.PointerPressed += (_, _) => CloseSheet();
        Content = new InputPaneAwareDecorator { Behavior = InputPaneAwareBehavior.Resize, Child = grid };
        Show(tab);
    }

    StorySession? EnsureSession()
    {
        if (Session is not null || Story is null) return Session;
        try
        {
            Session = StorySession.Open(Project, Story);
            Desk = new StagingDesk(Session);
            // 저장한 뒤에 스스로 올린다 (PLATFORM S10).
            Session.Merged += () => _sync.NoteSaved(Project);
            SessionProblem = null;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            SessionProblem = e.Message;
        }
        return Session;
    }

    public void Show(ProjectTab tab)
    {
        LeaveBody();
        // 배정과 재료는 원고를 거치지 않고 파일을 고친다. 그 화면을 떠날 때 올린다.
        if (Tab is ProjectTab.Casting or ProjectTab.Assets && tab != Tab) _sync.NoteSaved(Project);
        Tab = tab;
        var place = AppState.Place(Project.Id);
        var target = StagingTarget;
        StagingTarget = null;
        _body.Content = tab switch
        {
            ProjectTab.Home => Home(),
            ProjectTab.Script => EnsureSession() is { } session ? ScriptBody(session, place) : Problem(),
            ProjectTab.Staging when EnsureSession() is { } session && Desk is { } desk => StagingBody(session, desk, place, target),
            ProjectTab.Staging => Problem(),
            ProjectTab.Casting => Story is { } story ? new CastingView(this, Project, story) : Problem(),
            _ => new AssetsView(this, Project),
        };
        RefreshTop();
    }

    Control Problem() => Ui.Placeholder("열지 못했다", SessionProblem ?? (Story is null ? "이 프로젝트에는 이야기가 없다." : "까닭을 알 수 없다."));

    /// <summary>위 막대와 아래 막대를 다시 짓는다. 화면이 제 제목과 단추를 올린다. 아래 메뉴 자리를 제 것으로 쓰는 화면도 있다.</summary>
    public void RefreshTop()
    {
        var bottom = (Active as IBottomBar)?.BottomBar;
        if (bottom is null) _bar.Content = Ui.TabBar(Tabs, (int)Tab, i => Show((ProjectTab)i));
        else if (!ReferenceEquals(_bar.Content, bottom)) { _bar.Content = null; Detach(bottom); _bar.Content = bottom; }
        var chrome = Active as IChrome;
        var back = Ui.Tap("←", chrome?.BackName ?? (Tab == ProjectTab.Home ? "프로젝트 목록으로" : "프로젝트 홈으로"));
        back.Name = "Back";
        back.Click += (_, _) => Main?.Back();
        if (chrome is not null)
        {
            Detach(chrome.ChromeTitle);
            foreach (var action in chrome.ChromeActions) Detach(action);
            _top.Content = Ui.TopBar(back, chrome.ChromeTitle, [.. chrome.ChromeActions]);
        }
        else
        {
            _top.Content = Ui.TopBar(back, Ui.Title(Project.Name, Tab == ProjectTab.Home ? "프로젝트 홈" : Story?.Name), Ui.Small(_sync.Short(Project)));
        }
    }

    static void Detach(Control control)
    {
        if (control.Parent is Panel panel) panel.Children.Remove(control);
        else if (control.Parent is ContentControl host) host.Content = null;
    }

    /// <summary>대본에서 그 줄을 들고 연출로 간다. 돌아올 때는 대본의 그 자리다.</summary>
    public void OpenStaging(string lineId, bool lost)
    {
        StagingTarget = (lineId, lost);
        Show(ProjectTab.Staging);
    }

    /// <summary>연출의 줄 목록에서 한 줄을 연다.</summary>
    public void OpenStagingLine(string lineId, bool fromScript)
    {
        if (EnsureSession() is not { } session || Desk is not { } desk) return;
        var line = new StagingLineView(this, session, desk, AppState.Place(Project.Id).Staging, lineId, fromScript);
        if (Tab == ProjectTab.Staging && _body.Content is SplitView split)
        {
            // 두 기둥이면 오른쪽만 바꾼다. 줄 목록은 그대로 서 있다.
            (split.Primary as ILeave)?.OnLeave();
            split.SetPrimary(line);
            (split.Secondary as StagingListView)?.Refresh();
        }
        else
        {
            LeaveBody();
            Tab = ProjectTab.Staging;
            _body.Content = line;
        }
        RefreshTop();
    }

    /// <summary>한 줄에서 나간다. 대본에서 왔으면 대본의 그 자리로, 줄 목록에서 왔으면 줄 목록으로 (Q1-02 계획 5절).</summary>
    public void CloseStagingLine(bool toScript) =>
        Show(toScript ? ProjectTab.Script : _body.Content is SplitView ? ProjectTab.Home : ProjectTab.Staging);

    // ── 넓은 화면 ──
    void LeaveBody()
    {
        if (_body.Content is SplitView split)
        {
            (split.Primary as ILeave)?.OnLeave();
            (split.Secondary as ILeave)?.OnLeave();
        }
        else (_body.Content as ILeave)?.OnLeave();
    }

    /// <summary>대본 — 넓으면 왼쪽에 목차를 세운다 (화면 시안 Q1-01 3절).</summary>
    Control ScriptBody(StorySession session, ProjectPlace place)
    {
        var script = new ScriptView(this, session, place);
        if (!_wide) return script;
        var toc = new TocView(null, session, place, script.Now, null, null, script.GoEpisode, embedded: true);
        script.EpisodeChanged += () => toc.SetNow(script.Now);
        return new SplitView(toc, script);
    }

    /// <summary>연출 — 넓으면 왼쪽에 줄 목록, 오른쪽에 한 줄을 나란히 둔다 (화면 시안 Q1-00 4절). 좁으면 하나씩이다.</summary>
    Control StagingBody(StorySession session, StagingDesk desk, ProjectPlace place, (string LineId, bool Lost)? target)
    {
        // 폭이 바뀌어 다시 서는 것이면 고치던 줄을 그대로 연다.
        var keep = _keepLine;
        _keepLine = null;
        var fromScript = target is not null || keep?.FromScript == true;
        if (!_wide)
            return (target?.LineId ?? keep?.LineId) is { } open
                ? new StagingLineView(this, session, desk, place.Staging, open, fromScript)
                : new StagingListView(this, session, desk, place.Staging, place.Staging.LineId ?? place.LineId);
        var list = new StagingListView(this, session, desk, place.Staging, target?.LineId ?? keep?.LineId ?? place.Staging.LineId ?? place.LineId);
        var lineId = target?.LineId ?? keep?.LineId ?? place.Staging.LineId ?? (list.Episode is { } episode ? desk.Rows(episode).FirstOrDefault()?.LineId : null);
        if (lineId is null || desk.Read(lineId) is null) return list;
        place.Staging.LineId = lineId;
        return new SplitView(list, new StagingLineView(this, session, desk, place.Staging, lineId, fromScript));
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        var wide = e.NewSize.Width >= WideAt;
        if (wide == _wide) return;
        _wide = wide;
        // 폭이 바뀌어 기둥의 수가 달라진다. 자리(줄 · 커서 · 바늘 · 고른 것)는 적어 둔 것으로 다시 선다.
        if (Tab is ProjectTab.Script or ProjectTab.Staging)
        {
            if (Tab == ProjectTab.Staging && Active is StagingLineView line) _keepLine = (line.LineId, line.FromScript);
            Show(Tab);
        }
    }

    // ── Player ──
    public PlayerLink Player => _player ??= new PlayerLink(Project);
    /// <summary>돌고 있는 넘기기. 시험이 기다린다.</summary>
    internal Task Playing { get; private set; } = Task.CompletedTask;
    internal string? SheetTitle => _sheet.IsVisible ? _sheet.Tag as string : null;

    /// <summary>
    /// 재생을 고르는 시트 (PLAN M9, Q1-02 계획 5절). 줄부터 재생은 Player의 이어하기 저장을 바꾸므로 그렇다고 적어 둔다.
    /// 미리 보기와 「이 시각 확인」은 저장을 건드리지 않는다.
    /// </summary>
    public void OpenPlaySheet(string lineId, int number, string? firstLineId)
    {
        var list = new StackPanel();
        void Item(string name, string title, string sub, PlayerAsk ask)
        {
            var row = Ui.Row(Ui.Bold(title), Ui.Small(sub));
            row.Name = name;
            row.Click += (_, _) => { CloseSheet(); SendToPlayer(ask); };
            list.Children.Add(row);
        }
        Item("PlayFromLine", $"▶ {number}번째 줄부터 재생", "Player의 이어하기 저장이 이 자리로 바뀐다.", new PlayerAsk(PlayKind.FromLine, lineId));
        if (firstLineId is not null && firstLineId != lineId)
            Item("PlayFromFirst", "▶ 이 에피소드의 첫 줄부터 재생", "Player의 이어하기 저장이 이 자리로 바뀐다.", new PlayerAsk(PlayKind.FromLine, firstLineId));
        Item("PlayPreview", $"◎ {number}번째 줄만 미리 보기", "저장을 건드리지 않는다.", new PlayerAsk(PlayKind.Preview, lineId));
        Item("PlayOpen", "Player만 열기", "작품을 넘기고 연다. 이어하기는 그대로다.", new PlayerAsk(PlayKind.Open, null));

        var target = Ui.Row(Ui.Small($"받는 앱: {PlayerLink.TargetText}" + (PlayerLink.SplitScreen ? " · 화면을 나눠 놓았다. 옆에 띄운다." : "")), Ui.Small("누르면 바꾼다."));
        target.Name = "PlayTarget";
        target.Click += (_, _) => OpenTargetSheet();
        list.Children.Add(target);
        OpenSheet("Player에서 보기", list);
    }

    void OpenTargetSheet()
    {
        var box = new TextBox { Text = PlayerLink.ChosenTarget ?? "", PlaceholderText = Handoff.Handoff.PlayerTarget, FontSize = 15, Name = "TargetBox" };
        var ok = Ui.Tap("바꾸기");
        ok.Name = "TargetOk";
        ok.Click += (_, _) => { PlayerLink.SetTarget(box.Text); CloseSheet(); (Body as IPlayerHost)?.PlayerStatus("받는 앱: " + PlayerLink.TargetText); };
        var panel = new StackPanel { Margin = new Thickness(14, 6, 14, 14), Spacing = 8 };
        panel.Children.Add(Ui.Small($"받는 앱의 이름(앱 ID)을 적는다. 비우면 Player({Handoff.Handoff.PlayerTarget})에 먼저 넘기고, 깔려 있지 않으면 받는 쪽 흉내({Handoff.Handoff.StubTarget})에 넘긴다."));
        panel.Children.Add(box);
        panel.Children.Add(ok);
        OpenSheet("받는 앱", panel);
    }

    /// <summary>Player에 넘긴다. 쓰던 것을 먼저 저장하고 합친다. 결과는 지금의 화면이 알린다.</summary>
    public void SendToPlayer(PlayerAsk ask, bool quiet = false) => Playing = SendToPlayerAsync(ask, quiet);

    async Task SendToPlayerAsync(PlayerAsk ask, bool quiet)
    {
        if (EnsureSession() is not { } session) return;
        var host = Body as IPlayerHost;
        try
        {
            if (host is not null && !await host.FlushAsync())
            {
                host.PlayerNotice("고친 것을 저장하지 못해 넘기지 않았다.", null, null);
                return;
            }
            if (!quiet) host?.PlayerStatus("Player로 넘기는 중…");
            var result = await Player.SendAsync(session, ask, PlayerLink.SplitScreen);
            host = Body as IPlayerHost;   // 돌아왔을 때의 화면
            if (host is null) return;
            switch (result.State)
            {
                case PlayerState.Applied or PlayerState.Shown:
                    host.PlayerStatus(result.Text);
                    host.PlayerDone(ask, result);
                    break;
                case PlayerState.Stale or PlayerState.Busy:
                    if (!quiet) host.PlayerStatus(result.Text);
                    break;
                case PlayerState.NoApp:
                    host.PlayerStatus("넘기지 못했다");
                    host.PlayerNotice(result.Text, "받는 앱 바꾸기", OpenTargetSheet);
                    break;
                default:
                    host.PlayerStatus("넘기지 못했다");
                    // 실패를 일반 재생으로 바꿔 보내지 않는다. 같은 요청을 다시 보낼 수 있을 뿐이다.
                    host.PlayerNotice(result.Text, result.CanRetry ? "다시 보내기" : null, result.CanRetry ? () => SendToPlayer(ask) : null);
                    break;
            }
        }
        catch (Exception e)
        {
            CrashLog.Write("Player로 넘기기", e);
            (Body as IPlayerHost)?.PlayerNotice("넘기다 멈췄다. " + e.Message, null, null);
        }
    }

    /// <summary>연출 원고가 밖에서 통째로 바뀌었다(연출 초안을 넣었다). 열어 둔 이야기를 놓는다 — 다음에 쓸 때 다시 연다.</summary>
    public void ReopenStory()
    {
        Session = null;
        Desk = null;
    }

    // ── 시트 ──
    /// <summary>아래에서 올라오는 시트. 기기의 뒤로 가기는 이것부터 닫는다.</summary>
    public void OpenSheet(string title, Control content)
    {
        var close = Ui.Tap("✕", "닫기");
        close.Name = "PlaySheetClose";
        close.Click += (_, _) => CloseSheet();
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(14, 6, 6, 0) };
        head.Children.Add(new TextBlock { Text = title, FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center });
        Grid.SetColumn(close, 1); head.Children.Add(close);
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        grid.Children.Add(head);
        var scroll = new ScrollViewer { Content = content };
        Grid.SetRow(scroll, 1); grid.Children.Add(scroll);
        _sheet.Background = (TopLevel.GetTopLevel(this) as Window)?.Background ?? Application.Current?.FindResource("SystemControlBackgroundAltHighBrush") as IBrush ?? Brushes.White;
        _sheet.BorderBrush = Ui.Line;
        _sheet.MaxHeight = Math.Max(240, Bounds.Height * 0.8);
        _sheet.Child = grid;
        _sheet.Tag = title;
        _shade.IsVisible = _sheet.IsVisible = true;
    }

    public void CloseSheet()
    {
        _shade.IsVisible = _sheet.IsVisible = false;
        _sheet.Child = null;
    }

    Control Home()
    {
        var place = AppState.Place(Project.Id);
        var list = new StackPanel();
        var resume = Ui.Row(Ui.Bold("이어서 쓰기"), Ui.Small(place.Where ?? "처음부터"));
        resume.Name = "HomeResume";
        resume.Click += (_, _) => Show(ProjectTab.Script);
        list.Children.Add(resume);
        if (Session is { ReviewCount: > 0 } session)
        {
            var review = Ui.Row(Ui.Bold($"다시 볼 것 {session.ReviewCount}줄"), Ui.Small("연출의 줄 목록에서 본다"));
            review.Click += (_, _) => { place.Staging.Filter = "review"; Show(ProjectTab.Staging); };
            list.Children.Add(review);
        }
        var store = Ui.Row(Ui.Bold("보관함에 담기"), Ui.Small("이 작품의 원고와 재료를 담아 둔다. 새 작품을 만들 때 고른다."));
        store.Name = "HomeStore";
        store.Click += (_, _) => Main?.Go(new StoreView(Main, Project));
        list.Children.Add(store);
        AddSyncRows(list);
        if (Project.Stories.Count > 1)
        {
            list.Children.Add(new TextBlock { Text = "이야기", Classes = { "small" }, Margin = new Thickness(14, 12, 14, 4) });
            foreach (var story in Project.Stories)
            {
                var pick = Ui.Row(Ui.Bold((story == Story ? "● " : "○ ") + story.Name));
                pick.Click += (_, _) => { Story = story; Session = null; place.Story = story.Name; place.ChapterId = place.EpisodeId = place.LineId = null; AppState.Save(); Show(ProjectTab.Home); };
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

    // ── 서버와 맞추기 (PLAN M11 · PLATFORM S10) ──
    void AddSyncRows(StackPanel list)
    {
        var state = _sync.StateOf(Project);
        if (!state.Linked && !ServerDesk.Current.SignedIn) return;   // 서버를 쓰지 않는 사람에게는 보이지 않는다
        if (_syncNotice is not null) list.Children.Add(Ui.Placeholder("서버와 맞추기", _syncNotice));
        if (!state.Linked)
        {
            var publish = Ui.Row(Ui.Bold("서버에 올리기"), Ui.Small("이 작품을 서버에 올려 다른 기기와 맞춘다. 올린 뒤에는 저장할 때마다 스스로 맞춘다."));
            publish.Name = "HomePublish";
            publish.Click += (_, _) => Syncing = PublishAsync();
            list.Children.Add(publish);
            if (_renaming)
            {
                // 이름 칸은 하나를 다시 쓴다(적던 글이 남는다). 앞의 화면에서 떼어 붙인다.
                (_publishName.Parent as Panel)?.Children.Remove(_publishName);
                list.Children.Add(_publishName);
            }
            return;
        }
        var row = state.Mark == SyncMark.Conflicts
            ? Ui.Row(Ui.Bold("고르기"), Ui.Small(state.Text), Ui.Small("고를 때까지 이 작품은 올라가지 않는다. 받는 것은 계속한다."))
            : Ui.Row(Ui.Bold("지금 맞추기"), Ui.Small(state.Text));
        row.Name = "HomeSync";
        row.IsEnabled = state.Mark != SyncMark.Working;
        row.Click += (_, _) =>
        {
            if (state.Mark == SyncMark.Conflicts) Main?.Go(new ConflictView(Main, Project));
            else Syncing = SyncNowAsync();
        };
        list.Children.Add(row);
        if (_sync.KeptOf(Project) is { Count: > 0 } kept)
        {
            var open = Ui.Row(Ui.Bold($"밀려난 것 {kept.Count}개"), Ui.Small("두 기기에서 다르게 고친 것을 고를 때 고르지 않은 쪽이다. 내용을 보고 되찾을 수 있다."));
            open.Name = "HomeKept";
            open.Click += (_, _) => Main?.Go(new KeptView(Main, Project));
            list.Children.Add(open);
        }
        if (_sync.SkippedOf(Project) is { Count: > 0 } skipped)
            list.Children.Add(Ui.Placeholder($"맞추지 않는 파일 {skipped.Count}개", "이름이 다른 기기에서 쓸 수 없는 꼴이다: " + string.Join(" · ", skipped.Take(5))));
    }

    async Task PublishAsync()
    {
        var name = _renaming ? _publishName.Text ?? "" : Project.Name;
        _syncNotice = "서버에 올리는 중이다…";
        RefreshHome();
        _syncNotice = await _sync.PublishAsync(Project, name);
        // 이름이 겹쳤으면 다른 이름을 적게 한다.
        if (_syncNotice is not null && !_sync.StateOf(Project).Linked && !_renaming)
        {
            _renaming = true;
            _publishName.Text = Project.Name;
        }
        RefreshHome();
    }

    /// <summary>지금 맞춘다. 쓰던 것을 먼저 저장하고, 받은 것이 있으면 작품을 다시 연다 — 열어 둔 원고가 받은 파일과 어긋나지 않게.</summary>
    async Task SyncNowAsync()
    {
        _syncNotice = null;
        if (Session is { } session) await session.SettleAsync();
        var result = await _sync.SyncAsync(Project);
        if (result is null) return;
        _syncNotice = result.Outcome switch
        {
            SyncOutcome.Synced when result.Received + result.Sent == 0 => null,
            SyncOutcome.Synced => $"맞췄다. 받은 것 {result.Received} · 올린 것 {result.Sent}.",
            SyncOutcome.Conflicts => $"받은 것 {result.Received}. 두 기기에서 다르게 고친 것이 {result.Conflicts}개 있다. 「고르기」에서 고른다.",
            _ => null,   // 까닭은 상태 줄에 있다
        };
        if (result.Received > 0 && Workspace.Read(Project.Folder) is { } fresh && Main?.Current == this)
            Main.Replace(new ProjectView(Main, fresh, ProjectTab.Home) { _syncNotice = _syncNotice });
        else RefreshHome();
    }

    void RefreshHome()
    {
        if (Tab != ProjectTab.Home) return;
        _body.Content = Home();
        RefreshTop();
    }

    /// <summary>메뉴의 화면에서는 홈으로 한 단계. 홈에서는 틀이 목록으로 데려간다.</summary>
    public bool HandleBack()
    {
        if (_sheet.IsVisible) { CloseSheet(); return true; }
        if (Active is IBackAware inner && inner.HandleBack()) { RefreshTop(); return true; }
        if (Side is IBackAware side && side.HandleBack()) { RefreshTop(); return true; }
        if (Tab == ProjectTab.Home) return false;
        Show(ProjectTab.Home);
        return true;
    }

    public void OnLeave() => LeaveBody();

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _pane = TopLevel.GetTopLevel(this)?.InputPane;
        if (_pane is not null) { _pane.StateChanged += OnPane; _bar.IsVisible = _pane.State != InputPaneState.Open; }
        _sync.Changed += RefreshHome;
        // 다른 화면(고르기 · 밀려난 것)에 가 있는 동안 바뀐 것을 돌아오자마자 보인다.
        RefreshHome();
        _ = _sync.RefreshAsync(Project);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_pane is not null) _pane.StateChanged -= OnPane;
        _sync.Changed -= RefreshHome;
        base.OnDetachedFromVisualTree(e);
    }

    void OnPane(object? sender, InputPaneStateEventArgs e) => _bar.IsVisible = e.NewState != InputPaneState.Open;
}
