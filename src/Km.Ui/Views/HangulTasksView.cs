using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Km.Ui.Hangul;

namespace Km.Ui.Views;

/// <summary>P2의 과제와 결과. 해 본 것을 적고 「결과 복사」로 채팅에 붙일 글을 만든다.</summary>
public sealed class HangulTasksView : UserControl
{
    public HangulTasksView(MainView? main, HangulSession session)
    {
        var list = new StackPanel { Margin = new Thickness(14), Spacing = 14 };
        var back = new Button { Content = "← 시험으로", Classes = { "tap" } };
        back.Click += (_, _) => { session.Save(); main?.Back(); };
        list.Children.Add(back);
        list.Children.Add(new TextBlock { Text = "P2 과제", FontSize = 20, FontWeight = FontWeight.Bold });
        list.Children.Add(new TextBlock { Text = "해 본 것만 고른다. 본 것을 한 줄 적으면 더 좋다.", Classes = { "small" }, TextWrapping = TextWrapping.Wrap });

        foreach (var def in HangulSession.TaskDefs)
        {
            var result = session.Task(def.Id);
            var block = new StackPanel { Spacing = 6 };
            block.Children.Add(new TextBlock { Text = def.Title, FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap });
            block.Children.Add(new TextBlock { Text = def.How, Classes = { "small" }, TextWrapping = TextWrapping.Wrap });
            var choices = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            foreach (var (value, label) in new[] { ("ok", "됨"), ("bad", "안 됨"), ("", "안 해 봄") })
            {
                var radio = new RadioButton { Content = label, GroupName = "task-" + def.Id, IsChecked = result.Result == value, MinHeight = 44 };
                radio.IsCheckedChanged += (_, _) => { if (radio.IsChecked == true) { result.Result = value; session.Save(); } };
                choices.Children.Add(radio);
            }
            block.Children.Add(choices);
            var note = new TextBox { Text = result.Note, PlaceholderText = "본 것", TextWrapping = TextWrapping.Wrap, AcceptsReturn = true };
            note.TextChanged += (_, _) => result.Note = note.Text ?? "";
            note.LostFocus += (_, _) => session.Save();
            block.Children.Add(note);
            list.Children.Add(block);
        }

        var report = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, FontSize = 12, MaxHeight = 260, IsVisible = false };
        var copied = new TextBlock { Classes = { "small" }, TextWrapping = TextWrapping.Wrap };
        var copy = new Button { Content = "결과 복사", Classes = { "tap" }, HorizontalAlignment = HorizontalAlignment.Stretch };
        copy.Click += async (_, _) =>
        {
            session.Save();
            report.Text = session.Report();
            report.IsVisible = true;
            await Clipboards.SetAsync(this, report.Text);
            copied.Text = "복사했다. 채팅에 붙여 넣는다. 복사가 안 됐으면 아래 글을 직접 골라 복사한다.";
        };
        var reset = new Button { Content = "글과 기록을 처음으로", Classes = { "tap" } };
        reset.Click += (_, _) =>
        {
            session.Reset();
            copied.Text = "처음으로 돌렸다. 시험 화면을 다시 열면 처음의 글이 보인다.";
            main?.Back();
            main?.Back();
        };
        list.Children.Add(copy);
        list.Children.Add(copied);
        list.Children.Add(report);
        list.Children.Add(reset);

        Content = new InputPaneAwareDecorator { Behavior = InputPaneAwareBehavior.Resize, Child = new ScrollViewer { Content = list } };
    }
}
