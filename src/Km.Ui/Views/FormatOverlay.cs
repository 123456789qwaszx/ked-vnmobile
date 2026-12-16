using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Utilities;
using Avalonia.VisualTree;
using Vn.Authoring.Model;

namespace Km.Ui.Views;

/// <summary>
/// 글 칸 위에 작가용 글 서식을 겹쳐 그린다 (화면 시안 Q1-01 4.3). 글 칸은 Avalonia의 것 그대로 두고 건드리지 않는다 —
/// 입력 · 커서 · 고른 범위 · 한글 조합은 폰에서 확인한 그대로다(제작 준비 P2).
///
/// 글 칸이 글자를 놓은 것과 똑같이 한 번 더 놓고(같은 글꼴 · 크기 · 폭 · 줄 높이), 서식이 걸린 구간만 그린다:
/// 바탕색은 옅게 칠하고, 글자색은 그 색으로 글자를 덧그리고, 굵게는 조금 옆에 한 번 더 그리고, 취소선과 기울임은 줄을 긋는다.
/// 글자의 폭을 바꾸는 것은 그리지 않는다 — 폭이 달라지면 글 칸의 커서와 어긋난다. 그래서 기울임은 밑줄로 보이고, 글꼴과 크기는 보이지 않는다
/// (PC에서 넣은 것은 지워지지 않는다). 누르는 것은 받지 않는다.
/// </summary>
public sealed class FormatOverlay : Control
{
    readonly TextBox _box;
    TextPresenter? _presenter;
    IReadOnlyList<WriterSpan> _spans = [];
    string _spansText = "";

    public FormatOverlay(TextBox box)
    {
        _box = box;
        IsHitTestVisible = false;
        box.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty || e.Property == BoundsProperty || e.Property == TextBox.FontSizeProperty) InvalidateVisual();
        };
    }

    /// <summary>그릴 서식과, 그 서식이 자리를 잰 글. 글 칸의 글이 그 뒤로 바뀌었으면 그릴 때 자리를 옮겨 잰다.</summary>
    public void Set(IReadOnlyList<WriterSpan> spans, string text)
    {
        if (_spans.Count == 0 && spans.Count == 0) return;
        _spans = spans;
        _spansText = text;
        InvalidateVisual();
    }

    /// <summary>지금 글 칸의 글에 맞춘 서식 구간. 시험이 본다.</summary>
    internal IReadOnlyList<WriterSpan> Shown()
    {
        var text = _box.Text ?? "";
        return _spans.Count == 0 ? [] : text == _spansText ? WriterMarkMath.Normalize(_spans, text.Length) : WriterMarkMath.Rebase(_spans, _spansText, text);
    }

    public override void Render(DrawingContext context)
    {
        if (_spans.Count == 0) return;
        _presenter ??= _box.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault();
        if (_presenter is not { } presenter || presenter.TranslatePoint(default, this) is not { } origin) return;
        var text = _box.Text ?? "";
        var spans = Shown();
        if (text.Length == 0 || spans.Count == 0) return;

        var ink = presenter.Foreground ?? Brushes.Black;
        var typeface = new Typeface(presenter.FontFamily, presenter.FontStyle, presenter.FontWeight, presenter.FontStretch);
        var width = presenter.TextLayout.MaxWidth;

        TextLayout Build(Func<WriterLook, IBrush?> brush, Func<WriterLook, TextDecorationCollection?>? lines = null)
        {
            var overrides = new List<ValueSpan<TextRunProperties>>();
            foreach (var span in spans)
            {
                var foreground = brush(span.Look);
                var decorations = lines?.Invoke(span.Look);
                if (foreground is null && decorations is null) continue;
                overrides.Add(new ValueSpan<TextRunProperties>(span.Start, span.Length,
                    new GenericTextRunProperties(typeface, presenter.FontSize, decorations, foreground ?? Brushes.Transparent)));
            }
            return new TextLayout(text, typeface, presenter.FontSize, Brushes.Transparent, presenter.TextAlignment, presenter.TextWrapping,
                null, null, presenter.FlowDirection, width, double.PositiveInfinity, presenter.LineHeight, presenter.LetterSpacing, 0, null, overrides);
        }

        IBrush Of(WriterRgb rgb) => new SolidColorBrush(Color.FromRgb(rgb.R, rgb.G, rgb.B));
        IBrush InkOf(WriterLook look) => look.Color is { } color ? Of(color) : ink;

        // 바탕색 — 글자 위에 옅게 칠한다. 글 칸의 고른 범위 표시는 그 아래에서 비친다.
        using (var plain = Build(_ => null))
        {
            foreach (var span in spans)
            {
                if (span.Look.Fill is not { } fill) continue;
                var tint = new SolidColorBrush(Color.FromRgb(fill.R, fill.G, fill.B), 0.45);
                foreach (var rect in plain.HitTestTextRange(span.Start, span.Length))
                    context.FillRectangle(tint, rect.Translate(origin));
            }
        }

        // 글자색과 줄 — 색이 걸린 글자를 그 색으로 덧그리고, 취소선과 기울임의 밑줄을 긋는다.
        using (var colored = Build(
                   look => look.Color is { } color ? Of(color) : null,
                   look =>
                   {
                       if (!look.Strike && !look.Italic) return null;
                       var set = new TextDecorationCollection();
                       if (look.Strike) set.Add(new TextDecoration { Location = TextDecorationLocation.Strikethrough, Stroke = InkOf(look), StrokeThickness = 1.4, StrokeThicknessUnit = TextDecorationUnit.Pixel });
                       if (look.Italic) set.Add(new TextDecoration { Location = TextDecorationLocation.Underline, Stroke = InkOf(look), StrokeThickness = 1, StrokeThicknessUnit = TextDecorationUnit.Pixel, StrokeDashArray = [2, 2] });
                       return set;
                   }))
            colored.Draw(context, origin);

        // 굵게 — 같은 글자를 조금 옆에 한 번 더 그린다. 폭은 그대로다.
        using (var bold = Build(look => look.Bold ? InkOf(look) : null))
        {
            bold.Draw(context, origin + new Vector(0.7, 0));
            bold.Draw(context, origin + new Vector(0.35, 0));
        }
    }
}
