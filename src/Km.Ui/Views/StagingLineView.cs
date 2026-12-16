using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Ked.Presentation.Core;
using Km.Ui.Work;
using St.Authoring.Editing;

namespace Km.Ui.Views;

/// <summary>Player로 넘기는 화면. 넘기기 전에 쓰던 것을 내려놓고, 결과를 제 자리에 알린다.</summary>
public interface IPlayerHost
{
    /// <summary>쓰던 것을 저장하고 합치기가 끝나기를 기다린다. 저장하지 못했으면 false.</summary>
    Task<bool> FlushAsync();
    void PlayerStatus(string text);
    void PlayerNotice(string text, string? action, Action? run);
    void PlayerDone(PlayerAsk ask, PlayerResult result);
}

/// <summary>화면이 아래 메뉴 자리에 제 것을 올린다. 연출의 한 줄은 거기에 재생과 확인을 둔다 (결정 D12).</summary>
public interface IBottomBar
{
    Control BottomBar { get; }
}

/// <summary>
/// 연출 — 한 줄 (화면 시안 screen-review/rev1/Q1-02.html, 결정 D10 · D12).
///
/// 위에서부터: 앞 줄 · 대사의 낱말과 자리 · 뒷줄 · (글이 바뀐 줄이면) 다시 볼 것 · 종류 거르기 · 타임라인 · 바늘 · 고른 연출의 지연과 길이.
/// 낱말을 누르면 자리만 고른다. 연출은 「＋ 연출」을 눌러야 생긴다. 바늘은 보는 것일 뿐 아무것도 고치지 않는다.
/// 고칠 때마다 도메인이 연출 원고와 게임 폴더를 다시 쓴다 — 따로 저장하지 않는다.
/// </summary>
public sealed class StagingLineView : UserControl, IBackAware, ILeave, IChrome, IBottomBar, IPlayerHost
{
    sealed record Pick(string Prompt, bool WordsOnly, Action<Spot> Done);

    readonly ProjectView _owner;
    readonly StorySession _story;
    readonly StagingDesk _desk;
    readonly StagingPlace _state;
    readonly bool _fromScript;

    readonly StackPanel _body = new() { Spacing = 0 };
    readonly ScrollViewer _scroll = new();
    readonly Border _notice = new() { IsVisible = false, Padding = new Thickness(12, 6), BorderThickness = new Thickness(3, 0, 0, 0), BorderBrush = Brush.Parse("#B5431C") };
    readonly Border _shade = new() { IsVisible = false, Background = new SolidColorBrush(Colors.Black, 0.35) };
    readonly Border _sheet = new() { IsVisible = false, VerticalAlignment = VerticalAlignment.Bottom, BorderThickness = new Thickness(0, 1, 0, 0), CornerRadius = new CornerRadius(12, 12, 0, 0) };
    readonly TimelineStrip _strip = new();
    readonly ScrollViewer _stripScroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled };
    readonly StackPanel _labels = new() { Width = 46 };
    readonly ContentControl _props = new() { IsVisible = false };
    int _tail;   // _body에서 바늘 줄이 선 차례. 바늘만 옮길 때 여기부터 다시 짓는다.
    readonly Button _title = new() { Focusable = false, Background = Brushes.Transparent, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(8, 2), MinHeight = 44, Name = "StageTitle" };
    readonly Button _undo = Ui.Tap("↶", "되돌리기"), _redo = Ui.Tap("↷", "다시 하기");
    readonly Border _bottom = new() { BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(8, 6) };
    readonly TextBlock _status = new() { Classes = { "small" }, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Text = "기기에 저장됨" };

    readonly Avalonia.Threading.DispatcherTimer _followTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    (int Needle, int Revision, string Line)? _sent;   // 옆의 Player에 마지막으로 보낸 것
    bool _follow;
    string _lineId;
    LineView? _view;
    HashSet<CommandKind> _shown = [];   // 비어 있으면 전부
    CommandAddress? _selected;
    Spot? _spot;
    int _needle;
    int _zoom;
    Pick? _picking;
    string? _sheetTitle;
    bool _applying;

    public Control ChromeTitle => _title;
    public IReadOnlyList<Control> ChromeActions => [_undo, _redo];
    public string BackName => _fromScript ? "대본으로" : "줄 목록으로";
    public Control BottomBar => _bottom;

    internal LineView? View => _view;
    internal string LineId => _lineId;
    internal bool FromScript => _fromScript;
    internal CommandAddress? Selected => _selected;
    internal Spot? Spot => _spot;
    internal int Needle => _needle;
    internal TimelineStrip Strip => _strip;
    internal IReadOnlySet<CommandKind> Shown => _shown.Count == 0 ? StagingDesk.AllKinds : _shown;
    internal string? NoticeText => _notice.IsVisible ? (_notice.Child as Grid)?.Children.OfType<TextBlock>().FirstOrDefault()?.Text : null;
    internal string? SheetTitle => _sheet.IsVisible ? _sheetTitle : null;
    internal string? PickPrompt => _picking?.Prompt;
    internal ArgForm? Form { get; private set; }

    public StagingLineView(ProjectView owner, StorySession story, StagingDesk desk, StagingPlace state, string lineId, bool fromScript)
    {
        _owner = owner; _story = story; _desk = desk; _state = state; _fromScript = fromScript; _lineId = lineId;
        _zoom = state.Zoom is 2 or 4 ? state.Zoom : 1;
        foreach (var key in state.Kinds) if (CommandKinds.TryParse(key, out var kind)) _shown.Add(kind);
        if (state.LineId == lineId)
        {
            _needle = state.Needle;
            if (CommandAddress.TryParse(state.Selected, out var address, out _)) _selected = address;
        }

        _scroll.Content = _body;
        _stripScroll.Content = _strip;
        // 고른 연출의 지연과 길이는 스크롤 밖에 붙여 둔다 — 낮은 화면에서도 타임라인을 보면서 누른다.
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        grid.Children.Add(_notice);
        Grid.SetRow(_scroll, 1); grid.Children.Add(_scroll);
        Grid.SetRow(_props, 2); grid.Children.Add(_props);
        Grid.SetRowSpan(_shade, 3); grid.Children.Add(_shade);
        Grid.SetRowSpan(_sheet, 3); grid.Children.Add(_sheet);
        Content = grid;
        _shade.PointerPressed += (_, _) => CloseSheet();
        _sheet.BorderBrush = Ui.Line;

        _title.Click += (_, _) => _owner.CloseStagingLine(false);
        (_undo.Name, _redo.Name) = ("StageUndo", "StageRedo");
        _undo.Click += (_, _) => { if (Guard(_desk.Undo)) Rebuild(); else ShowNotice("되돌릴 것이 없다."); };
        _redo.Click += (_, _) => { if (Guard(_desk.Redo)) Rebuild(); else ShowNotice("다시 할 것이 없다."); };

        var fromLine = Ui.Tap("▶ 이 줄부터", "이 줄부터 재생");
        var atTime = Ui.Tap("◎ 이 시각 확인", "바늘의 시각을 Player에서 확인");
        (fromLine.Name, atTime.Name) = ("StageFromLine", "StageAtTime");
        fromLine.Click += (_, _) => { if (_view is { } view) _owner.OpenPlaySheet(_lineId, view.Number, _desk.Rows(view.EpisodeId).FirstOrDefault()?.LineId); };
        atTime.Click += (_, _) => SendSeek(quiet: false);
        _followTimer.Tick += (_, _) => FollowTick();
        var bar = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), ColumnSpacing = 6 };
        bar.Children.Add(_status);
        Grid.SetColumn(fromLine, 1); bar.Children.Add(fromLine);
        Grid.SetColumn(atTime, 2); bar.Children.Add(atTime);
        _bottom.Child = bar;
        _bottom.BorderBrush = Ui.Line;

        _strip.BarTapped += b => Select(b.Address);
        _strip.BarDragged += (bar, kind, frames) =>
        {
            // 끌어 놓은 것 한 번이 되돌리기 한 칸이다.
            if (kind == TimelineStrip.DragKind.Move)
                Do(() => _desk.SetDelay(bar.Address, (int)MathF.Round(bar.Delay * LineView.FramesPerSecond) + frames), toStart: true);
            else
                Do(() => _desk.SetLength(bar.Address, (int)MathF.Round((bar.Duration ?? 0f) * LineView.FramesPerSecond) + frames));
        };
        _strip.AnchorTapped += name => TapSpot(Work.Spot.At(name));
        _strip.NeedleMoved += frame => { _needle = frame; Refresh(); };
        _stripScroll.SizeChanged += (_, _) => LayoutStrip();
        _story.Merged += OnMerged;
        Rebuild();
    }

    // ── 다시 그리기 ──
    void OnMerged()
    {
        if (!_applying) Rebuild();
    }

    bool Guard(Func<bool> act)
    {
        _applying = true;
        try { return act(); }
        finally { _applying = false; }
    }

    /// <summary>도메인에서 그 줄을 다시 읽고 화면을 새로 짓는다.</summary>
    void Rebuild()
    {
        _view = _desk.Read(_lineId);
        _body.Children.Clear();
        _undo.IsEnabled = _desk.CanUndo;
        _redo.IsEnabled = _desk.CanRedo;
        if (_view is not { } view)
        {
            _props.IsVisible = false;
            _title.Content = Ui.Title("연출", "한 줄");
            _body.Children.Add(Ui.Placeholder("이 줄은 아직 연출 쪽에 없다",
                _desk.Problem ?? "대본에서 막 쓴 줄이면 합치는 중이다. 곧 보인다. 지운 줄이면 줄 목록에서 다른 줄을 고른다."));
            _owner.RefreshTop();
            return;
        }

        if (_selected is { } address && view.Bar(address) is null) _selected = null;
        if (_spot is { Anchor: { } name } && view.Anchor(name) is null) _spot = null;
        _spot ??= _selected is { } picked ? Work.Spot.At(picked.Anchor) : Work.Spot.At(LineBeatSchedule.StartBeat);
        _needle = Math.Clamp(_needle, view.FirstFrame, view.LastFrame);

        _title.Content = Ui.Title($"{view.EpisodeTitle} · {view.Number}/{view.Count}", "연출 · 한 줄");
        _body.Children.Add(Neighbor(view.Prev, "StagePrev", "▲"));
        _body.Children.Add(Dialogue(view));
        _body.Children.Add(Neighbor(view.Next, "StageNext", "▼"));
        if (view.Review is { } review) _body.Children.Add(ReviewCard(view, review));
        _body.Children.Add(FilterRow(view));
        var timeline = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        Detach(_labels); Detach(_stripScroll);
        timeline.Children.Add(_labels);
        Grid.SetColumn(_stripScroll, 1); timeline.Children.Add(_stripScroll);
        _body.Children.Add(new Border { BorderThickness = new Thickness(0, 1), BorderBrush = Ui.Line, Child = timeline });
        _tail = _body.Children.Count;
        Tail(view);
        LayoutStrip();
        Remember();
        _owner.RefreshTop();
    }

    void Tail(LineView view)
    {
        _body.Children.Add(NeedleRow(view));
        var props = Properties(view);
        _props.Content = props;
        _props.IsVisible = props is not null;
        if (props is null)
            _body.Children.Add(new Border { Padding = new Thickness(12, 10), BorderThickness = new Thickness(0, 1, 0, 0), BorderBrush = Ui.Line, Child = Ui.Small("막대나 점을 누르면 지연과 길이가 아래에 나온다. 좁아서 누르기 어려우면 「목록」에서 고른다.") });
    }

    /// <summary>바늘이나 고른 것만 바뀌었다. 도메인은 다시 읽지 않는다.</summary>
    void Refresh()
    {
        if (_view is not { } view) return;
        _body.Children.RemoveRange(_tail, _body.Children.Count - _tail);
        Tail(view);
        LayoutStrip();
        Remember();
    }

    static void Detach(Control control)
    {
        if (control.Parent is Panel panel) panel.Children.Remove(control);
        else if (control.Parent is Decorator decorator) decorator.Child = null;
    }

    void LayoutStrip()
    {
        if (_view is not { } view) return;
        var viewport = _stripScroll.Bounds.Width > 0 ? _stripScroll.Bounds.Width : Math.Max(200, Bounds.Width - _labels.Width);
        var px = TimelineStrip.FitPx(view, viewport) * _zoom;
        _strip.Set(view, Shown, _selected, _spot?.Anchor, _needle, px);
        _labels.Children.Clear();
        _labels.Children.Add(new Border { Height = TimelineStrip.Ruler + TimelineStrip.Pins });
        foreach (var track in _strip.Tracks)
            _labels.Children.Add(new Border
            {
                Height = track.Height, BorderThickness = new Thickness(0, 1, 0, 0), BorderBrush = Ui.Line,
                Child = new TextBlock { Text = StagingDesk.KindShort(track.Kind), FontSize = 11, Foreground = KindPaint.Brush(track.Kind), FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) },
            });
        if (_zoom > 1)
        {
            var x = _strip.XOfFrame(_needle);
            _stripScroll.Offset = new Vector(Math.Max(0, x - viewport / 2), 0);
        }
    }

    void Remember()
    {
        Follow();
        _state.LineId = _lineId;
        _state.EpisodeId = _view?.EpisodeId ?? _state.EpisodeId;
        _state.Needle = _needle;
        _state.Zoom = _zoom;
        _state.Selected = _selected?.ToString();
        _state.Kinds = [.. _shown.Select(CommandKinds.Key)];
    }

    // ── 대사 ──
    Control Neighbor(StagingRow? row, string name, string arrow)
    {
        if (row is null) return new Border { Height = 4 };
        var text = $"{arrow} {row.Number}  {(row.Speaker.Length > 0 ? row.Speaker + " · " : "")}{row.Body}";
        var button = new Button
        {
            Name = name, Focusable = false, Classes = { "quiet" }, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(12, 6), MinHeight = 36, Opacity = 0.6,
            Content = new TextBlock { Text = text, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis },
        };
        button.Click += (_, _) => GoLine(row.LineId);
        return button;
    }

    Control Dialogue(LineView view)
    {
        var panel = new StackPanel { Spacing = 4 };
        if (_picking is { } picking)
        {
            var prompt = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
            prompt.Children.Add(new TextBlock { Text = picking.Prompt, FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
            var cancel = Ui.Tap("그만두기");
            cancel.Name = "PickCancel";
            cancel.Click += (_, _) => { _picking = null; Rebuild(); };
            Grid.SetColumn(cancel, 1); prompt.Children.Add(cancel);
            panel.Children.Add(prompt);
        }
        panel.Children.Add(new TextBlock { Text = view.Speaker.Length > 0 ? view.Speaker : "지문", FontSize = 12.5, Opacity = 0.75 });

        var wrap = new WrapPanel();
        foreach (var anchor in view.Anchors.Where(a => a.Kind is LineAnchorKind.Pre or LineAnchorKind.Start)) wrap.Children.Add(AnchorChip(anchor));
        foreach (var word in view.Words)
        {
            var spot = StagingDesk.SpotOfWord(view, word);
            var beat = spot.Anchor is { } name ? view.Anchor(name) : null;
            var marked = beat is { Kind: LineAnchorKind.Text };
            wrap.Children.Add(Chip("Word-" + word.Position, marked ? $"◆{word.Text}" : word.Text, spot, marked, plain: true, lost: false,
                marked && beat!.Commands > 0 ? beat.Commands : 0));
        }
        foreach (var anchor in view.Anchors.Where(a => a.Kind == LineAnchorKind.Text && a.WordPosition is null)) wrap.Children.Add(AnchorChip(anchor));
        foreach (var anchor in view.Anchors.Where(a => a.Kind == LineAnchorKind.End)) wrap.Children.Add(AnchorChip(anchor));
        panel.Children.Add(wrap);

        // 고른 자리에서 할 일.
        if (_picking is null && _spot is { } here)
        {
            var anchor = here.Anchor is { } n ? view.Anchor(n) : null;
            var label = anchor is { Kind: not LineAnchorKind.Text } ? anchor.Label : $"「{StagingDesk.SpotLabel(view, here)}」 앞";
            var count = anchor?.Commands ?? 0;
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), ColumnSpacing = 6 };
            row.Children.Add(new TextBlock { Text = count > 0 ? $"{label} · 연출 {count}" : $"{label} · 연출 없음", FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            if (anchor is { Kind: LineAnchorKind.Text } && view.Editable)
            {
                var move = Ui.Tap("박자 옮기기", "이 박자에 걸린 연출을 모두 다른 낱말로");
                move.Name = "StageMoveBeat";
                move.Click += (_, _) => StartBeatMove(view, anchor);
                Grid.SetColumn(move, 1); row.Children.Add(move);
            }
            var add = Ui.Tap("＋ 연출", "이 자리에 연출 추가");
            add.Name = "StageAdd";
            add.IsEnabled = view.Editable;
            add.Click += (_, _) => OpenAdd();
            Grid.SetColumn(add, 2); row.Children.Add(add);
            panel.Children.Add(row);
        }
        if (!view.Editable) panel.Children.Add(Ui.Small("이 줄은 여기서 고칠 수 없다. " + view.ReadOnlyReason));
        return new Border { Padding = new Thickness(12, 6, 12, 8), BorderThickness = new Thickness(0, 1), BorderBrush = Ui.Line, Child = panel };
    }

    Control AnchorChip(AnchorView anchor) =>
        Chip("Spot-" + anchor.Name, anchor.Label, Work.Spot.At(anchor.Name), marked: true, plain: false, anchor.Lost, anchor.Commands);

    Control Chip(string name, string text, Spot spot, bool marked, bool plain, bool lost, int count)
    {
        var on = _picking is null && _spot == spot;
        var ink = lost ? Brush.Parse("#B5431C") : null;
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3 };
        var label = new TextBlock { Text = text, FontSize = plain ? 17 : 12.5, FontWeight = marked || on ? FontWeight.Bold : FontWeight.Normal, VerticalAlignment = VerticalAlignment.Center };
        if (ink is not null) label.Foreground = ink;
        content.Children.Add(label);
        if (count > 0) content.Children.Add(new TextBlock { Text = count.ToString(CultureInfo.InvariantCulture), FontSize = 10.5, Opacity = 0.7, VerticalAlignment = VerticalAlignment.Top });
        var chip = new Button
        {
            Name = name, Focusable = false, Content = content, MinHeight = 38, MinWidth = 30, Padding = plain ? new Thickness(4, 4) : new Thickness(8, 4),
            Margin = new Thickness(0, 0, plain ? 2 : 6, 4), HorizontalContentAlignment = HorizontalAlignment.Center,
            BorderThickness = new Thickness(plain ? 0 : 1, plain ? 0 : 1, plain ? 0 : 1, on ? 3 : plain ? 0 : 1),
            BorderBrush = on ? TextElementBrush() : ink ?? Ui.Line,
            Background = on ? new SolidColorBrush(Colors.Gray, 0.22) : Brushes.Transparent,
        };
        chip.Click += (_, _) => TapSpot(spot);
        return chip;
    }

    IBrush TextElementBrush() => Avalonia.Controls.Documents.TextElement.GetForeground(this) ?? Brushes.Black;

    /// <summary>낱말이나 자리를 눌렀다. 평소에는 자리만 고른다. 옮길 곳을 묻는 중이면 그 답이다.</summary>
    void TapSpot(Spot spot)
    {
        if (_view is not { } view) return;
        if (_picking is { } picking)
        {
            if (picking.WordsOnly && spot.Anchor is { } name && view.Anchor(name) is { Kind: not LineAnchorKind.Text })
            {
                ShowNotice("박자는 낱말 앞에만 놓는다. 첫 낱말 앞에는 놓지 못한다.");
                return;
            }
            _picking = null;
            picking.Done(spot);
            return;
        }
        _spot = spot;
        if (spot.Anchor is { } anchor && view.Anchor(anchor)?.At is { } at) _needle = view.Frame(at);
        if (_selected is { } selected && selected.Anchor != spot.Anchor) _selected = null;
        Rebuild();
    }

    void GoLine(string lineId)
    {
        _lineId = lineId;
        _selected = null; _spot = null; _picking = null; _needle = 0;
        HideNotice();
        Rebuild();
        _scroll.Offset = default;
    }

    // ── 다시 볼 것 ──
    Control ReviewCard(LineView view, ReviewView review)
    {
        var panel = new StackPanel { Spacing = 6 };
        panel.Children.Add(new TextBlock { Text = review.BeatsMoved ? "다시 볼 것 — 글이 바뀌어 박자가 제 낱말을 잃었다" : "다시 볼 것 — 글이 바뀌었다", FontWeight = FontWeight.Bold, Foreground = Brush.Parse("#B5431C"), TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(Ui.Small("전: " + review.OldText));
        panel.Children.Add(Ui.Small("지금: " + review.NewText));
        var lost = view.Anchors.Where(a => a.Lost).ToList();
        foreach (var anchor in lost)
        {
            var names = string.Join(", ", view.Bars.Where(b => b.Anchor == anchor.Name).Select(b => b.Title));
            var move = Ui.Tap($"박자 옮기기 — {(names.Length > 0 ? names : "빈 박자")}", "밀려난 박자를 새 낱말 앞에 놓는다");
            move.Name = "LostMove-" + anchor.Name;
            move.HorizontalAlignment = HorizontalAlignment.Stretch;
            move.Click += (_, _) => StartBeatMove(view, anchor);
            panel.Children.Add(move);
        }
        if (lost.Count == 0)
        {
            var accept = Ui.Tap("이대로 둔다 — 확인", "바뀐 글을 받아들인다");
            accept.Name = "StageAccept";
            accept.HorizontalAlignment = HorizontalAlignment.Stretch;
            accept.Click += (_, _) => Do(() => _desk.Accept(_lineId));
            panel.Children.Add(accept);
        }
        else
        {
            panel.Children.Add(Ui.Small("박자는 글 끝으로 밀려나 있다. 옮기지 않으면 타자기가 끝날 때 나온다."));
        }
        return new Border { Padding = new Thickness(12, 8), BorderThickness = new Thickness(3, 0, 0, 1), BorderBrush = Brush.Parse("#B5431C"), Child = panel };
    }

    void StartBeatMove(LineView view, AnchorView anchor)
    {
        var bars = view.Bars.Where(b => b.Anchor == anchor.Name).ToList();
        var hidden = bars.Count(b => !Shown.Contains(b.Kind));
        var what = bars.Count == 0 ? "빈 박자" : $"연출 {bars.Count}개" + (hidden > 0 ? $"(숨긴 것 {hidden}개도)" : "");
        _picking = new Pick($"박자를 놓을 낱말을 누른다 — {what}가 따라간다", WordsOnly: true, spot =>
        {
            var position = spot.Word ?? view.Anchor(spot.Anchor ?? "")?.WordPosition;
            if (position is null) { ShowNotice("그 자리에는 박자를 놓을 수 없다."); Rebuild(); return; }
            _spot = Work.Spot.At(anchor.Name);
            Do(() => _desk.PlaceBeat(_lineId, anchor.Name, position.Value));
        });
        Rebuild();
        _scroll.Offset = default;
    }

    // ── 거르기와 배율 ──
    Control FilterRow(LineView view)
    {
        var chips = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        var all = FilterChip("KindAll", "전체", null, _shown.Count == 0);
        all.Click += (_, _) => { _shown.Clear(); Rebuild(); };
        chips.Children.Add(all);
        foreach (var kind in CommandKinds.All)
        {
            var count = view.Bars.Count(b => b.Kind == kind);
            if (count == 0) continue;
            var chip = FilterChip("Kind-" + CommandKinds.Key(kind), $"{StagingDesk.KindShort(kind)} {count}", kind, _shown.Contains(kind));
            chip.Click += (_, _) => { if (!_shown.Remove(kind)) _shown.Add(kind); Rebuild(); };
            chips.Children.Add(chip);
        }
        var hidden = view.Bars.Count(b => !Shown.Contains(b.Kind));
        var zoom = Ui.Tap(_zoom == 1 ? "맞춤" : $"×{_zoom}", "타임라인의 배율");
        zoom.Name = "StageZoom";
        zoom.Click += (_, _) => { _zoom = _zoom == 1 ? 2 : _zoom == 2 ? 4 : 1; Rebuild(); };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), ColumnSpacing = 6, Margin = new Thickness(8, 6) };
        grid.Children.Add(new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = chips });
        if (hidden > 0)
        {
            var note = new TextBlock { Text = $"숨김 {hidden}", Classes = { "small" }, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(note, 1); grid.Children.Add(note);
        }
        Grid.SetColumn(zoom, 2); grid.Children.Add(zoom);
        return grid;
    }

    static Button FilterChip(string name, string text, CommandKind? kind, bool on) => new()
    {
        Name = name, Focusable = false, Content = text, FontSize = 12.5, MinHeight = 36, Padding = new Thickness(10, 4),
        FontWeight = on ? FontWeight.Bold : FontWeight.Normal,
        BorderThickness = new Thickness(1, 1, 1, on ? 3 : 1),
        BorderBrush = kind is { } k ? KindPaint.Brush(k) : Ui.Line,
        Background = on && kind is { } f ? KindPaint.Fill(f) : Brushes.Transparent,
    };

    // ── 바늘 ──
    Control NeedleRow(LineView view)
    {
        var prev = Ui.Tap("◀", "바늘을 한 프레임 앞으로");
        var next = Ui.Tap("▶", "바늘을 한 프레임 뒤로");
        (prev.Name, next.Name) = ("NeedlePrev", "NeedleNext");
        prev.Click += (_, _) => { _needle = Math.Max(view.FirstFrame, _needle - 1); Refresh(); };
        next.Click += (_, _) => { _needle = Math.Min(view.LastFrame, _needle + 1); Refresh(); };
        var seconds = _needle / LineView.FramesPerSecond;
        var time = new TextBlock { Text = $"바늘 {StagingDesk.SecondsText(seconds)} · {StagingDesk.FrameText(_needle)}", VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, FontSize = 13 };
        var list = Ui.Tap($"목록 {view.Bars.Count}", "이 줄의 연출을 모두 본다");
        list.Name = "StageList";
        list.Click += (_, _) => OpenList();
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"), ColumnSpacing = 6, Margin = new Thickness(8, 6) };
        grid.Children.Add(prev);
        Grid.SetColumn(time, 1); grid.Children.Add(time);
        Grid.SetColumn(next, 2); grid.Children.Add(next);
        Grid.SetColumn(list, 3); grid.Children.Add(list);
        return grid;
    }

    // ── 고른 연출 ──
    static string Frames(float seconds)
    {
        var frames = seconds * LineView.FramesPerSecond;
        return MathF.Abs(frames - MathF.Round(frames)) < 0.01f ? StagingDesk.FrameText((int)MathF.Round(frames)) : frames.ToString("0.#", CultureInfo.InvariantCulture) + "f";
    }

    Control? Properties(LineView view)
    {
        if (_selected is not { } address || view.Bar(address) is not { } bar) return null;

        var panel = new StackPanel { Spacing = 4 };
        var anchor = view.Anchor(bar.Anchor);
        var start = view.Frame(bar.Start);
        var span = bar.Duration is { } d && d > 0 ? $"{StagingDesk.FrameText(start)} → {StagingDesk.FrameText(view.Frame(bar.Start + d))}" : StagingDesk.FrameText(start);
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"), ColumnSpacing = 6 };
        head.Children.Add(new Border { Width = 6, CornerRadius = new CornerRadius(3), Background = KindPaint.Brush(bar.Kind), Margin = new Thickness(0, 2) });
        var name = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        name.Children.Add(new TextBlock { Text = bar.Title, FontWeight = FontWeight.Bold, TextTrimming = TextTrimming.CharacterEllipsis });
        name.Children.Add(new TextBlock { Text = $"{CommandKinds.Label(bar.Kind)} · {anchor?.Label ?? bar.Anchor} · {span}", Classes = { "small" }, TextTrimming = TextTrimming.CharacterEllipsis });
        Grid.SetColumn(name, 1); head.Children.Add(name);
        var values = Ui.Tap("값", "이 연출의 값을 바꾼다");
        var more = Ui.Tap("⋯", "복제 · 옮기기 · 빼기");
        (values.Name, more.Name) = ("StageValues", "StageMore");
        values.IsEnabled = more.IsEnabled = view.Editable;
        values.Click += (_, _) => OpenValues(bar);
        more.Click += (_, _) => OpenMore(bar);
        Grid.SetColumn(values, 2); head.Children.Add(values);
        Grid.SetColumn(more, 3); head.Children.Add(more);
        panel.Children.Add(head);

        var delay = (int)MathF.Round(bar.Delay * LineView.FramesPerSecond);
        panel.Children.Add(Stepper("지연", "Delay", Frames(bar.Delay), view.Editable,
            delta => Do(() => _desk.SetDelay(address, Math.Max(0, delay + delta)), toStart: true),
            () => AskNumber("지연 (프레임)", delay, value => Do(() => _desk.SetDelay(address, value), toStart: true))));
        if (bar.Resizable)
        {
            var length = (int)MathF.Round((bar.Duration ?? 0f) * LineView.FramesPerSecond);
            panel.Children.Add(Stepper("길이", "Length", Frames(bar.Duration ?? 0f), view.Editable,
                delta => Do(() => _desk.SetLength(address, Math.Max(0, length + delta))),
                () => AskNumber("길이 (프레임)", length, value => Do(() => _desk.SetLength(address, value)))));
        }
        else
        {
            panel.Children.Add(Ui.Small(bar.Duration is { } fixedLength && fixedLength > 0 ? $"길이 {Frames(fixedLength)} — 이 연출의 길이는 여기서 바꾸지 않는다." : "길이가 없다 — 그 순간에 바로 바뀐다."));
        }
        return new Border { Padding = new Thickness(12, 6), BorderThickness = new Thickness(0, 1, 0, 0), BorderBrush = Ui.Line, Child = panel };
    }

    static Control Stepper(string label, string name, string value, bool enabled, Action<int> step, Action ask)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("34,Auto,Auto,*,Auto,Auto"), ColumnSpacing = 4 };
        grid.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, FontSize = 13 });
        var column = 1;
        foreach (var (text, delta, id) in new[] { ("−5", -5, "Minus5"), ("−1", -1, "Minus1"), ("", 0, "Value"), ("+1", 1, "Plus1"), ("+5", 5, "Plus5") })
        {
            var button = Ui.Tap(delta == 0 ? value : text, delta == 0 ? $"{label}을 수로 적는다" : $"{label} {text}프레임");
            button.Name = name + id;
            button.IsEnabled = enabled;
            if (delta == 0) { button.HorizontalAlignment = HorizontalAlignment.Stretch; button.FontWeight = FontWeight.Bold; button.Click += (_, _) => ask(); }
            else button.Click += (_, _) => step(delta);
            Grid.SetColumn(button, column++);
            grid.Children.Add(button);
        }
        return grid;
    }

    void Select(CommandAddress address)
    {
        if (_view?.Bar(address) is not { } bar) return;
        if (_picking is not null) return;
        _selected = address;
        _spot = Work.Spot.At(bar.Anchor);
        _needle = _view.Frame(bar.Start);
        if (_shown.Count > 0) _shown.Add(bar.Kind);
        Rebuild();
    }

    /// <summary>고친 결과를 받는다. 거절이면 까닭을 알리고, 됐으면 다시 그린다.</summary>
    void Do(Func<StagingResult> act, bool toStart = false)
    {
        var before = _view;
        var result = Apply(act);
        Done(result, toStart);
        // 같은 자리의 연출은 적힌 차례로 선다. 뒤의 것이 앞의 것보다 먼저 시작할 수 없어서, 늦추면 뒤의 것이 함께 밀릴 수 있다.
        if (result is { Ok: true, Changed: true } && toStart && before is not null && _view is { } after && _selected is { } moved)
        {
            var pushed = after.Bars.Count(b => b.Address != moved && b.Anchor == moved.Anchor
                && before.Bar(b.Address) is { } was && after.Frame(b.Start) > before.Frame(was.Start));
            if (pushed > 0) ShowNotice($"같은 자리의 뒤 연출 {pushed}개가 함께 밀렸다. 뒤의 것은 앞의 것보다 먼저 시작하지 못한다.");
        }
    }

    void Done(StagingResult result, bool toStart = false)
    {
        if (!result.Ok)
        {
            ShowNotice(result.Problem ?? "고치지 못했다.");
            Rebuild();
            return;
        }
        HideNotice();
        if (result.Target is { } target) _selected = target;
        _view = _desk.Read(_lineId);
        if (_selected is { } address && _view?.Bar(address) is { } bar)
        {
            _spot = Work.Spot.At(bar.Anchor);
            if (toStart || result.Target is not null) _needle = _view.Frame(bar.Start);
            if (_shown.Count > 0) _shown.Add(bar.Kind);
        }
        if (result.Problem is { } problem) ShowNotice("고쳤지만 게임 폴더로 합치지 못했다. " + problem);
        Rebuild();
    }

    StagingResult Apply(Func<StagingResult> act)
    {
        _applying = true;
        try { return act(); }
        finally { _applying = false; }
    }

    // ── 시트 ──
    void OpenSheet(string title, Control content)
    {
        _sheetTitle = title;
        var close = Ui.Tap("✕", "닫기");
        close.Name = "SheetClose";
        close.Click += (_, _) => CloseSheet();
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(14, 6, 6, 0) };
        head.Children.Add(new TextBlock { Text = title, FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        Grid.SetColumn(close, 1); head.Children.Add(close);
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        grid.Children.Add(head);
        var scroll = new ScrollViewer { Content = content };
        Grid.SetRow(scroll, 1); grid.Children.Add(scroll);
        _sheet.Background = (TopLevel.GetTopLevel(this) as Window)?.Background ?? Application.Current?.FindResource("SystemControlBackgroundAltHighBrush") as IBrush ?? Brushes.White;
        _sheet.MaxHeight = Math.Max(240, Bounds.Height * 0.8);
        _sheet.Child = grid;
        _shade.IsVisible = _sheet.IsVisible = true;
    }

    void CloseSheet()
    {
        _shade.IsVisible = _sheet.IsVisible = false;
        _sheet.Child = null;
        _sheetTitle = null;
        Form = null;
    }

    void OpenList()
    {
        if (_view is not { } view) return;
        var list = new StackPanel();
        var i = 0;
        foreach (var bar in view.Bars.OrderBy(b => b.Start))
        {
            var hidden = !Shown.Contains(bar.Kind);
            var at = view.Frame(bar.Start);
            var end = bar.Duration is { } d && d > 0 ? " → " + StagingDesk.FrameText(view.Frame(bar.Start + d)) : "";
            var title = new TextBlock { Text = bar.Title, FontWeight = bar.Address == _selected ? FontWeight.Bold : FontWeight.Normal, Foreground = KindPaint.Brush(bar.Kind), TextTrimming = TextTrimming.CharacterEllipsis };
            var row = Ui.Row(title, Ui.Small($"{StagingDesk.FrameText(at)}{end} · {view.Anchor(bar.Anchor)?.Label ?? bar.Anchor} · {CommandKinds.Label(bar.Kind)}{(hidden ? " · 숨김" : "")}"));
            row.Name = "Cmd-" + i++;
            row.MinHeight = 48;
            row.Padding = new Thickness(14, 6);
            row.Click += (_, _) => { CloseSheet(); Select(bar.Address); };
            list.Children.Add(row);
        }
        if (view.Bars.Count == 0) list.Children.Add(Ui.Placeholder("연출이 없다", "낱말이나 자리를 고르고 「＋ 연출」을 누른다."));
        OpenSheet($"이 줄의 연출 {view.Bars.Count}", list);
    }

    void OpenAdd()
    {
        if (_view is not { } view || _spot is not { } spot) { ShowNotice("먼저 낱말이나 자리를 고른다."); return; }
        var where = StagingDesk.SpotLabel(view, spot);
        var list = new StackPanel { Margin = new Thickness(12, 4, 12, 12), Spacing = 6 };
        foreach (var kind in StagingDesk.DirectorKinds)
        {
            var button = Ui.Tap(CommandKinds.Label(kind));
            button.Name = "AddKind-" + CommandKinds.Key(kind);
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            button.BorderBrush = KindPaint.Brush(kind);
            button.BorderThickness = new Thickness(4, 1, 1, 1);
            button.Click += (_, _) => OpenCatalog(spot, where, kind);
            list.Children.Add(button);
        }
        OpenSheet($"연출 추가 — {where}", list);
    }

    void OpenCatalog(Spot spot, string where, CommandKind kind)
    {
        var query = new TextBox { PlaceholderText = "찾기", FontSize = 16, Margin = new Thickness(12, 4), Name = "AddQuery" };
        var list = new StackPanel();
        void Fill()
        {
            list.Children.Clear();
            foreach (var item in _desk.Catalog(kind, query.Text))
            {
                var row = Ui.Row(Ui.Bold(item.Short == item.Id ? item.Id : $"{item.Short}  ·  {item.Id}"), Ui.Small(item.Summary));
                row.Name = "AddCmd-" + item.Id;
                row.MinHeight = 48;
                row.Padding = new Thickness(14, 8);
                row.Click += (_, _) => OpenForm(spot, where, item);
                list.Children.Add(row);
            }
            if (list.Children.Count == 0) list.Children.Add(Ui.Placeholder("맞는 것이 없다", "이름이나 설명의 낱말로 찾는다."));
        }
        query.TextChanged += (_, _) => Fill();
        Fill();
        var panel = new StackPanel();
        panel.Children.Add(query);
        panel.Children.Add(list);
        OpenSheet($"{CommandKinds.Label(kind)} — {where}", panel);
    }

    void OpenForm(Spot spot, string where, CatalogItem item)
    {
        var fields = _desk.Fields(item.Id);
        // 꼭 적는 칸은 그 대본에서 가장 많이 쓰인 값으로 채워 둔다. 보고 바꾼다.
        var initial = fields.Select(f => !f.Optional && f.Default is null ? f.Candidates.FirstOrDefault() : null).ToList();
        var form = new ArgForm(fields, initial);
        OpenFormSheet($"{item.Short} — {where}", form, "넣기", () =>
        {
            var result = Apply(() => _desk.Add(_lineId, spot, item.Id, form.Values));
            if (!result.Ok) { ShowNotice(result.Problem ?? "넣지 못했다."); return; }
            CloseSheet();
            Done(result);
        });
    }

    void OpenValues(BarView bar)
    {
        var fields = _desk.Fields(bar.Name);
        var before = fields.Select(f => bar.Args.FirstOrDefault(a => a.Name == f.Name) is { Written: true } a ? a.Value : null).ToList();
        var form = new ArgForm(fields, before);
        OpenFormSheet($"{bar.Short} · 값", form, "바꾸기", () =>
        {
            var after = form.Values;
            var changed = fields.Select((f, i) => (f.Name, Before: before[i], After: after[i])).Where(x => x.Before != x.After).Select(x => (x.Name, x.After)).ToList();
            var result = Apply(() => _desk.SetValues(bar.Address, changed));
            if (!result.Ok) { ShowNotice(result.Problem ?? "바꾸지 못했다."); return; }
            CloseSheet();
            Done(result);
        });
    }

    void OpenFormSheet(string title, ArgForm form, string action, Action run)
    {
        var ok = Ui.Tap(action);
        ok.Name = "ArgOk";
        ok.HorizontalAlignment = HorizontalAlignment.Stretch;
        ok.FontWeight = FontWeight.Bold;
        ok.Click += (_, _) => run();
        var panel = new StackPanel { Margin = new Thickness(14, 6, 14, 14), Spacing = 12 };
        if (form.Fields.Count == 0) panel.Children.Add(Ui.Small("적을 칸이 없는 연출이다."));
        panel.Children.Add(form);
        panel.Children.Add(ok);
        OpenSheet(title, panel);
        Form = form;
    }

    void OpenMore(BarView bar)
    {
        var list = new StackPanel();
        void Item(string name, string title, string sub, Action run)
        {
            var row = Ui.Row(Ui.Bold(title), Ui.Small(sub));
            row.Name = name;
            row.Click += (_, _) => { CloseSheet(); run(); };
            list.Children.Add(row);
        }
        Item("MoreDuplicate", "복제", "같은 자리 · 같은 때에 하나 더 세운다.", () => Do(() => _desk.Duplicate(bar.Address)));
        Item("MoreMove", "다른 자리로 옮기기", "이 연출 하나만 다른 낱말이나 자리로. 지연은 따라가지 않는다.", () =>
        {
            _picking = new Pick($"「{bar.Title}」을 옮길 낱말이나 자리를 누른다", WordsOnly: false, spot => Do(() => _desk.MoveTo(bar.Address, spot)));
            Rebuild();
            _scroll.Offset = default;
        });
        Item("MoreRemove", "빼기", "이 연출을 뺀다. 되돌리기로 살린다.", () =>
        {
            var result = Apply(() => _desk.Remove(bar.Address));
            if (result.Ok) { _selected = null; ShowNotice($"「{bar.Title}」을 뺐다.", "되돌리기", () => { Guard(_desk.Undo); Rebuild(); }); Rebuild(); }
            else Done(result);
        });
        OpenSheet(bar.Title, list);
    }

    void AskNumber(string title, int now, Action<int> done)
    {
        var box = new TextBox { Text = now.ToString(CultureInfo.InvariantCulture), FontSize = 18, Name = "NumberBox" };
        box.TextInputOptions_Number();
        var ok = Ui.Tap("확인");
        ok.Name = "NumberOk";
        void Commit()
        {
            if (!int.TryParse((box.Text ?? "").Trim().TrimEnd('f', 'F'), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) || value < 0)
            {
                ShowNotice("0 이상의 프레임 수를 적는다.");
                return;
            }
            CloseSheet();
            done(value);
        }
        ok.Click += (_, _) => Commit();
        box.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) { e.Handled = true; Commit(); } };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8, Margin = new Thickness(14, 6, 14, 14) };
        grid.Children.Add(box);
        Grid.SetColumn(ok, 1); grid.Children.Add(ok);
        OpenSheet(title, grid);
        box.Focus();
        box.SelectAll();
    }

    // ── 알림 ──
    internal void ShowNotice(string text, string? action = null, Action? run = null)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
        grid.Children.Add(new TextBlock { Text = text, FontSize = 13, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
        var button = Ui.Tap(action ?? "닫기");
        button.Name = "StageNoticeAction";
        button.Click += (_, _) => { HideNotice(); run?.Invoke(); };
        Grid.SetColumn(button, 1); grid.Children.Add(button);
        _notice.Child = grid;
        _notice.IsVisible = true;
    }

    void HideNotice() => _notice.IsVisible = false;

    // ── Player ──
    /// <summary>바늘의 시각을 Player에 묻는다. 이어하기 저장은 바뀌지 않는다.</summary>
    void SendSeek(bool quiet)
    {
        if (_view is not { } view) return;
        _sent = (_needle, _desk.Revision, _lineId);
        var seek = _desk.Seek(view, _needle);
        _owner.SendToPlayer(new PlayerAsk(PlayKind.AtTime, seek.Line, seek.AtUs), quiet);
    }

    /// <summary>
    /// 화면을 나눠 옆에 Player를 띄워 놓았으면, 바늘을 옮기거나 연출을 고칠 때마다 조금 뒤에 다시 보낸다.
    /// 잇따라 옮기는 동안에는 보내지 않고 멈춘 뒤에 한 번 보낸다.
    /// </summary>
    void Follow()
    {
        if (!_follow || _sent is not { } sent) return;
        if (sent == (_needle, _desk.Revision, _lineId)) return;
        _followTimer.Stop();
        _followTimer.Start();
    }

    internal void FollowTick()
    {
        _followTimer.Stop();
        if (_follow && PlayerLink.SplitScreen) SendSeek(quiet: true);
        else _follow = false;
    }

    internal bool FollowPending => _followTimer.IsEnabled;
    internal bool Following => _follow;
    internal string StatusText => _status.Text ?? "";

    public async Task<bool> FlushAsync()
    {
        await _story.SettleAsync();
        return true;
    }

    public void PlayerStatus(string text) => _status.Text = text;
    public void PlayerNotice(string text, string? action, Action? run) => ShowNotice(text, action, run);

    public void PlayerDone(PlayerAsk ask, PlayerResult result)
    {
        HideNotice();
        // 옆에 띄워 「이 시각」을 보냈으면 그때부터 바늘을 따라오게 한다.
        _follow = result.State == PlayerState.Shown && ask.Kind == PlayKind.AtTime;
        if (_follow) _status.Text = result.Text + " · 바늘을 따라온다";
    }

    // ── 뒤로 ──
    /// <summary>열린 시트 → 옮길 곳 묻기 → 이 화면의 차례로 한 단계씩 닫는다.</summary>
    public bool HandleBack()
    {
        if (_sheet.IsVisible) { CloseSheet(); return true; }
        if (_picking is not null) { _picking = null; Rebuild(); return true; }
        _owner.CloseStagingLine(_fromScript);
        return true;
    }

    public void OnLeave()
    {
        _story.Merged -= OnMerged;
        _followTimer.Stop();
        _follow = false;
        Remember();
        AppState.Save();
    }
}

static class TextBoxOptions
{
    /// <summary>수를 적는 칸이다. 폰의 키보드가 숫자판으로 뜬다.</summary>
    public static void TextInputOptions_Number(this TextBox box) =>
        Avalonia.Input.TextInput.TextInputOptions.SetContentType(box, Avalonia.Input.TextInput.TextInputContentType.Digits);
}
