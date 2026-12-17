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
        AppInfo.Device = $"{Build.Manufacturer} {Build.Model} · Android {Build.VERSION.Release} (API {(int)Build.VERSION.SdkInt}) · 키보드 {Keyboard()}";
        // 로그인 표는 기기의 백업에 실리지 않는 자리에 둔다 (DECISIONS D25).
        AppInfo.NoBackupDir = NoBackupFilesDir?.AbsolutePath;
        // Java 쪽에서 난 예외도 다음에 열 때 첫 화면에 보이게 적어 둔다.
        AndroidEnvironment.UnhandledExceptionRaiser += (_, e) => CrashLog.Write("Android에서 처리되지 않은 예외", e.Exception);
        base.OnCreate();
    }

    /// <summary>지금 쓰는 화면 키보드의 이름. 한글 입력의 결과는 키보드마다 다를 수 있어 같이 적는다.</summary>
    string Keyboard()
    {
        try
        {
            var id = global::Android.Provider.Settings.Secure.GetString(ContentResolver, global::Android.Provider.Settings.Secure.DefaultInputMethod);
            return string.IsNullOrEmpty(id) ? "?" : id.Split('/')[0];
        }
        catch
        {
            return "?";
        }
    }

    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder) => base.CustomizeAppBuilder(builder).LogToTrace();
}
