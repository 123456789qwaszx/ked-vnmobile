using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Platform;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Km.Ui.Hangul;

namespace Km.Ui.Views;

/// <summary>
/// P2 — 한글 입력 시험 화면. 화면 검토 수정본 1의 대본 화면에서 한글 입력에 걸린 것만 옮겼다:
/// 줄마다 칸(「나」)과 글 칸 하나(「가」), Enter로 다음 줄, 키보드 위의 띠, 글자를 고르면 서식 띠.
/// 서식과 연출은 자리만 있다. 무엇이 일어났는지는 기록에 남겨 소유자가 복사해 보낸다.
/// </summary>
public partial class HangulTestView : UserControl, ILeave
{
    sealed class RowUi
    {
        public required Line Line;
        public required Border Root;
        public required TextBlock Num;
        public required Button Speaker;
        public required TextBox Box;
        public string Preedit = "";
    }

    readonly MainView? _main;
    readonly HangulSession _s = new();
    readonly List<RowUi> _rows = [];
    readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(900) };
    readonly List<string> _recent = ["유나", "도현"];
    readonly bool _restored;
    IInputPane? _pane;
    IActivatableLifetime? _life;
    bool _building, _paneOpen, _dipSeen, _watchDip, _barPending;
    DateTime _enterAt = DateTime.MinValue;
    string? _awayText;

    internal HangulSession Session => _s;
    internal IReadOnlyList<TextBox> Boxes => [.. _rows.Select(r => r.Box)];

    public HangulTestView() : this(null) { }

    public HangulTestView(MainView? main)
    {
        _main = main;
        InitializeComponent();
        _restored = _s.Load();
        _s.Logged += entry => Status.Text = entry;
        _saveTimer.Tick += (_, _) => SaveNow();

        BackBtn.Click += (_, _) => _main?.Back();
        TasksBtn.Click += (_, _) => { Capture(); SaveNow(); _main?.Go(new HangulTasksView(_main, _s)); };
        ModeBtn.Click += (_, _) => { _s.Data.Rows = !_s.Data.Rows; _s.Log(_s.Data.Rows ? "방식: 나 줄마다 칸" : "방식: 가 글 칸 하나"); Build(); Dirty(); };
        EnterBtn.Click += (_, _) =>
        {
            _s.Data.Enter = (EnterMode)(((int)_s.Data.Enter + 1) % 3);
            _s.Log("Enter 방식: " + HangulSession.EnterName(_s.Data.Enter));
            Build(); Dirty();
        };
        Q1.Click += (_, _) => SetSpeaker(_recent[0]);
        Q2.Click += (_, _) => SetSpeaker(_recent[1]);
        NextBtn.Click += (_, _) => { if (Focused() is { } row) OnEnter(row, "띠"); else _s.Log("「다음 줄」: 고른 줄이 없다"); };
        StageBtn.Click += (_, _) => _s.Log("「연출 →」: 자리만 있다");
        foreach (var (button, name) in new[] { (F1, "굵게"), (F2, "기울임"), (F3, "취소선"), (F4, "글자색"), (F5, "바탕색"), (F6, "더 보기") })
            button.Click += (_, _) => _s.Log($"서식 {name}: 자리만 있다 (글 칸이 서식을 그리지 않는다)");

        var all = new MenuFlyout();
        all.Items.Add(new MenuItem { Header = "지문 — 화자 없음", Tag = "" });
        foreach (var name in HangulSession.Speakers) all.Items.Add(new MenuItem { Header = name, Tag = name });
        foreach (var item in all.Items.OfType<MenuItem>()) item.Click += (_, _) => SetSpeaker((string)item.Tag!);
        AllBtn.Flyout = all;

        Area.TextChanged += (_, _) => { if (!_building) { _s.Data.Area = Area.Text ?? ""; Dirty(); } };
        Area.GotFocus += (_, _) => { _s.Data.FocusId = "area"; _s.Log("초점: 글 칸"); UpdateBar(); };
        Area.LostFocus += (_, _) => _s.Log("초점 잃음: 글 칸");
        Area.PropertyChanged += (_, e) => { if (e.Property == TextBox.SelectionStartProperty || e.Property == TextBox.SelectionEndProperty) OnSelection(Area); };

        F3.Content = new TextBlock { Text = "가", TextDecorations = TextDecorations.Strikethrough };
        SizeChanged += (_, e) => FitBar(e.NewSize.Width);
        Build();
    }

    /// <summary>좁으면 최근 화자를 하나로 줄이고 「다음 줄」은 ↵만 남긴다 (화면 검토 R03).</summary>
    void FitBar(double width)
    {
        Q2.IsVisible = width >= 350;
        NextBtn.Content = width >= 380 ? "↵ 다음 줄" : "↵";
        F5.IsVisible = width >= 350;
    }

    // ── 줄을 짓는다 ──
    void Build()
    {
        _building = true;
        var d = _s.Data;
        ModeBtn.Content = d.Rows ? "나" : "가";
        EnterBtn.Content = "Enter " + ((int)d.Enter + 1);
        EnterBtn.IsVisible = d.Rows;
        Scroll.IsVisible = d.Rows;
        Area.IsVisible = !d.Rows;
        Rows.Children.Clear();
        _rows.Clear();
        if (d.Rows)
        {
            foreach (var line in d.Lines) Rows.Children.Add(MakeRow(line).Root);
            Renumber();
        }
        else if ((Area.Text ?? "") != (d.Area.Length > 0 ? d.Area : HangulSession.ToArea(d.Lines)))
        {
            Area.Text = d.Area.Length > 0 ? d.Area : HangulSession.ToArea(d.Lines);
        }
        _building = false;
        UpdateBar();
        SaveText.Text = "기기에 저장됨";
    }

    RowUi MakeRow(Line line)
    {
        var mode = _s.Data.Enter;
        var num = new TextBlock { Width = 26, TextAlignment = TextAlignment.Right, FontSize = 11, Opacity = 0.7, Margin = new Thickness(0, 6, 6, 0) };
        var speaker = new Button { Focusable = false, Padding = new Thickness(8, 1), FontSize = 12.5, MinHeight = 26, HorizontalAlignment = HorizontalAlignment.Left };
        var box = new TextBox
        {
            Text = line.Text,
            TextWrapping = TextWrapping.Wrap,
            FontSize = 16,
            AcceptsReturn = mode == EnterMode.Newline,
            PlaceholderText = "대사를 쓴다",
        };
        TextInputOptions.SetMultiline(box, mode == EnterMode.Newline);
        if (mode == EnterMode.KeyNext) TextInputOptions.SetReturnKeyType(box, TextInputReturnKeyType.Next);

        var body = new StackPanel { Spacing = 2 };
        body.Children.Add(speaker);
        body.Children.Add(box);
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        grid.Children.Add(num);
        Grid.SetColumn(body, 1);
        grid.Children.Add(body);
        var root = new Border { Padding = new Thickness(8, 5, 8, 6), BorderThickness = new Thickness(0, 0, 0, 1), Child = grid };
        root[!Border.BorderBrushProperty] = new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("SystemControlForegroundBaseLowBrush");

        var row = new RowUi { Line = line, Root = root, Num = num, Speaker = speaker, Box = box };
        speaker.Content = line.Speaker.Length > 0 ? line.Speaker : "지문";
        speaker.Click += (_, _) => { box.Focus(); AllBtn.Flyout?.ShowAt(AllBtn); };

        box.GotFocus += (_, _) => { _s.Data.FocusId = line.Id; _s.Log($"초점: {Number(row)}번째 줄"); UpdateBar(); };
        box.LostFocus += (_, _) => _s.Log($"초점 잃음: {Number(row)}번째 줄");
        box.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key is Key.Enter or Key.Return && _s.Data.Enter != EnterMode.Newline)
            {
                e.Handled = true;
                OnEnter(row, "Enter 키");
            }
        }, RoutingStrategies.Tunnel);
        box.TextChanged += (_, _) =>
        {
            if (_building || (box.Text ?? "") == line.Text) return;   // 처음 글을 넣을 때도 온다
            var text = box.Text ?? "";
            if (_s.Data.Enter == EnterMode.Newline && (text.Contains('\n') || text.Contains('\r')))
            {
                _building = true;
                box.Text = text.Replace("\r", "").Replace("\n", "");
                _building = false;
                line.Text = box.Text ?? "";
                OnEnter(row, "줄바꿈");
                return;
            }
            line.Text = text;
            Dirty();
        };
        box.PropertyChanged += (_, e) => { if (e.Property == TextBox.SelectionStartProperty || e.Property == TextBox.SelectionEndProperty) OnSelection(box); };
        box.TemplateApplied += (_, e) =>
        {
            // 조합 중인 글자는 글 칸의 Text에 아직 없고 그리는 쪽에만 있다.
            if (e.NameScope.Find<TextPresenter>("PART_TextPresenter") is not { } presenter) return;
            presenter.PropertyChanged += (_, pe) =>
            {
                if (pe.Property != TextPresenter.PreeditTextProperty) return;
                var now = presenter.PreeditText ?? "";
                if (now.Length > 0 && row.Preedit.Length == 0) { _s.Data.PreeditSeen++; _s.Log($"조합 시작: {Number(row)}번째 줄"); }
                if (now.Length == 0 && row.Preedit.Length > 0) _s.Log($"조합 끝: 「{row.Preedit}」");
                row.Preedit = now;
            };
        };
        _rows.Add(row);
        return row;
    }

    int Number(RowUi row) => 9 + _s.Data.Lines.IndexOf(row.Line);
    void Renumber() { foreach (var r in _rows) r.Num.Text = Number(r).ToString(); }
    RowUi? Focused() => _rows.FirstOrDefault(r => r.Box.IsFocused) ?? _rows.FirstOrDefault(r => r.Line.Id == _s.Data.FocusId);

    // ── Enter: 아래에 줄 하나를 만들고 그리로 넘어간다 ──
    void OnEnter(RowUi row, string via)
    {
        var pre = row.Preedit;
        var before = row.Box.Text ?? "";
        var d = _s.Data;
        d.EnterCount++;
        if (pre.Length > 0) d.PreeditAtEnter++;
        _s.Log($"{via}: {Number(row)}번째 줄에서 줄 바꿈" + (pre.Length > 0 ? $" · 조합 중 「{pre}」" : ""));
        _enterAt = DateTime.UtcNow;
        _dipSeen = false;
        _watchDip = _paneOpen;

        var line = _s.AddAfter(row.Line.Id);
        var next = MakeRow(line);
        _rows.Remove(next);
        _rows.Insert(_rows.IndexOf(row) + 1, next);
        Rows.Children.Insert(Rows.Children.IndexOf(row.Root) + 1, next.Root);
        Renumber();
        next.Box.Focus();
        Dispatcher.UIThread.Post(() => next.Root.BringIntoView(), DispatcherPriority.Background);

        // 줄을 바꾼 뒤 앞 줄의 글이 달라졌는지 본다. 조합하던 글자가 끊기거나 사라지면 여기서 드러난다.
        // 조합 중인 글자를 따로 알려 주지 않는 기기(Android)에서도 듣는다.
        DispatcherTimer.RunOnce(() =>
        {
            var after = row.Box.Text ?? "";
            if (after != before)
            {
                d.EnterTextChanged++;
                _s.Log($"줄 바꾼 뒤 앞 줄의 글이 달라졌다: 「{Tail(before)}」 → 「{Tail(after)}」");
            }
            if (pre.Length > 0)
            {
                var moved = next.Box.Text ?? "";
                if (after.Length > before.Length) _s.Log($"조합하던 「{pre}」: 앞 줄에 남았다");
                else if (moved.Length > 0) _s.Log($"조합하던 「{pre}」: 새 줄로 넘어갔다 「{moved}」");
                else { d.PreeditLost++; _s.Log($"조합하던 「{pre}」: 사라졌다"); }
            }
            Dirty();
        }, TimeSpan.FromMilliseconds(400));
        Dirty();
    }

    // ── 띠 ──
    void OnSelection(TextBox box)
    {
        if (_building) return;
        if (box.IsFocused)
        {
            _s.Data.CaretStart = box.SelectionStart;
            _s.Data.CaretEnd = box.SelectionEnd;
        }
        if (_barPending) return;
        _barPending = true;
        Dispatcher.UIThread.Post(() => { _barPending = false; UpdateBar(); }, DispatcherPriority.Background);
    }

    static string Tail(string text) => text.Length <= 12 ? text : "…" + text[^12..];

    void UpdateBar()
    {
        var box = _s.Data.Rows ? Focused()?.Box : Area;
        var selecting = box is { IsFocused: true } && box.SelectionStart != box.SelectionEnd;
        if (FormatBar.IsVisible != selecting) _s.Log(selecting ? "글자를 골랐다: 서식 띠" : "고르기 끝: 화자 띠");
        FormatBar.IsVisible = selecting;
        SpeakerBar.IsVisible = !selecting;
        Q1.Content = _recent[0];
        Q2.Content = _recent[1];
        NextBtn.IsVisible = _s.Data.Rows;
    }

    void SetSpeaker(string name)
    {
        if (!_s.Data.Rows) { _s.Log("화자: 「가」에서는 이름을 글로 쓴다"); return; }
        if (Focused() is not { } row) { _s.Log("화자: 고른 줄이 없다"); return; }
        row.Line.Speaker = name;
        row.Speaker.Content = name.Length > 0 ? name : "지문";
        if (name.Length > 0 && !_recent.Contains(name)) { _recent.Insert(0, name); _recent.RemoveAt(2); }
        _s.Log($"화자: {Number(row)}번째 줄 → {(name.Length > 0 ? name : "지문")} · 초점 {(row.Box.IsFocused ? "그대로" : "잃음")}");
        UpdateBar();
        Dirty();
    }

    // ── 저장 ──
    void Dirty()
    {
        if (_building) return;
        SaveText.Text = "쓰는 중";
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    void SaveNow()
    {
        _saveTimer.Stop();
        var error = _s.Save();
        SaveText.Text = error is null ? "기기에 저장됨" : "저장 못 함: " + error;
    }

    void Capture()
    {
        var d = _s.Data;
        var box = d.Rows ? _rows.FirstOrDefault(r => r.Box.IsFocused)?.Box : (Area.IsFocused ? Area : null);
        if (box is not null) { d.CaretStart = box.SelectionStart; d.CaretEnd = box.SelectionEnd; }
        else if (d.Rows) d.FocusId = null;
        d.Scroll = Scroll.Offset.Y;
        d.KeyboardOpen = _paneOpen;
    }

    string AllText() => _s.Data.Rows ? string.Join("\n", _s.Data.Lines.Select(l => l.Speaker + "\t" + l.Text)) : _s.Data.Area;

    // ── 키보드와 앱 전환을 지켜본다 ──
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        var top = TopLevel.GetTopLevel(this);
        _pane = top?.InputPane;
        if (_pane is not null)
        {
            _paneOpen = _pane.State == InputPaneState.Open;
            _pane.StateChanged += OnPane;
        }
        _s.Log($"화면 열림 · 키보드 알림 {(_pane is null ? "없음" : "있음")} · 화면 {top?.ClientSize.Width:0}×{top?.ClientSize.Height:0}");
        _life = Application.Current?.TryGetFeature<IActivatableLifetime>();
        if (_life is not null)
        {
            _life.Deactivated += OnDeactivated;
            _life.Activated += OnActivated;
        }
        if (_restored) Dispatcher.UIThread.Post(RestoreFocus, DispatcherPriority.Background);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_pane is not null) _pane.StateChanged -= OnPane;
        if (_life is not null)
        {
            _life.Deactivated -= OnDeactivated;
            _life.Activated -= OnActivated;
        }
        base.OnDetachedFromVisualTree(e);
    }

    void RestoreFocus()
    {
        var d = _s.Data;
        Scroll.Offset = new Vector(0, d.Scroll);
        var box = d.Rows ? _rows.FirstOrDefault(r => r.Line.Id == d.FocusId)?.Box : (d.FocusId == "area" ? Area : null);
        if (box is null)
        {
            ShowNotice("지난 글을 되살렸다. 고르던 줄은 없었다.");
            return;
        }
        var (start, end) = (d.CaretStart, d.CaretEnd);
        var length = (box.Text ?? "").Length;
        box.Focus();
        box.SelectionStart = Math.Min(start, length);
        box.SelectionEnd = Math.Min(end, length);
        ShowNotice($"지난 글을 되살렸다. 쓰던 줄과 커서({start}{(start != end ? "~" + end : "")})를 되돌렸다.");
        _s.Log($"되살림: 초점과 커서 {start}~{end}");
    }

    void OnPane(object? sender, InputPaneStateEventArgs e)
    {
        _paneOpen = e.NewState == InputPaneState.Open;
        _s.Log($"키보드 {(_paneOpen ? "열림" : "닫힘")} · 높이 {e.EndRect.Height:0}");
        var since = DateTime.UtcNow - _enterAt;
        if (!_paneOpen && _watchDip && since < TimeSpan.FromSeconds(1)) _dipSeen = true;
        else if (_paneOpen && _dipSeen && since < TimeSpan.FromSeconds(2.5))
        {
            _dipSeen = false;
            _s.Data.KeyboardDips++;
            _s.Log("줄 바꿈 뒤 키보드가 내려갔다 올라왔다");
            Dirty();
        }
    }

    void OnDeactivated(object? sender, ActivatedEventArgs e)
    {
        if (e.Kind != ActivationKind.Background) return;
        Capture();
        _awayText = AllText();
        _s.Log($"앱이 뒤로 갔다 · 커서 {_s.Data.CaretStart}~{_s.Data.CaretEnd} · 키보드 {(_paneOpen ? "열림" : "닫힘")}");
        SaveNow();
    }

    void OnActivated(object? sender, ActivatedEventArgs e)
    {
        if (e.Kind != ActivationKind.Background || _awayText is null) return;
        var (wasStart, wasEnd, wasOpen, wasId, wasText) = (_s.Data.CaretStart, _s.Data.CaretEnd, _s.Data.KeyboardOpen, _s.Data.FocusId, _awayText);
        _awayText = null;
        _s.Log("앱으로 돌아왔다");
        DispatcherTimer.RunOnce(() =>
        {
            var box = _s.Data.Rows ? _rows.FirstOrDefault(r => r.Box.IsFocused)?.Box : (Area.IsFocused ? Area : null);
            var sameText = AllText() == wasText;
            var focus = wasId is null ? "고르던 줄 없음" : box is null ? "초점 잃음" : "초점 그대로";
            var caret = box is null ? "" : $" · 커서 {wasStart}~{wasEnd} → {box.SelectionStart}~{box.SelectionEnd}";
            var result = $"글 {(sameText ? "같음" : "달라짐")} · {focus}{caret} · 키보드 {(wasOpen ? "열림" : "닫힘")} → {(_paneOpen ? "열림" : "닫힘")}";
            _s.Data.LastReturn = result;
            _s.Log("돌아옴: " + result);
            ShowNotice("돌아왔다 — " + result);
            SaveNow();
        }, TimeSpan.FromMilliseconds(600));
    }

    void ShowNotice(string text)
    {
        NoticeText.Text = text;
        Notice.IsVisible = true;
    }

    public void OnLeave()
    {
        Capture();
        SaveNow();
    }
}
