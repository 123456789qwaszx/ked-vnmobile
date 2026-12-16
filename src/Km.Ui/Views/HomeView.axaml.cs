using Avalonia.Controls;

namespace Km.Ui.Views;

/// <summary>첫 화면. P1의 완료 기준(앱이 열리고 글자 한 줄이 보인다)이 여기서 끝난다.</summary>
public partial class HomeView : UserControl
{
    /// <summary>P3의 화면을 여는 길. 도메인을 들인 쪽이 끼운다. 없으면 단추가 꺼져 있다.</summary>
    public static Func<MainView, Control>? DomainTest { get; set; }

    public HomeView() : this(null) { }

    public HomeView(MainView? main)
    {
        InitializeComponent();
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
        GoP3.IsEnabled = DomainTest is not null;
        GoP3.Click += (_, _) => { if (main is not null && DomainTest is not null) main.Go(DomainTest(main)); };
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
