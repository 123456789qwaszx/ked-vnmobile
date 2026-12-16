using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using Ked.Presentation.Core;
using Km.Ui.Work;
using St.Authoring.Editing;

namespace Km.Ui.Views;

/// <summary>종류마다의 색. 타임라인의 막대, 목록의 점, 줄 목록의 수가 같은 색을 쓴다.</summary>
static class KindPaint
{
    public static Color Of(CommandKind kind) => kind switch
    {
        CommandKind.Camera => Color.Parse("#2F6FED"),
        CommandKind.Placement => Color.Parse("#0E9F6E"),
        CommandKind.Expression => Color.Parse("#D97706"),
        CommandKind.Acting => Color.Parse("#DB2777"),
        CommandKind.Emoji => Color.Parse("#7C3AED"),
        CommandKind.Screen => Color.Parse("#52607A"),
        CommandKind.Sound => Color.Parse("#0891B2"),
        _ => Color.Parse("#8A8A8A"),
    };

    public static IBrush Brush(CommandKind kind) => new SolidColorBrush(Of(kind));
    public static IBrush Fill(CommandKind kind) => new SolidColorBrush(Of(kind), 0.22);
}

/// <summary>
/// 한 줄의 타임라인을 그린다. 위에서부터 눈금 · 자리(앵커)의 핀 · 종류마다의 트랙이다.
/// 눈금의 0은 대사창이 열리는 때다. 그 앞(열리기 전)은 음수로 선다.
/// 같은 종류가 겹치면 아래 칸으로 내리고, 같은 때에 선 점들은 하나로 묶어 수를 적는다 — 묶음을 거듭 누르면 차례로 고른다.
/// 막대를 누르면 그것을 고르고, 빈 곳이나 눈금을 누르면 바늘이 간다. 바늘은 아무것도 고치지 않는다.
/// 고른 막대는 끌 수 있다: 몸통을 끌면 지연이, 오른쪽 끝을 끌면 길이가 바뀐다. 끄는 동안에는 그려 보이기만 하고 놓을 때 한 번 알린다.
/// 고르지 않은 막대는 끌리지 않는다 — 화면을 옆으로 밀다가 연출이 옮겨지지 않게.
/// </summary>
public sealed class TimelineStrip : Control
{
    public const double Ruler = 22, Pins = 24, Lane = 30, Pad = 12, PointWidth = 16;
    const int MaxLanes = 4, Tail = 6;

    public sealed record Item(IReadOnlyList<BarView> Bars, int Lane, double X, double Width);
    public sealed record Track(CommandKind Kind, int Lanes, IReadOnlyList<Item> Items, double Top)
    {
        public double Height => Lanes * Lane;
    }
    public sealed record HitResult(BarView? Bar, string? Anchor, int Frame);

    public enum DragKind { None, Move, Resize }
    const double Grip = 16;   // 오른쪽 끝에서 이만큼 안쪽까지가 길이의 손잡이다

    DragKind _drag;
    BarView? _dragBar;
    int _dragFrames;

    LineView? _view;
    IReadOnlyList<Track> _tracks = [];
    CommandAddress? _selected;
    string? _anchor;
    int _needle;
    double _px = 4;
    Point? _down;
    bool _scrub;

    public event Action<BarView>? BarTapped;
    /// <summary>고른 막대를 끌어 놓았다. 프레임은 지금의 지연(Move)이나 길이(Resize)에 더할 수다.</summary>
    public event Action<BarView, DragKind, int>? BarDragged;
    public event Action<string>? AnchorTapped;
    public event Action<int>? NeedleMoved;

    public IReadOnlyList<Track> Tracks => _tracks;
    public double PxPerFrame => _px;

    public void Set(LineView view, IReadOnlySet<CommandKind> shown, CommandAddress? selected, string? anchor, int needle, double pxPerFrame)
    {
        _view = view; _selected = selected; _anchor = anchor; _needle = needle; _px = Math.Max(0.5, pxPerFrame);
        _tracks = Layout(view, shown, _px);
        InvalidateMeasure();
        InvalidateVisual();
    }

    public static double WidthOf(LineView view, double px) => Pad * 2 + (view.LastFrame - view.FirstFrame + Tail) * px;

    /// <summary>화면 폭에 줄 전체가 들어오는 배율.</summary>
    public static double FitPx(LineView view, double viewport) => Math.Max(1.0, (viewport - Pad * 2) / Math.Max(1, view.LastFrame - view.FirstFrame + Tail));

    static double XOf(LineView view, float seconds, double px) => Pad + ((seconds - view.Origin) * LineView.FramesPerSecond - view.FirstFrame) * px;
    public double XOfFrame(int frame) => _view is null ? 0 : Pad + (frame - _view.FirstFrame) * _px;
    int FrameAt(double x) => _view is null ? 0 : Math.Clamp((int)Math.Round((x - Pad) / _px) + _view.FirstFrame, _view.FirstFrame, _view.LastFrame + Tail);

    public static IReadOnlyList<Track> Layout(LineView view, IReadOnlySet<CommandKind> shown, double px)
    {
        var tracks = new List<Track>();
        var top = Ruler + Pins;
        foreach (var kind in CommandKinds.All)
        {
            if (!shown.Contains(kind)) continue;
            var bars = view.Bars.Where(b => b.Kind == kind).OrderBy(b => b.Start).ToList();
            if (bars.Count == 0) continue;

            // 같은 프레임에 선 점들을 묶는다.
            var groups = new List<List<BarView>>();
            foreach (var bar in bars)
            {
                if (bar.IsPoint && groups.Count > 0 && groups[^1][0].IsPoint && view.Frame(groups[^1][0].Start) == view.Frame(bar.Start)) groups[^1].Add(bar);
                else groups.Add([bar]);
            }

            var ends = new List<double>();
            var items = new List<Item>();
            foreach (var group in groups)
            {
                var first = group[0];
                var x = XOf(view, first.Start, px);
                var width = first.IsPoint ? PointWidth + (group.Count > 1 ? 18 : 0) : Math.Max(first.Duration!.Value * LineView.FramesPerSecond * px, 8);
                if (first.IsPoint) x -= PointWidth / 2;
                var lane = ends.FindIndex(end => end <= x - 2);
                if (lane < 0)
                {
                    if (ends.Count < MaxLanes) { ends.Add(0); lane = ends.Count - 1; }
                    else lane = ends.IndexOf(ends.Min());
                }
                ends[lane] = x + width;
                items.Add(new Item(group, lane, x, width));
            }
            var track = new Track(kind, Math.Max(1, ends.Count), items, top);
            tracks.Add(track);
            top += track.Height;
        }
        return tracks;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (_view is null) return new Size(0, Ruler + Pins + Lane);
        var height = Ruler + Pins + Math.Max(Lane, _tracks.Sum(t => t.Height));
        return new Size(WidthOf(_view, _px), height);
    }

    // ── 누르기 ──
    public HitResult Hit(Point p)
    {
        var frame = FrameAt(p.X);
        if (_view is null) return new HitResult(null, null, frame);
        if (p.Y >= Ruler && p.Y < Ruler + Pins)
        {
            var pin = _view.Anchors.Where(a => a.At is not null)
                .Select(a => (a, d: Math.Abs(XOf(_view, a.At!.Value, _px) - p.X))).Where(x => x.d <= 22).OrderBy(x => x.d).Select(x => x.a).FirstOrDefault();
            return new HitResult(null, pin?.Name, frame);
        }
        foreach (var track in _tracks)
        {
            if (p.Y < track.Top || p.Y >= track.Top + track.Height) continue;
            var lane = (int)((p.Y - track.Top) / Lane);
            var item = track.Items.Where(i => i.Lane == lane && p.X >= i.X - 8 && p.X <= i.X + i.Width + 8)
                .OrderBy(i => Math.Abs(i.X + i.Width / 2 - p.X)).FirstOrDefault();
            if (item is null) break;
            // 묶음은 고른 것의 다음 것으로 넘어간다.
            var at = item.Bars.ToList().FindIndex(b => b.Address == _selected);
            return new HitResult(item.Bars[(at + 1) % item.Bars.Count], null, frame);
        }
        return new HitResult(null, null, frame);
    }

    // ── 끌기 ──
    public DragKind Dragging => _drag;
    public int DragFrames => _dragFrames;

    Item? ItemAt(Point p)
    {
        foreach (var track in _tracks)
        {
            if (p.Y < track.Top || p.Y >= track.Top + track.Height) continue;
            var lane = (int)((p.Y - track.Top) / Lane);
            return track.Items.Where(i => i.Lane == lane && p.X >= i.X - 8 && p.X <= i.X + i.Width + 8)
                .OrderBy(i => Math.Abs(i.X + i.Width / 2 - p.X)).FirstOrDefault();
        }
        return null;
    }

    /// <summary>고른 막대 위에서 눌렀으면 끌기를 시작한다. 시작했으면 true.</summary>
    public bool BeginDrag(Point p)
    {
        _drag = DragKind.None;
        if (_view is null || _selected is not { } selected || ItemAt(p) is not { } item) return false;
        if (item.Bars.FirstOrDefault(b => b.Address == selected) is not { } bar) return false;
        _dragBar = bar;
        _dragFrames = 0;
        _drag = !bar.IsPoint && bar.Resizable && item.Width >= Grip * 2 && p.X >= item.X + item.Width - Grip ? DragKind.Resize : DragKind.Move;
        return true;
    }

    /// <summary>끄는 만큼을 프레임으로 맞춘다. 지연은 앞선 기다림 아래로, 길이는 0 아래로 내려가지 않는다.</summary>
    public void MoveDrag(Point from, Point to)
    {
        if (_drag == DragKind.None || _dragBar is not { } bar) return;
        var frames = (int)Math.Round((to.X - from.X) / _px);
        var least = _drag == DragKind.Move
            ? (int)Math.Ceiling((bar.Floor - bar.Delay) * LineView.FramesPerSecond - 0.001)
            : -(int)Math.Round((bar.Duration ?? 0f) * LineView.FramesPerSecond);
        frames = Math.Max(frames, least);
        if (frames == _dragFrames) return;
        _dragFrames = frames;
        InvalidateVisual();
    }

    /// <summary>놓는다. 움직였으면 알리고 true. 제자리면 false — 누른 것으로 친다.</summary>
    public bool EndDrag()
    {
        var (kind, bar, frames) = (_drag, _dragBar, _dragFrames);
        _drag = DragKind.None;
        _dragBar = null;
        _dragFrames = 0;
        InvalidateVisual();
        if (kind == DragKind.None || bar is null || frames == 0) return false;
        BarDragged?.Invoke(bar, kind, frames);
        return true;
    }

    /// <summary>그 자리를 누른 것으로 친다. 시험도 이 길로 누른다.</summary>
    public void Tap(Point p)
    {
        var hit = Hit(p);
        if (hit.Bar is { } bar) BarTapped?.Invoke(bar);
        else if (hit.Anchor is { } anchor) AnchorTapped?.Invoke(anchor);
        else NeedleMoved?.Invoke(hit.Frame);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        _down = e.GetPosition(this);
        _scrub = _down.Value.Y < Ruler;
        if (!_scrub && BeginDrag(_down.Value))
        {
            // 고른 막대 위다 — 옆으로 밀어 보는 것(스크롤)이 가져가지 않게 하고 끝까지 받는다.
            e.PreventGestureRecognition();
            e.Pointer.Capture(this);
        }
        if (_scrub)
        {
            // 눈금 위에서는 끌어서 바늘을 옮긴다. 옆으로 밀어 보는 것(스크롤)이 가져가지 않게 한다.
            e.PreventGestureRecognition();
            e.Pointer.Capture(this);
            NeedleMoved?.Invoke(FrameAt(_down.Value.X));
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_scrub && _down is not null) NeedleMoved?.Invoke(FrameAt(e.GetPosition(this).X));
        else if (_drag != DragKind.None && _down is { } from) MoveDrag(from, e.GetPosition(this));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var dragging = _drag != DragKind.None;
        if (_down is { } down && !_scrub && !EndDrag())
        {
            var up = e.GetPosition(this);
            if (Math.Abs(up.X - down.X) < 10 && Math.Abs(up.Y - down.Y) < 10) Tap(up);
        }
        if (_scrub || dragging) e.Pointer.Capture(null);
        _down = null;
        _scrub = false;
    }

    // ── 그리기 ──
    public override void Render(DrawingContext context)
    {
        if (_view is not { } view) return;
        var ink = TextElement.GetForeground(this) ?? Brushes.Black;
        var inkColor = (ink as ISolidColorBrush)?.Color ?? Colors.Black;
        var faint = new Pen(new SolidColorBrush(inkColor, 0.14), 1);
        var strong = new Pen(new SolidColorBrush(inkColor, 0.45), 1);
        var dim = new SolidColorBrush(inkColor, 0.6);
        var w = Bounds.Width;
        var h = Bounds.Height;
        context.FillRectangle(Brushes.Transparent, new Rect(0, 0, w, h));

        // 열리기 전의 구간을 옅게 깐다.
        var zero = XOfFrame(0);
        if (view.FirstFrame < 0) context.FillRectangle(new SolidColorBrush(inkColor, 0.05), new Rect(0, Ruler, zero, h - Ruler));

        // 눈금. 배율에 따라 5 · 10 · 30프레임마다 수를 적는다.
        var step = _px >= 6 ? 5 : _px >= 3 ? 10 : 30;
        var minor = step == 5 ? 1 : step == 10 ? 5 : 10;
        for (var f = Floor(view.FirstFrame, minor); f <= view.LastFrame + Tail; f += minor)
        {
            if (f < view.FirstFrame) continue;
            var x = Math.Round(XOfFrame(f)) + 0.5;
            var major = f % step == 0;
            context.DrawLine(major ? strong : faint, new Point(x, major ? Ruler - 8 : Ruler - 4), new Point(x, Ruler));
            if (major)
            {
                context.DrawLine(faint, new Point(x, Ruler), new Point(x, h));
                Text(context, f.ToString(CultureInfo.InvariantCulture), new Point(x + 2, 1), 10, f == 0 ? ink : dim);
            }
        }
        context.DrawLine(strong, new Point(0, Ruler + 0.5), new Point(w, Ruler + 0.5));
        context.DrawLine(strong, new Point(Math.Round(zero) + 0.5, Ruler), new Point(Math.Round(zero) + 0.5, h));

        // 자리의 핀.
        double lastRight = double.MinValue;
        foreach (var anchor in view.Anchors)
        {
            if (anchor.At is not { } at) continue;
            var x = XOf(view, at, _px);
            var on = anchor.Name == _anchor;
            var color = anchor.Lost ? Brush.Parse("#B5431C") : on ? ink : dim;
            var y = Ruler + 3;
            var geometry = new StreamGeometry();
            using (var g = geometry.Open())
            {
                g.BeginFigure(new Point(x - 5, y), true);
                g.LineTo(new Point(x + 5, y));
                g.LineTo(new Point(x, y + 8));
                g.EndFigure(true);
            }
            context.DrawGeometry(on || anchor.Lost ? color : null, new Pen(color, 1.2), geometry);
            context.DrawLine(new Pen(color, on ? 1.4 : 0.8) { DashStyle = on ? null : DashStyle.Dash }, new Point(x, y + 8), new Point(x, h));
            var label = anchor.Estimated ? anchor.Label + "~" : anchor.Label;
            var measured = Measure(label, 10.5);
            var left = x + 7;
            if (left > lastRight + 4)
            {
                Text(context, label, new Point(left, Ruler + 4), 10.5, color, on ? FontWeight.Bold : FontWeight.Normal);
                lastRight = left + measured;
            }
        }

        // 트랙.
        foreach (var track in _tracks)
        {
            context.DrawLine(faint, new Point(0, track.Top + 0.5), new Point(w, track.Top + 0.5));
            var color = KindPaint.Brush(track.Kind);
            foreach (var item in track.Items)
            {
                var top = track.Top + item.Lane * Lane + 4;
                var picked = item.Bars.Any(b => b.Address == _selected);
                var first = item.Bars[0];
                var next = track.Items.Where(i => i.Lane == item.Lane && i.X > item.X).Select(i => i.X).DefaultIfEmpty(w).Min();
                if (first.IsPoint)
                {
                    var cx = item.X + PointWidth / 2;
                    var cy = top + (Lane - 8) / 2;
                    var diamond = new StreamGeometry();
                    using (var g = diamond.Open())
                    {
                        g.BeginFigure(new Point(cx, cy - 7), true);
                        g.LineTo(new Point(cx + 7, cy));
                        g.LineTo(new Point(cx, cy + 7));
                        g.LineTo(new Point(cx - 7, cy));
                        g.EndFigure(true);
                    }
                    context.DrawGeometry(picked ? color : KindPaint.Fill(track.Kind), new Pen(picked ? ink : color, picked ? 2 : 1.2), diamond);
                    var shown = picked ? item.Bars.First(b => b.Address == _selected) : first;
                    var caption = item.Bars.Count > 1 ? $"×{item.Bars.Count} {(picked ? shown.Title : "")}".TrimEnd() : shown.Title;
                    var room = next - (item.X + PointWidth) - 6;
                    if (room > 18) Text(context, Fit(caption, 11, room), new Point(item.X + PointWidth + 3, cy - 8), 11, picked ? ink : color);
                }
                else
                {
                    var rect = new Rect(item.X, top, item.Width, Lane - 8);
                    context.DrawRectangle(picked ? KindPaint.Brush(track.Kind) : KindPaint.Fill(track.Kind), new Pen(picked ? ink : color, picked ? 2 : 1), rect, 4, 4);
                    if (rect.Width > 20)
                    {
                        using (context.PushClip(rect.Deflate(new Thickness(4, 0))))
                            Text(context, Fit(first.Title, 11, rect.Width - 8), new Point(rect.X + 5, rect.Y + 3), 11, picked ? Brushes.White : ink);
                    }
                }
            }
        }
        if (_tracks.Count == 0) Text(context, "보이는 연출이 없다", new Point(Pad, Ruler + Pins + 6), 12, dim);

        // 끄는 중인 막대의 새 자리 — 점선으로 겹쳐 그리고 몇 프레임인지 적는다.
        if (_drag != DragKind.None && _dragBar is { } moving && _dragFrames != 0)
        {
            foreach (var track in _tracks)
            {
                if (track.Items.FirstOrDefault(i => i.Bars.Any(b => b.Address == moving.Address)) is not { } item) continue;
                var top = track.Top + item.Lane * Lane + 4;
                var shift = _dragFrames * _px;
                var ghost = _drag == DragKind.Move
                    ? new Rect(item.X + shift, top, Math.Max(item.Width, PointWidth), Lane - 8)
                    : new Rect(item.X, top, Math.Max(4, item.Width + shift), Lane - 8);
                context.DrawRectangle(null, new Pen(ink, 1.6) { DashStyle = DashStyle.Dash }, ghost, 4, 4);
                var sign = _dragFrames > 0 ? "+" : "";
                Text(context, $"{(_drag == DragKind.Move ? "지연" : "길이")} {sign}{_dragFrames}f", new Point(ghost.Right + 4, ghost.Y + 3), 11, ink, FontWeight.Bold);
            }
        }

        // 바늘.
        var nx = Math.Round(XOfFrame(_needle)) + 0.5;
        var needle = Brush.Parse("#D0342C");
        context.DrawLine(new Pen(needle, 1.6), new Point(nx, 0), new Point(nx, h));
        context.FillRectangle(needle, new Rect(nx - 5, 0, 10, 6));
    }

    static int Floor(int value, int step) => (int)Math.Floor(value / (double)step) * step;

    static readonly Typeface Face = new(FontFamily.Default);

    static double Measure(string text, double size) =>
        new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Face, size, Brushes.Black).Width;

    static string Fit(string text, double size, double room)
    {
        if (Measure(text, size) <= room) return text;
        for (var n = text.Length - 1; n > 0; n--)
            if (Measure(text[..n] + "…", size) <= room) return text[..n] + "…";
        return "";
    }

    static void Text(DrawingContext context, string text, Point at, double size, IBrush brush, FontWeight weight = FontWeight.Normal)
    {
        if (text.Length == 0) return;
        var face = weight == FontWeight.Normal ? Face : new Typeface(FontFamily.Default, FontStyle.Normal, weight);
        context.DrawText(new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, size, brush), at);
    }
}
