using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Km.Ui.Views;

/// <summary>화면들이 같이 쓰는 작은 조각. 위 막대, 아래 메뉴, 눌리는 줄.</summary>
static class Ui
{
    public static IBrush Line => Application.Current!.FindResource("SystemControlForegroundBaseLowBrush") as IBrush ?? Brushes.Gray;

    public static Button Tap(string text, string? name = null)
    {
        var button = new Button { Content = text, Classes = { "tap" }, Focusable = false };
        if (name is not null) Avalonia.Automation.AutomationProperties.SetName(button, name);
        return button;
    }

    /// <summary>위 막대: 왼쪽 단추 · 제목과 아랫줄 · 오른쪽 것들.</summary>
    public static Border TopBar(Control? left, Control title, params Control[] right)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 4, Margin = new Thickness(4, 2), MinHeight = 48 };
        if (left is not null) grid.Children.Add(left);
        Grid.SetColumn(title, 1);
        grid.Children.Add(title);
        var side = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        foreach (var control in right) side.Children.Add(control);
        Grid.SetColumn(side, 2);
        grid.Children.Add(side);
        return new Border { BorderThickness = new Thickness(0, 0, 0, 1), BorderBrush = Line, Child = grid };
    }

    public static StackPanel Title(string title, string? sub = null)
    {
        var panel = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0) };
        panel.Children.Add(new TextBlock { Text = title, FontWeight = FontWeight.Bold, TextTrimming = TextTrimming.CharacterEllipsis });
        if (sub is not null) panel.Children.Add(new TextBlock { Text = sub, Classes = { "small" }, TextTrimming = TextTrimming.CharacterEllipsis });
        return panel;
    }

    /// <summary>아래 메뉴. 고른 것은 굵게, 위에 줄.</summary>
    public static Border TabBar(IReadOnlyList<string> names, int selected, Action<int> pick)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions(string.Join(",", names.Select(_ => "*"))) };
        for (var i = 0; i < names.Count; i++)
        {
            var index = i;
            var on = i == selected;
            var button = new Button
            {
                Content = names[i], Focusable = false, MinHeight = 48, HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center, Background = Brushes.Transparent, CornerRadius = new CornerRadius(0),
                FontSize = 13, FontWeight = on ? FontWeight.Bold : FontWeight.Normal, Opacity = on ? 1 : 0.7,
                BorderThickness = new Thickness(0, 2, 0, 0), BorderBrush = on ? Application.Current!.FindResource("SystemControlForegroundBaseHighBrush") as IBrush : Brushes.Transparent,
            };
            button.Click += (_, _) => pick(index);
            Grid.SetColumn(button, i);
            grid.Children.Add(button);
        }
        return new Border { BorderThickness = new Thickness(0, 1, 0, 0), BorderBrush = Line, Child = grid };
    }

    /// <summary>목록의 눌리는 줄.</summary>
    public static Button Row(params Control[] lines)
    {
        var panel = new StackPanel { Spacing = 4 };
        foreach (var line in lines) panel.Children.Add(line);
        return new Button
        {
            Content = panel, Focusable = false, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(14, 12), Background = Brushes.Transparent, CornerRadius = new CornerRadius(0),
            BorderThickness = new Thickness(0, 0, 0, 1), BorderBrush = Line, MinHeight = 56,
        };
    }

    public static TextBlock Small(string text) => new() { Text = text, Classes = { "small" }, TextWrapping = TextWrapping.Wrap };
    public static TextBlock Bold(string text) => new() { Text = text, FontWeight = FontWeight.Bold, FontSize = 15, TextWrapping = TextWrapping.Wrap };

    /// <summary>
    /// 그림의 작은 보기. 인물의 그림은 길어서 위쪽(얼굴)만 보인다. 읽지 못하면 null — 없이 간다.
    /// 그림을 통째로 읽지 않고 작게 줄여 읽는다.
    /// </summary>
    public static Control? Thumb(string file, bool portrait, double size = 48)
    {
        try
        {
            using var stream = System.IO.File.OpenRead(file);
            if (!portrait)
                return new Image { Source = Avalonia.Media.Imaging.Bitmap.DecodeToHeight(stream, (int)(size * 2)), Width = size * 1.5, Height = size, Stretch = Stretch.UniformToFill };
            var wide = size * 1.5;
            var image = new Image { Source = Avalonia.Media.Imaging.Bitmap.DecodeToWidth(stream, (int)(wide * 2)), Width = wide, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Top };
            return new Border { Width = size, Height = size, ClipToBounds = true, Child = new Panel { Width = wide, Margin = new Thickness(-(wide - size) / 2, 0, 0, 0), Children = { image } } };
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    public static Control Placeholder(string title, string body)
    {
        var panel = new StackPanel { Margin = new Thickness(16), Spacing = 8 };
        panel.Children.Add(Bold(title));
        panel.Children.Add(Small(body));
        return panel;
    }
}
