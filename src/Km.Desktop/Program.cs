using Avalonia;
using Km.Ui;

namespace Km.Desktop;

static class Program
{
    // Avalonia가 준비되기 전에는 Avalonia의 것을 쓰지 않는다.
    [STAThread]
    public static void Main(string[] args) => BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace();
}
