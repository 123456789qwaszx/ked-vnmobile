using Avalonia.Controls;

namespace Km.Ui.Views;

/// <summary>제작 준비의 시험 화면들로 가는 곳. P1의 완료 기준(앱이 열리고 글자 한 줄이 보인다)이 여기 있었다.</summary>
public partial class HomeView : UserControl
{
    public HomeView() : this(null) { }

    public HomeView(MainView? main)
    {
        InitializeComponent();
        BackToList.Click += (_, _) => main?.Back();
        BackToList.IsVisible = main is not null;
        Info.Text = AppInfo.Summary;
        CopyInfo.Click += async (_, _) => await Clipboards.SetAsync(this, AppInfo.Summary);

        var crash = CrashLog.Read();
        if (!string.IsNullOrWhiteSpace(crash))
        {
            CrashBox.IsVisible = true;
            CrashText.Text = crash;
            CopyCrash.Click += async (_, _) => await Clipboards.SetAsync(this, AppInfo.Summary + "\n\n" + crash);
            ClearCrash.Click += (_, _) => { CrashLog.Clear(); CrashBox.IsVisible = false; };
        }

        GoP2.Click += (_, _) => main?.Go(new HangulTestView(main));
        GoP3.Click += (_, _) => main?.Go(new DomainTestView(main));
        GoP4.Click += (_, _) => main?.Go(new HandoffTestView(main));
    }
}

static class Clipboards
{
    public static async Task SetAsync(Control from, string text)
    {
        var clipboard = TopLevel.GetTopLevel(from)?.Clipboard;
        if (clipboard is null) return;
        try { await Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(clipboard, text); }
        catch (Exception e) { CrashLog.Write("복사 실패", e); }
    }
}
