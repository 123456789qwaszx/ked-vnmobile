using System.Reflection;
using System.Runtime.InteropServices;
using Avalonia;

namespace Km.Ui;

/// <summary>이 설치 파일이 어느 판이고 어느 기기에서 도는지. 소유자가 결과를 적어 보낼 때 같이 붙는다.</summary>
public static class AppInfo
{
    /// <summary>껍데기가 채운다. Android에서는 기기 이름과 Android 판이다.</summary>
    public static string Device { get; set; } = "PC 창";

    public static string Version { get; } =
        typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "?";

    public static string Avalonia { get; } =
        (typeof(Application).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "?").Split('+')[0];

    public static string Runtime => RuntimeInformation.FrameworkDescription;

    public static string Summary =>
        $"판: {Version}\n기기: {Device}\n.NET: {Runtime}\nAvalonia: {Avalonia}";

    /// <summary>시험이 제 자리를 쓰게 할 때만 채운다.</summary>
    public static string? DataDirOverride { get; set; }

    /// <summary>
    /// 기기의 백업과 기기 사이 옮기기에 실리지 않는 자리. 껍데기가 채운다(Android의 「백업하지 않는 파일」 폴더). 채우지 않으면 저장 자리를 쓴다.
    /// </summary>
    public static string? NoBackupDir { get; set; }

    /// <summary>비밀(로그인 표)을 두는 자리. 다른 앱이 읽지 못하고 백업에도 실리지 않는다.</summary>
    public static string SecretDir
    {
        get
        {
            if (NoBackupDir is not { } root) return DataDir;
            var dir = Path.Combine(root, "KedMobile");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    /// <summary>앱만 보는 저장 자리. Android에서는 앱의 파일 폴더다.</summary>
    public static string DataDir
    {
        get
        {
            var dir = DataDirOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KedMobile");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }
}
