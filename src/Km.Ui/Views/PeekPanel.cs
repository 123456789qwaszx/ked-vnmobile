using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Km.Ui.Work;

namespace Km.Ui.Views;

/// <summary>두 쪽의 내용을 나란히 보인다 — 글이면 다른 줄을, 그림이면 두 그림을, 그 밖이면 크기를. 고르기와 되찾기가 같이 쓴다.</summary>
static class PeekPanel
{
    static readonly IBrush Theirs = Brush.Parse("#B5431C");

    public static Control Build(FilePeek peek, string mineLabel, string theirsLabel)
    {
        var panel = new StackPanel { Spacing = 6, Margin = new Thickness(0, 4) };
        panel.Children.Add(Ui.Small($"{mineLabel}: {Size(peek.MineSize)} · {theirsLabel}: {Size(peek.TheirsSize)}"));
        if (peek.Note is not null) panel.Children.Add(Ui.Small(peek.Note));

        if (peek.Kind == PeekKind.Image)
        {
            var pair = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 8 };
            pair.Children.Add(Picture(peek.MineFile, mineLabel));
            var right = Picture(peek.TheirsFile, theirsLabel);
            Grid.SetColumn(right, 1); pair.Children.Add(right);
            panel.Children.Add(pair);
        }

        foreach (var hunk in peek.Hunks)
        {
            var block = new StackPanel { Spacing = 2 };
            block.Children.Add(Side(mineLabel, hunk.Mine, hunk.MineMore, Ui.Line));
            block.Children.Add(Side(theirsLabel, hunk.Theirs, hunk.TheirsMore, Theirs));
            panel.Children.Add(new Border { Padding = new Thickness(0, 4), BorderThickness = new Thickness(0, 1, 0, 0), BorderBrush = Ui.Line, Child = block });
        }
        if (peek.MoreHunks > 0) panel.Children.Add(Ui.Small($"다른 곳이 {peek.MoreHunks}군데 더 있다."));
        return panel;
    }

    // 한쪽의 줄들. 어느 쪽인지는 말로 적는다 — 빛깔만으로 가르지 않는다.
    static Control Side(string label, IReadOnlyList<string> lines, int more, IBrush edge)
    {
        var side = new StackPanel { Spacing = 1 };
        side.Children.Add(Ui.Small(label + (lines.Count == 0 ? " — 이 자리에 없다" : "")));
        foreach (var line in lines) side.Children.Add(new TextBlock { Text = line, FontSize = 13, TextWrapping = TextWrapping.Wrap });
        if (more > 0) side.Children.Add(Ui.Small($"… 외 {more}줄"));
        return new Border { Padding = new Thickness(8, 2), BorderThickness = new Thickness(3, 0, 0, 0), BorderBrush = edge, Child = side };
    }

    static Control Picture(string? file, string label)
    {
        var box = new StackPanel { Spacing = 2, HorizontalAlignment = HorizontalAlignment.Left };
        box.Children.Add(Ui.Small(label));
        box.Children.Add(file is not null && Ui.Thumb(file, portrait: false, size: 88) is { } thumb ? thumb : Ui.Small("없다"));
        return box;
    }

    static string Size(long? bytes) => bytes is { } size ? LibraryDesk.SizeText(size) : "없다";
}
