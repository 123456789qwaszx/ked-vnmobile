using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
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
    internal Control? Body => _body.Content as Control;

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
        (_body.Content as ILeave)?.OnLeave();
        Tab = tab;
        var place = AppState.Place(Project.Id);
        var target = StagingTarget;
        StagingTarget = null;
        _body.Content = tab switch
        {
            ProjectTab.Home => Home(),
            ProjectTab.Script => EnsureSession() is { } session ? new ScriptView(this, session, place) : Problem(),
            ProjectTab.Staging when EnsureSession() is { } session && Desk is { } desk => target is { } t
                ? new StagingLineView(this, session, desk, place.Staging, t.LineId, fromScript: true)
                : new StagingListView(this, session, desk, place.Staging, place.Staging.LineId ?? place.LineId),
            ProjectTab.Staging => Problem(),
            ProjectTab.Casting => Ui.Placeholder("배정", "인물과 장면 배정, 연출 초안 적용. 화면 검토가 끝난 뒤 짓는다."),
            _ => Ui.Placeholder("재료", "인물 · 그림 · 소리. 화면 검토가 끝난 뒤 짓는다."),
        };
        RefreshTop();
    }

    Control Problem() => Ui.Placeholder("열지 못했다", SessionProblem ?? (Story is null ? "이 프로젝트에는 이야기가 없다." : "까닭을 알 수 없다."));

    /// <summary>위 막대와 아래 막대를 다시 짓는다. 화면이 제 제목과 단추를 올린다. 아래 메뉴 자리를 제 것으로 쓰는 화면도 있다.</summary>
    public void RefreshTop()
    {
        var bottom = (_body.Content as IBottomBar)?.BottomBar;
        if (bottom is null) _bar.Content = Ui.TabBar(Tabs, (int)Tab, i => Show((ProjectTab)i));
        else if (!ReferenceEquals(_bar.Content, bottom)) { _bar.Content = null; Detach(bottom); _bar.Content = bottom; }
        var chrome = _body.Content as IChrome;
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
            _top.Content = Ui.TopBar(back, Ui.Title(Project.Name, Tab == ProjectTab.Home ? "프로젝트 홈" : Story?.Name), Ui.Small("기기에 저장됨"));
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
        (_body.Content as ILeave)?.OnLeave();
        Tab = ProjectTab.Staging;
        _body.Content = new StagingLineView(this, session, desk, AppState.Place(Project.Id).Staging, lineId, fromScript);
        RefreshTop();
    }

    /// <summary>한 줄에서 나간다. 대본에서 왔으면 대본의 그 자리로, 줄 목록에서 왔으면 줄 목록으로 (Q1-02 계획 5절).</summary>
    public void CloseStagingLine(bool toScript) => Show(toScript ? ProjectTab.Script : ProjectTab.Staging);

    /// <summary>Player에 묻는다. <paramref name="at"/>이 있으면 「이 시각 확인」, 없으면 「이 줄부터」다.</summary>
    public void AskPlayer(StagingLineView from, string lineId, SeekPoint? at) =>
        from.ShowNotice("Player로 넘기는 것은 4단계에서 잇는다.");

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

    /// <summary>메뉴의 화면에서는 홈으로 한 단계. 홈에서는 틀이 목록으로 데려간다.</summary>
    public bool HandleBack()
    {
        if (_body.Content is IBackAware inner && inner.HandleBack()) { RefreshTop(); return true; }
        if (Tab == ProjectTab.Home) return false;
        Show(ProjectTab.Home);
        return true;
    }

    public void OnLeave() => (_body.Content as ILeave)?.OnLeave();

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _pane = TopLevel.GetTopLevel(this)?.InputPane;
        if (_pane is not null) { _pane.StateChanged += OnPane; _bar.IsVisible = _pane.State != InputPaneState.Open; }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_pane is not null) _pane.StateChanged -= OnPane;
        base.OnDetachedFromVisualTree(e);
    }

    void OnPane(object? sender, InputPaneStateEventArgs e) => _bar.IsVisible = e.NewState != InputPaneState.Open;
}
