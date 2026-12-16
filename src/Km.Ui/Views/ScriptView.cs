using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Platform;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Km.Ui.Work;
using Vn.Authoring.Model;

namespace Km.Ui.Views;

/// <summary>위 막대에 제 것을 올리는 화면.</summary>
public interface IChrome
{
    Control ChromeTitle { get; }
    IReadOnlyList<Control> ChromeActions { get; }
    string BackName { get; }
}

/// <summary>
/// 대본 — 에피소드 하나의 글. 줄마다 화자와 글 칸이 있다 (결정 D11, 화면 시안 screen-review/rev2/Q1-01.html).
///
/// - 쓰다가 멈추면 기기에 저장한다. 저장 단추는 없다.
/// - 그 줄을 떠날 때(다른 줄 · 키보드 닫기 · 다른 화면 · 다른 앱) 내보내고 연출과 합친다 (결정 D9).
/// - 다른 화면에 다녀와도 쓰던 줄과 커서, 고른 범위가 그대로다 (화면 검토 R02).
/// - 목차로 다른 에피소드에 가 있는 동안에는 뒤로 가기가 쓰던 곳으로 데려간다 (결정 D8).
/// 글 서식은 아직 그리지 않는다. 글만 고쳐도 서식은 도메인이 지킨다.
/// </summary>
public sealed class ScriptView : UserControl, IBackAware, ILeave, IChrome, IPlayerHost
{
    sealed class RowUi
    {
        public required string CardId;
        public required string LineId;
        public required string Speaker;
        public required Border Root;
        public required TextBlock Num;
        public required Button SpeakerButton;
        public required StackPanel Marks;
        public required TextBox Box;
        public required FormatOverlay Overlay;
        /// <summary>모델에 들어가 있는 글. 글 칸의 글이 이것과 다르면 아직 넣지 않은 것이다.</summary>
        public required string Text;
        public bool Pending;
    }

    sealed record Spot(string Chapter, string Episode, string? LineId, int Start, int End, double Scroll, bool Keyboard, string Label);

    readonly ProjectView _owner;
    bool _saved = true;
    readonly StorySession _session;
    readonly ProjectPlace _place;
    readonly List<RowUi> _rows = [];
    readonly StackPanel _panel = new();
    readonly ScrollViewer _scroll = new();
    readonly Border _retStrip = new() { IsVisible = false, Padding = new Thickness(12, 6) };
    readonly Border _notice = new() { IsVisible = false, Padding = new Thickness(12, 6), BorderThickness = new Thickness(3, 0, 0, 0), BorderBrush = Brush.Parse("#B5431C") };
    readonly Border _bar = new() { IsVisible = false, Padding = new Thickness(8, 6), BorderThickness = new Thickness(0, 1, 0, 0) };
    readonly Button _titleButton = new() { Focusable = false, Background = Brushes.Transparent, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(8, 2), MinHeight = 44 };
    readonly TextBlock _saveText = new() { Classes = { "small" }, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 96, TextWrapping = TextWrapping.Wrap, Text = "기기에 저장됨" };
    readonly Button _undo = Ui.Tap("↶", "되돌리기");
    readonly Button _play = Ui.Tap("▶", "고른 줄부터 재생");
    readonly Button _q1 = Ui.Tap(""), _q2 = Ui.Tap(""), _all = Ui.Tap("화자 ▾", "전체 화자에서 고르기"), _next = Ui.Tap("↵ 다음 줄", "아래에 다음 줄 만들기"), _stage = Ui.Tap("연출 →", "이 줄의 연출로");
    readonly DispatcherTimer _pause = new() { Interval = TimeSpan.FromMilliseconds(600) };
    readonly Button _fmtStage = Ui.Tap("연출 →", "이 줄의 연출로");
    Control? _speakerBar, _formatBar, _swatchBar;
    WriterStyleKind? _swatches;   // 색을 고르는 중이면 무엇의 색인가
    bool _barQueued;
    string _chapter = "", _episode = "";
    Spot? _ret, _resume, _lastFocus;
    IInputPane? _pane;
    IActivatableLifetime? _life;
    bool _building, _paneOpen;
    Task _merging = Task.CompletedTask;

    public Control ChromeTitle => _titleButton;
    public IReadOnlyList<Control> ChromeActions => [_saveText, _undo, _play];
    public string BackName => Away ? "쓰던 곳으로" : "프로젝트 홈으로";

    internal IReadOnlyList<string> LineIds => [.. _rows.Select(r => r.LineId)];
    internal IReadOnlyList<TextBox> Boxes => [.. _rows.Select(r => r.Box)];
    internal string Episode => _episode;
    internal string SaveText => _saveText.Text ?? "";
    internal string? NoticeText => _notice.IsVisible ? (_notice.Child as Grid)?.Children.OfType<TextBlock>().FirstOrDefault()?.Text : null;
    internal Task Merging => _merging;
    internal bool Away => _ret is not null && (_ret.Chapter != _chapter || _ret.Episode != _episode);
    internal string SpeakerOf(int row) => _rows[row].Speaker;
    internal void DeleteAt(int row) => Delete(_rows[row]);
    internal void PickSpeakerAt(int row) => PickSpeaker(_rows[row]);
    internal void OpenTocForTest() => OpenToc();
    internal IReadOnlyList<string> BadgesOf(int row) => [.. _rows[row].Marks.Children.OfType<Button>().Select(b => b.Content as string ?? "")];

    public ScriptView(ProjectView owner, StorySession session, ProjectPlace place)
    {
        _owner = owner; _session = session; _place = place;
        _scroll.Content = _panel;
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto") };
        grid.Children.Add(_retStrip);
        Grid.SetRow(_notice, 1); grid.Children.Add(_notice);
        Grid.SetRow(_scroll, 2); grid.Children.Add(_scroll);
        Grid.SetRow(_bar, 3); grid.Children.Add(_bar);
        Content = grid;

        _bar.BorderBrush = Ui.Line;
        var bar = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,Auto,*,Auto,Auto"), ColumnSpacing = 6 };
        foreach (var (button, column) in new[] { (_q1, 0), (_q2, 1), (_all, 2), (_next, 4), (_stage, 5) })
        {
            Grid.SetColumn(button, column);
            bar.Children.Add(button);
        }
        _bar.Child = _speakerBar = bar;
        BuildFormatBars();
        (_q1.Name, _q2.Name, _all.Name, _next.Name, _stage.Name) = ("Quick1", "Quick2", "QuickAll", "QuickNext", "QuickStage");
        _q1.Click += (_, _) => SetSpeaker(Focused(), (string)_q1.Content!);
        _q2.Click += (_, _) => SetSpeaker(Focused(), (string)_q2.Content!);
        _all.Click += (_, _) => { if (Focused() is { } row) PickSpeaker(row); };
        _next.Click += (_, _) => { if (Focused() is { } row) NewLineBelow(row); };
        _stage.Click += (_, _) => { if (Focused() is { } row) OpenStaging(row.LineId, lost: false); };
        _titleButton.Name = "ScriptTitle";
        _titleButton.Click += (_, _) => OpenToc();
        _undo.Name = "ScriptUndo";
        _undo.Click += (_, _) => Undo();
        _play.Name = "ScriptPlay";
        _play.Click += (_, _) => OpenPlay();
        _pause.Tick += (_, _) => { _pause.Stop(); SaveNow(); };
        SizeChanged += (_, e) => FitBar(e.NewSize.Width);
        _session.Merged += RefreshMarks;

        if (_place.RecentSpeakers.Count == 0) _place.RecentSpeakers.AddRange(_session.Speakers.Where(n => n != "???").Take(2));
        var start = _session.FindEpisode(_place.ChapterId, _place.EpisodeId) ?? _session.FirstEpisode();
        if (start is null) { _panel.Children.Add(Ui.Placeholder("에피소드가 없다", "이 이야기에는 아직 에피소드가 없다. 구성은 PC에서 한다.")); return; }
        Load(start.ChapterId, start.EpisodeId);
        if (_place.LineId is { } lineId && _rows.Any(r => r.LineId == lineId))
            _resume = _lastFocus = new Spot(_chapter, _episode, lineId, _place.CaretStart, _place.CaretEnd, _place.Scroll, _place.KeyboardOpen, "");
    }

    // ── 에피소드를 싣는다 ──
    /// <summary>지금 보는 에피소드.</summary>
    public (string Chapter, string Episode) Now => (_chapter, _episode);
    /// <summary>다른 에피소드로 갔다. 옆에 선 목차가 듣는다.</summary>
    public event Action? EpisodeChanged;

    void Load(string chapter, string episode)
    {
        var moved = chapter != _chapter || episode != _episode;
        _chapter = chapter; _episode = episode;
        if (moved) Dispatcher.UIThread.Post(() => EpisodeChanged?.Invoke(), DispatcherPriority.Background);
        _lastFocus = null;
        _building = true;
        _panel.Children.Clear();
        _rows.Clear();
        foreach (var card in _session.Cards(chapter, episode))
        {
            if (card.IsBranch)
                _panel.Children.Add(new Border
                {
                    Padding = new Thickness(40, 10, 12, 6), BorderThickness = new Thickness(0, 0, 0, 1), BorderBrush = Ui.Line,
                    Child = Ui.Small(card.Label + " · 분기 카드. 위의 줄에서 불러 다녀온다."),
                });
            foreach (var line in _session.Rows(card.CardId)) _panel.Children.Add(MakeRow(line).Root);
        }
        _building = false;
        Renumber();
        RefreshChrome();
    }

    void RefreshChrome()
    {
        var toc = _session.Toc();
        var scene = toc.SelectMany(c => c.Scenes).FirstOrDefault(s => s.Episodes.Any(e => e.ChapterId == _chapter && e.EpisodeId == _episode));
        var title = scene?.Episodes.First(e => e.EpisodeId == _episode).Title ?? _episode;
        var panel = Ui.Title(title + " ▾", $"{_session.Title} · {scene?.Name}");
        panel.Margin = new Thickness(0);
        _titleButton.Content = panel;
        Avalonia.Automation.AutomationProperties.SetName(_titleButton, $"목차 열기 — 지금 {title}");
        _undo.IsEnabled = _session.CanUndo;
        _retStrip.IsVisible = Away;
        if (Away)
        {
            var back = Ui.Tap("↩ 돌아가기");
            back.Name = "ScriptReturn";
            back.Click += (_, _) => GoEpisode(_ret!.Chapter, _ret.Episode);
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
            grid.Children.Add(new TextBlock { Text = "쓰던 곳 — " + _ret!.Label, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
            Grid.SetColumn(back, 1); grid.Children.Add(back);
            _retStrip.Child = grid;
        }
        _owner.RefreshTop();
    }

    RowUi MakeRow(ScriptRow line)
    {
        var num = new TextBlock { Width = 26, TextAlignment = TextAlignment.Right, FontSize = 11, Opacity = 0.7, Margin = new Thickness(0, 5, 6, 0) };
        var speaker = new Button { Focusable = false, Padding = new Thickness(6, 0), FontSize = 12.5, MinHeight = 24, Content = line.Speaker.Length > 0 ? line.Speaker : "지문", Classes = { "quiet" }, Opacity = 0.75 };
        var marks = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        var more = new Button { Focusable = false, Content = "⋯", Padding = new Thickness(10, 0), MinHeight = 24, HorizontalAlignment = HorizontalAlignment.Right, Classes = { "quiet" }, Opacity = 0.6 };
        Avalonia.Automation.AutomationProperties.SetName(more, "이 줄의 메뉴");
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto"), ColumnSpacing = 6 };
        head.Children.Add(speaker);
        Grid.SetColumn(marks, 1); head.Children.Add(marks);
        Grid.SetColumn(more, 3); head.Children.Add(more);
        var box = new TextBox { Text = line.Text, TextWrapping = TextWrapping.Wrap, FontSize = 16, AcceptsReturn = false, PlaceholderText = "대사를 쓴다", Classes = { "line" } };
        // 글 칸 위에 서식을 겹쳐 그린다. 글 칸은 그대로다 (FormatOverlay).
        var overlay = new FormatOverlay(box);
        overlay.Set(_session.Marks(line.CardId, line.LineId), line.Text);
        var layered = new Panel();
        layered.Children.Add(box);
        layered.Children.Add(overlay);
        var body = new StackPanel { Spacing = 0 };
        body.Children.Add(head);
        body.Children.Add(layered);
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        grid.Children.Add(num);
        Grid.SetColumn(body, 1); grid.Children.Add(body);
        var root = new Border { Padding = new Thickness(8, 3, 8, 4), BorderThickness = new Thickness(0, 0, 0, 1), BorderBrush = Ui.Line, Child = grid };
        var row = new RowUi { CardId = line.CardId, LineId = line.LineId, Speaker = line.Speaker, Root = root, Num = num, SpeakerButton = speaker, Marks = marks, Box = box, Overlay = overlay, Text = line.Text };
        Avalonia.Automation.AutomationProperties.SetName(speaker, "화자 바꾸기");
        FillMarks(row);

        speaker.Click += (_, _) => PickSpeaker(row);
        var menu = new MenuFlyout();
        var add = new MenuItem { Header = "아래에 줄 추가" };
        add.Click += (_, _) => NewLineBelow(row);
        var delete = new MenuItem { Header = "삭제" };
        delete.Click += (_, _) => Delete(row);
        menu.Items.Add(add);
        menu.Items.Add(delete);
        more.Flyout = menu;

        box.GotFocus += (_, _) => { UpdateBar(); Dispatcher.UIThread.Post(() => root.BringIntoView(), DispatcherPriority.Background); };
        box.LostFocus += (_, _) =>
        {
            if (_rows.Contains(row)) _lastFocus = SpotOf(row);   // 단추를 누르면 글 칸이 먼저 초점을 잃는다. 그 전의 커서를 적어 둔다.
            Dispatcher.UIThread.Post(() => LeftLine(row), DispatcherPriority.Background);
        };
        box.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key is Key.Enter or Key.Return) { e.Handled = true; NewLineBelow(row); }
        }, RoutingStrategies.Tunnel);
        box.PropertyChanged += (_, e) =>
        {
            // 고른 범위가 생기거나 없어지면 띠가 바뀐다. 시작과 끝이 따로 바뀌므로 한 번에 모아 본다.
            if (e.Property != TextBox.SelectionStartProperty && e.Property != TextBox.SelectionEndProperty) return;
            if (_barQueued) return;
            _barQueued = true;
            Dispatcher.UIThread.Post(() => { _barQueued = false; UpdateBar(); }, DispatcherPriority.Background);
        };
        box.TextChanged += (_, _) =>
        {
            if (_building || (box.Text ?? "") == row.Text) return;
            row.Pending = true;
            _saved = false; _saveText.Text = "쓰는 중";
            _pause.Stop();
            _pause.Start();
        };
        _rows.Add(row);
        return row;
    }

    void FillMarks(RowUi row)
    {
        row.Marks.Children.Clear();
        var mark = _session.Mark(row.LineId);
        if (mark.HasStaging)
        {
            var dot = new Button { Focusable = false, Content = "●", FontSize = 9, Padding = new Thickness(10, 5), MinHeight = 24, Classes = { "quiet" }, Opacity = 0.7 };
            Avalonia.Automation.AutomationProperties.SetName(dot, "이 줄의 연출 보기");
            dot.Click += (_, _) => OpenStaging(row.LineId, lost: false);
            row.Marks.Children.Add(dot);
        }
        if (mark.Badge is { } badge)
        {
            var chip = new Button { Focusable = false, Content = badge, FontSize = 11, Padding = new Thickness(6, 1), MinHeight = 24, Background = Brushes.Transparent, Foreground = Brush.Parse("#B5431C"), BorderBrush = Brush.Parse("#B5431C"), BorderThickness = new Thickness(1) };
            chip.Click += (_, _) => OpenStaging(row.LineId, lost: true);
            row.Marks.Children.Add(chip);
        }
    }

    void RefreshMarks()
    {
        foreach (var row in _rows) FillMarks(row);
    }

    void Renumber()
    {
        for (var i = 0; i < _rows.Count; i++) _rows[i].Num.Text = (i + 1).ToString();
    }

    RowUi? Focused() => _rows.FirstOrDefault(r => r.Box.IsFocused);

    // ── 띠 ──
    void UpdateBar()
    {
        var focused = Focused();
        _bar.IsVisible = focused is not null;
        // 글자를 고르면 화자 띠가 서식 띠로 바뀐다 (화면 시안 Q1-01 4.3).
        var selecting = focused is not null && focused.Box.SelectionStart != focused.Box.SelectionEnd;
        if (!selecting) _swatches = null;
        var want = !selecting ? _speakerBar : _swatches is null ? _formatBar : _swatchBar;
        if (!ReferenceEquals(_bar.Child, want)) _bar.Child = want;
        var recent = _place.RecentSpeakers;
        _q1.Content = recent.Count > 0 ? recent[0] : "";
        _q2.Content = recent.Count > 1 ? recent[1] : "";
        _q1.IsVisible = recent.Count > 0;
        FitBar(Bounds.Width);
    }

    /// <summary>좁으면 최근 화자를 하나로 줄이고 「다음 줄」은 ↵만 남긴다 (화면 검토 R03).</summary>
    void FitBar(double width)
    {
        _q2.IsVisible = _place.RecentSpeakers.Count > 1 && width >= 350;
        _next.Content = width >= 380 ? "↵ 다음 줄" : "↵";
        _fmtStage.Content = width >= 380 ? "연출 →" : "→";
    }

    // ── 글 서식 ──
    void BuildFormatBars()
    {
        Button Make(string name, string text, string say, Action run, Action<TextBlock>? look = null)
        {
            var label = new TextBlock { Text = text, FontSize = 15 };
            look?.Invoke(label);
            var button = new Button { Name = name, Content = label, Classes = { "tap" }, Focusable = false, MinWidth = 40, Padding = new Thickness(8, 4) };
            Avalonia.Automation.AutomationProperties.SetName(button, say);
            button.Click += (_, _) => run();
            return button;
        }
        var bar = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,Auto,Auto,Auto,Auto,*,Auto"), ColumnSpacing = 4 };
        var buttons = new[]
        {
            Make("FmtBold", "가", "굵게", () => Format(WriterStyleChange.Toggle(WriterStyleKind.Bold)), t => t.FontWeight = FontWeight.Bold),
            Make("FmtItalic", "가", "기울임", () => Format(WriterStyleChange.Toggle(WriterStyleKind.Italic)), t => t.FontStyle = FontStyle.Italic),
            Make("FmtStrike", "가", "취소선", () => Format(WriterStyleChange.Toggle(WriterStyleKind.Strike)), t => t.TextDecorations = TextDecorations.Strikethrough),
            Make("FmtColor", "색", "글자색", () => { _swatches = WriterStyleKind.Color; BuildSwatches(); UpdateBar(); }, t => t.Foreground = Brush.Parse("#D32F2F")),
            Make("FmtFill", "바탕", "바탕색", () => { _swatches = WriterStyleKind.Fill; BuildSwatches(); UpdateBar(); }, t => t.Background = Brush.Parse("#FFF59D")),
            Make("FmtClear", "지움", "고른 글자의 서식 지우기", ClearFormat),
        };
        for (var i = 0; i < buttons.Length; i++) { Grid.SetColumn(buttons[i], i); bar.Children.Add(buttons[i]); }
        _fmtStage.Name = "FmtStage";
        _fmtStage.Click += (_, _) => { if (Focused() is { } row) OpenStaging(row.LineId, lost: false); };
        Grid.SetColumn(_fmtStage, 7); bar.Children.Add(_fmtStage);
        _formatBar = bar;
    }

    /// <summary>색을 고르는 띠. 정해 둔 열 가지와 「없음」이다. 글자색은 진한 색, 바탕색은 옅은 색이다(PC와 같은 값).</summary>
    void BuildSwatches()
    {
        var fill = _swatches == WriterStyleKind.Fill;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        var back = Ui.Tap("←", "서식 띠로");
        back.Name = "SwatchBack";
        back.Click += (_, _) => { _swatches = null; UpdateBar(); };
        row.Children.Add(back);
        var none = Ui.Tap("없음", fill ? "바탕색 없애기" : "글자색 없애기");
        none.Name = "SwatchNone";
        none.Click += (_, _) => Format(new WriterStyleChange(_swatches!.Value));
        row.Children.Add(none);
        foreach (var swatch in WriterSwatch.All)
        {
            var rgb = swatch.Of(fill);
            var button = new Button
            {
                Name = "Swatch-" + swatch.Key, Focusable = false, MinWidth = 40, MinHeight = 44, Padding = new Thickness(4),
                Content = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Background = new SolidColorBrush(Color.FromRgb(rgb.R, rgb.G, rgb.B)), BorderBrush = Ui.Line, BorderThickness = new Thickness(1) },
            };
            Avalonia.Automation.AutomationProperties.SetName(button, swatch.Name);
            button.Click += (_, _) => Format(new WriterStyleChange(_swatches!.Value, Color: rgb));
            row.Children.Add(button);
        }
        _swatchBar = new ScrollViewer { HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled, Content = row };
    }

    (RowUi Row, int Start, int Length)? Picked()
    {
        if (Focused() is not { } row) return null;
        var (a, b) = (Math.Min(row.Box.SelectionStart, row.Box.SelectionEnd), Math.Max(row.Box.SelectionStart, row.Box.SelectionEnd));
        return b > a ? (row, a, b - a) : null;
    }

    /// <summary>고른 글자에 모양을 입힌다. 쓰던 글부터 모델에 넣는다 — 서식의 자리는 모델의 글로 잰다.</summary>
    void Format(WriterStyleChange change)
    {
        if (Picked() is not { } picked || !Commit(picked.Row)) return;
        _session.ApplyStyle(picked.Row.CardId, picked.Row.LineId, picked.Start, picked.Length, change);
        AfterFormat(picked.Row);
    }

    void ClearFormat()
    {
        if (Picked() is not { } picked || !Commit(picked.Row)) return;
        if (!_session.ClearStyle(picked.Row.CardId, picked.Row.LineId, picked.Start, picked.Length)) return;
        AfterFormat(picked.Row);
    }

    void AfterFormat(RowUi row)
    {
        row.Overlay.Set(_session.Marks(row.CardId, row.LineId), row.Text);
        _undo.IsEnabled = _session.CanUndo;
        if (!_session.Dirty) return;
        _saved = false; _saveText.Text = "쓰는 중";
        _pause.Stop();
        _pause.Start();
    }

    internal IReadOnlyList<WriterSpan> ShownMarksOf(int row) => _rows[row].Overlay.Shown();
    internal string BarKind => ReferenceEquals(_bar.Child, _speakerBar) ? "speaker" : ReferenceEquals(_bar.Child, _formatBar) ? "format" : "swatch";

    // ── 고치기 ──
    bool Commit(RowUi row)
    {
        if (!row.Pending) return true;
        var refusal = _session.SetLine(row.CardId, row.LineId, row.Speaker, row.Box.Text ?? "");
        if (refusal is not null)
        {
            ShowNotice(refusal, null, null);
            _saved = false; _saveText.Text = "저장 못 함";
            return false;
        }
        row.Pending = false;
        row.Text = row.Box.Text ?? "";
        row.Overlay.Set(_session.Marks(row.CardId, row.LineId), row.Text);   // 글이 바뀌면 도메인이 서식의 자리를 옮겨 둔다
        _undo.IsEnabled = _session.CanUndo;
        return true;
    }

    /// <summary>쓰던 것을 모델에 넣고 기기에 적는다.</summary>
    internal bool SaveNow(bool overwrite = false)
    {
        _pause.Stop();
        var ok = true;
        foreach (var row in _rows.Where(r => r.Pending).ToList()) ok &= Commit(row);
        if (!ok) return false;
        var result = _session.Save(overwrite);
        switch (result.State)
        {
            case SaveState.Saved:
                _saved = true;
                _saveText.Text = SyncDesk.Current.Short(_owner.Project);
                if (_notice.Tag as string == "save") HideNotice();
                break;
            case SaveState.Failed:
                _saved = false; _saveText.Text = "저장 못 함";
                ShowNotice("기기에 저장하지 못했다. 쓴 글은 화면에 그대로 있다. " + result.Problem, "다시 시도", () => SaveNow(), "save");
                break;
            default:
                _saved = false; _saveText.Text = "저장 못 함";
                ShowNotice("다른 곳에서 이 작품이 바뀌었다. 덮지 않았다. " + result.Problem, "내 것으로 덮기", () => SaveNow(overwrite: true), "save");
                break;
        }
        RememberPlace();
        return result.State == SaveState.Saved;
    }

    /// <summary>그 줄을 떠났다. 저장하고, 내보내고, 연출과 합친다.</summary>
    void LeftLine(RowUi row)
    {
        UpdateBar();
        if (!_rows.Contains(row)) return;
        if (SaveNow()) Merge();
    }

    /// <summary>앞의 합치기가 끝난 뒤에 한 번 더 한다. 겹쳐 돌지 않는다.</summary>
    void Merge() => _merging = MergeAfter(_merging);

    async Task MergeAfter(Task previous)
    {
        try { await previous; } catch (Exception e) { CrashLog.Write("합치기", e); }
        var problem = await _session.MergeAsync();
        if (problem is not null) ShowNotice("연출과 합치지 못했다. " + problem, null, null);
    }

    void NewLineBelow(RowUi row)
    {
        if (!Commit(row)) return;
        var id = _session.InsertBelow(row.CardId, row.LineId);
        _building = true;
        var next = MakeRow(new ScriptRow(row.CardId, id, "", ""));
        _building = false;
        _rows.Remove(next);
        _rows.Insert(_rows.IndexOf(row) + 1, next);
        _panel.Children.Insert(_panel.Children.IndexOf(row.Root) + 1, next.Root);
        Renumber();
        next.Box.Focus();
        SaveNow();
    }

    void Delete(RowUi row)
    {
        row.Pending = false;
        if (_session.Retire(row.CardId, row.LineId) is { } refusal) { ShowNotice(refusal, null, null); return; }
        var index = _rows.IndexOf(row);
        _rows.Remove(row);
        _panel.Children.Remove(row.Root);
        Renumber();
        if (SaveNow()) Merge();
        ShowNotice($"{index + 1}번째 줄을 지웠다. 그 줄의 연출은 연출 쪽 보관소로 간다.", "되돌리기", Undo);
    }

    internal void Undo()
    {
        foreach (var row in _rows.Where(r => r.Pending).ToList()) Commit(row);
        if (!_session.CanUndo) { ShowNotice("되돌릴 것이 없다.", null, null); return; }
        var spot = Snapshot();
        _session.Undo();
        HideNotice();
        Load(_chapter, _episode);
        Restore(spot);
        if (SaveNow()) Merge();
    }

    void SetSpeaker(RowUi? row, string name)
    {
        if (row is null) return;
        row.Speaker = name;
        row.SpeakerButton.Content = name.Length > 0 ? name : "지문";
        row.Pending = true;
        if (name.Length > 0 && !_place.RecentSpeakers.Contains(name))
        {
            _place.RecentSpeakers.Insert(0, name);
            if (_place.RecentSpeakers.Count > 2) _place.RecentSpeakers.RemoveRange(2, _place.RecentSpeakers.Count - 2);
        }
        SaveNow();
        UpdateBar();
    }

    void PickSpeaker(RowUi row)
    {
        if (!row.Box.IsFocused) row.Box.Focus();
        var where = $"{_rows.IndexOf(row) + 1}번째 줄";
        _owner.Main?.Go(new SpeakerPickView(_owner.Main, _session, _place.RecentSpeakers, row.Speaker, where, name => SetSpeaker(_rows.FirstOrDefault(r => r.LineId == row.LineId), name)));
    }

    void OpenStaging(string lineId, bool lost) => _owner.OpenStaging(lineId, lost);

    // ── 목차와 쓰던 곳 ──
    void OpenToc()
    {
        var here = _ret ?? Snapshot();
        _owner.Main?.Go(new TocView(_owner.Main, _session, _place, (_chapter, _episode), (here.Chapter, here.Episode), here.Label, GoEpisode));
    }

    internal void GoEpisode(string chapter, string episode)
    {
        if (chapter == _chapter && episode == _episode) return;
        var from = _resume ?? Snapshot();
        _resume = null;
        if (SaveNow()) Merge();
        if (_ret is { } ret && ret.Chapter == chapter && ret.Episode == episode)
        {
            _ret = null;
            Load(chapter, episode);
            Restore(ret);
            return;
        }
        _ret ??= from;
        Load(chapter, episode);
        _scroll.Offset = default;
    }

    public bool HandleBack()
    {
        if (!Away) return false;
        GoEpisode(_ret!.Chapter, _ret.Episode);
        return true;
    }

    // ── 쓰던 자리 ──
    Spot SpotOf(RowUi row) =>
        new(_chapter, _episode, row.LineId, row.Box.SelectionStart, row.Box.SelectionEnd, _scroll.Offset.Y, true, _session.Where(_chapter, _episode, row.LineId));

    /// <summary>지금의 자리. 초점이 다른 데로 가 있으면 마지막으로 쓰던 줄과 커서다.</summary>
    Spot Snapshot()
    {
        if (Focused() is { } row) return _lastFocus = SpotOf(row);
        if (_lastFocus is { } last && last.Chapter == _chapter && last.Episode == _episode && _rows.Any(r => r.LineId == last.LineId))
            return last with { Scroll = _scroll.Offset.Y };
        return new Spot(_chapter, _episode, null, 0, 0, _scroll.Offset.Y, false, _session.Where(_chapter, _episode, null));
    }

    void Restore(Spot spot)
    {
        _scroll.Offset = new Vector(0, spot.Scroll);
        if (spot.LineId is null || _rows.FirstOrDefault(r => r.LineId == spot.LineId) is not { } row) return;
        if (!spot.Keyboard) { Dispatcher.UIThread.Post(() => row.Root.BringIntoView(), DispatcherPriority.Background); return; }
        var length = (row.Box.Text ?? "").Length;
        row.Box.Focus();
        row.Box.SelectionStart = Math.Min(spot.Start, length);
        row.Box.SelectionEnd = Math.Min(spot.End, length);
    }

    void RememberPlace()
    {
        if (Away) return;   // 쓰던 곳은 떠난 자리다. 구경 간 에피소드로 덮지 않는다.
        var spot = Snapshot();
        _place.Story = _session.Story.Name;
        _place.ChapterId = spot.Chapter;
        _place.EpisodeId = spot.Episode;
        _place.LineId = spot.LineId;
        _place.CaretStart = spot.Start;
        _place.CaretEnd = spot.End;
        _place.Scroll = spot.Scroll;
        _place.KeyboardOpen = spot.Keyboard;
        _place.Where = spot.Label;
        _place.At = DateTime.UtcNow;
    }

    // ── Player ──
    /// <summary>고른 줄(없으면 마지막으로 쓰던 줄, 그것도 없으면 첫 줄)에서 재생을 고른다.</summary>
    void OpenPlay()
    {
        var row = Focused() ?? _rows.FirstOrDefault(r => r.LineId == (_lastFocus?.LineId ?? _place.LineId)) ?? _rows.FirstOrDefault();
        if (row is null) { ShowNotice("이 에피소드에는 줄이 없다.", null, null); return; }
        _owner.OpenPlaySheet(row.LineId, _rows.IndexOf(row) + 1, _rows[0].LineId);
    }

    public async Task<bool> FlushAsync()
    {
        if (!SaveNow()) return false;
        Merge();
        await _merging;
        return !_session.Dirty;
    }

    public void PlayerStatus(string text)
    {
        // 대본에는 상태를 적을 자리가 저장 표시뿐이다. 넘기는 동안에만 잠깐 쓴다.
        if (text.EndsWith('…')) _saveText.Text = text;
        else { _saveText.Text = "기기에 저장됨"; ShowNotice(text, null, null, "player"); }
    }

    public void PlayerNotice(string text, string? action, Action? run)
    {
        _saveText.Text = "기기에 저장됨";
        ShowNotice(text, action, run, "player");
    }

    public void PlayerDone(PlayerAsk ask, PlayerResult result) { }

    // ── 알림 ──
    void ShowNotice(string text, string? action, Action? run, string? tag = null)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
        grid.Children.Add(new TextBlock { Text = text, FontSize = 13, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
        var button = Ui.Tap(action ?? "닫기");
        button.Name = "ScriptNoticeAction";
        button.Click += (_, _) => { HideNotice(); run?.Invoke(); };
        Grid.SetColumn(button, 1); grid.Children.Add(button);
        _notice.Child = grid;
        _notice.Tag = tag;
        _notice.IsVisible = true;
    }

    void HideNotice() { _notice.IsVisible = false; _notice.Tag = null; }

    // ── 키보드와 앱 전환 ──
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _pane = TopLevel.GetTopLevel(this)?.InputPane;
        if (_pane is not null) { _paneOpen = _pane.State == InputPaneState.Open; _pane.StateChanged += OnPane; }
        _life = Application.Current?.TryGetFeature<IActivatableLifetime>();
        if (_life is not null) _life.Deactivated += OnDeactivated;
        RefreshMarks();
        SyncDesk.Current.Changed += OnSync;
        OnSync();
        if (_resume is { } spot)
        {
            // 돌아오자마자 다른 에피소드로 가는 일(목차에서 고름)이 먼저 이 자리를 가져갈 수 있다.
            Dispatcher.UIThread.Post(() =>
            {
                if (!ReferenceEquals(_resume, spot)) return;
                _resume = null;
                Restore(spot);
            }, DispatcherPriority.Background);
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _resume = Snapshot();
        if (_pane is not null) _pane.StateChanged -= OnPane;
        if (_life is not null) _life.Deactivated -= OnDeactivated;
        SyncDesk.Current.Changed -= OnSync;
        if (SaveNow()) Merge();
        AppState.Save();
        base.OnDetachedFromVisualTree(e);
    }

    void OnPane(object? sender, InputPaneStateEventArgs e)
    {
        var was = _paneOpen;
        _paneOpen = e.NewState == InputPaneState.Open;
        if (was && !_paneOpen && SaveNow()) Merge();   // 키보드를 닫는 것도 그 줄을 떠나는 것이다
    }

    void OnDeactivated(object? sender, ActivatedEventArgs e)
    {
        if (e.Kind != ActivationKind.Background) return;
        if (SaveNow()) Merge();
        AppState.Save();
    }

    public void OnLeave()
    {
        _session.Merged -= RefreshMarks;
    }

    // 저장된 채로 서 있을 때만 맞춤 상태를 따라 적는다. 쓰는 중 · 저장 못 함은 건드리지 않는다.
    void OnSync()
    {
        if (_saved) _saveText.Text = SyncDesk.Current.Short(_owner.Project);
    }
}
