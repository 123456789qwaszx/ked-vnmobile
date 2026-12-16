using Android.App;
using Android.OS;
using Android.Runtime;
using Avalonia;
using Avalonia.Android;
using Km.Ui;

namespace Km.Android;

[Application]
public class Application : AvaloniaAndroidApplication<App>
{
    protected Application(nint javaReference, JniHandleOwnership transfer) : base(javaReference, transfer)
    {
    }

    public override void OnCreate()
    {
        AppInfo.Device = $"{Build.Manufacturer} {Build.Model} · Android {Build.VERSION.Release} (API {(int)Build.VERSION.SdkInt})";
        // Java 쪽에서 난 예외도 다음에 열 때 첫 화면에 보이게 적어 둔다.
        AndroidEnvironment.UnhandledExceptionRaiser += (_, e) => CrashLog.Write("Android에서 처리되지 않은 예외", e.Exception);
        base.OnCreate();
    }

    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder) => base.CustomizeAppBuilder(builder).LogToTrace();
}
