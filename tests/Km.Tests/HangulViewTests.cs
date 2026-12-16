using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Km.Ui.Hangul;
using Km.Ui.Views;

namespace Km.Tests;

public class HangulViewTests
{
    static (Window window, HangulTestView view) Show()
    {
        TestApp.FreshDataDir();
        var view = new HangulTestView();
        var window = new Window { Width = 360, Height = 800, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, view);
    }

    static T Find<T>(Control root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().First(c => c.Name == name);

    [AvaloniaFact]
    public void 시험_화면에_P1의_한_줄이_보이고_P2로_들어갔다_나온다()
    {
        TestApp.FreshDataDir();
        var main = new MainView();
        var window = new Window { Width = 360, Height = 800, Content = main };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Click(Find<Button>(main, "Tests"));
        var line = Find<TextBlock>(main, "P1Line");
        Assert.Contains("앱이 열렸다", line.Text);
        Assert.True(line.IsEffectivelyVisible);

        Click(Find<Button>(main, "GoP2"));
        Assert.IsType<HangulTestView>(main.Current);
        Assert.True(main.Back());
        Assert.IsType<HomeView>(main.Current);
        Assert.True(main.Back());
        Assert.IsType<ProjectListView>(main.Current);
        Assert.False(main.Back());
    }

    static void Click(Button button)
    {
        button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void Enter를_누르면_아래에_줄이_서고_초점이_넘어간다()
    {
        var (window, view) = Show();
        Assert.Equal(6, view.Boxes.Count);
        var box = view.Boxes[3];
        box.Focus();
        box.CaretIndex = (box.Text ?? "").Length;
        window.KeyTextInput(" 제발.");
        Assert.Equal("잠깐, 내 말 좀 들어 봐. 제발.", view.Session.Data.Lines[3].Text);

        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(7, view.Boxes.Count);
        Assert.True(view.Boxes[4].IsFocused);
        Assert.Equal(1, view.Session.Data.EnterCount);
        Assert.Equal("잠깐, 내 말 좀 들어 봐. 제발.", view.Boxes[3].Text);

        window.KeyTextInput("미안.");
        Assert.Equal("미안.", view.Session.Data.Lines[4].Text);
        Assert.Equal("", view.Session.Data.Lines[4].Speaker);
        Save(window, "p2-rows");
    }

    [AvaloniaFact]
    public void 줄바꿈을_받는_방식에서도_새_줄_하나만_선다()
    {
        var (window, view) = Show();
        var enter = Find<Button>(view, "EnterBtn");
        enter.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        enter.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(EnterMode.Newline, view.Session.Data.Enter);

        var box = view.Boxes[1];
        box.Focus();
        box.CaretIndex = (box.Text ?? "").Length;
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(7, view.Boxes.Count);
        Assert.DoesNotContain("\n", view.Session.Data.Lines[1].Text);
        Assert.True(view.Boxes[2].IsFocused);
        Assert.Equal(1, view.Session.Data.EnterCount);
    }

    [AvaloniaFact]
    public void 띠에서_화자를_바꿔도_초점과_커서가_그대로다()
    {
        var (window, view) = Show();
        var box = view.Boxes[2];
        box.Focus();
        box.CaretIndex = 2;
        Find<Button>(view, "Q2").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("도현", view.Session.Data.Lines[2].Speaker);
        Assert.True(box.IsFocused);
        Assert.Equal(2, box.CaretIndex);
        Assert.Equal("…알아.", box.Text);
        Assert.False(Find<Button>(view, "Q2").Focusable);
        Assert.False(Find<Button>(view, "NextBtn").Focusable);
    }

    [AvaloniaFact]
    public void 글자를_고르면_서식_띠로_바뀐다()
    {
        var (window, view) = Show();
        var box = view.Boxes[1];
        box.Focus();
        box.SelectionStart = 0;
        box.SelectionEnd = 2;
        Dispatcher.UIThread.RunJobs();
        Assert.True(Find<Grid>(view, "FormatBar").IsVisible);
        Assert.False(Find<Grid>(view, "SpeakerBar").IsVisible);
        Save(window, "p2-format");
        box.SelectionEnd = 0;
        Dispatcher.UIThread.RunJobs();
        Assert.False(Find<Grid>(view, "FormatBar").IsVisible);
    }

    [AvaloniaFact]
    public void 화면을_떠났다_다시_열면_글과_초점과_커서가_돌아온다()
    {
        var (window, view) = Show();
        var box = view.Boxes[4];
        box.Focus();
        box.CaretIndex = 3;
        window.KeyTextInput("저기 ");
        view.OnLeave();
        window.Close();

        var again = new HangulTestView();
        var w2 = new Window { Width = 360, Height = 800, Content = again };
        w2.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("유나야 저기 , 버스 온다.".Replace("야 저기 ,", "야저기 ,"), again.Boxes[4].Text);
        Assert.True(again.Boxes[4].IsFocused);
        Assert.Equal(6, again.Boxes[4].CaretIndex);
    }

    [AvaloniaFact]
    public void 폭_320에서도_띠의_단추가_화면_안에_있다()
    {
        TestApp.FreshDataDir();
        var view = new HangulTestView();
        var window = new Window { Width = 320, Height = 640, Content = view };
        window.Show();
        view.Boxes[0].Focus();
        Dispatcher.UIThread.RunJobs();
        foreach (var name in new[] { "Q1", "AllBtn", "NextBtn", "StageBtn", "TasksBtn", "EnterBtn" })
        {
            var button = Find<Button>(view, name);
            var topLeft = button.TranslatePoint(default, window)!.Value;
            Assert.True(topLeft.X >= 0 && topLeft.X + button.Bounds.Width <= 320.5, $"{name}: {topLeft.X} + {button.Bounds.Width}");
        }
        Save(window, "p2-320");
    }

    static void Save(Window window, string name)
    {
        var dir = Environment.GetEnvironmentVariable("KM_SHOTS");
        if (string.IsNullOrEmpty(dir)) return;
        Directory.CreateDirectory(dir);
        using var file = File.Create(Path.Combine(dir, name + ".png"));
        window.CaptureRenderedFrame()?.Save(file, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }
}
