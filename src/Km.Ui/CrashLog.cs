namespace Km.Ui;

/// <summary>
/// 앱이 멈추면 까닭을 파일에 적어 두고 다음에 열 때 첫 화면에 보인다.
/// 폰에서 난 일을 Claude가 볼 길이 소유자가 복사해 보내는 글뿐이라서 둔다.
/// </summary>
public static class CrashLog
{
    static bool _hooked;
    static string File => Path.Combine(AppInfo.DataDir, "crash.txt");

    public static void Hook()
    {
        if (_hooked) return;
        _hooked = true;
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Write("처리되지 않은 예외", e.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, e) => Write("지켜보지 않은 작업의 예외", e.Exception);
    }

    public static void Write(string where, object? error)
    {
        try
        {
            System.IO.File.AppendAllText(File, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {where}\n{error}\n\n");
        }
        catch
        {
            // 적지 못해도 앱을 더 망가뜨리지 않는다.
        }
    }

    /// <summary>지난번에 적힌 것. 없으면 null.</summary>
    public static string? Read()
    {
        try { return System.IO.File.Exists(File) ? System.IO.File.ReadAllText(File) : null; }
        catch { return null; }
    }

    public static void Clear()
    {
        try { System.IO.File.Delete(File); } catch { }
    }
}
