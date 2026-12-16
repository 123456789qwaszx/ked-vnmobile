using Avalonia;
using Avalonia.Headless;
using Km.Tests;
using Km.Ui;

[assembly: AvaloniaTestApplication(typeof(TestApp))]
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Km.Tests;

public static class TestApp
{
    // 그림까지 그려 보려고 Skia로 그린다. 화면은 뜨지 않는다.
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });

    /// <summary>시험마다 빈 저장 자리를 쓴다.</summary>
    public static string FreshDataDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "km-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        AppInfo.DataDirOverride = dir;
        Km.Ui.Work.AppState.Reset();
        return dir;
    }
}
