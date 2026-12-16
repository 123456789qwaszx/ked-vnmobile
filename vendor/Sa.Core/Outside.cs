using System.Diagnostics;

namespace Sa.Core;

/// <summary>
/// 툴 밖으로 가는 길 — 점검 줄의 「폴더에서 보기」와 「Story Tools에서 열기」(docs/PLAN.md §4.2), 인물 탭의 「플레이어에 세워 보기」(M2b), 재료를 휴지통으로(N2). 진짜는 <see cref="DesktopOutside"/>,
/// 시험은 가짜를 준다(프로세스를 켜지 않는다). 던지지 않는다 — 못 했으면 까닭을 돌려주고, 화면은 알림 줄에 적는다.
/// </summary>
public interface IOutside
{
    /// <summary>탐색기에서 연다. 했으면 <c>null</c>, 못 했으면 까닭.</summary>
    string? Reveal(FolderSpot spot);

    /// <summary>Story Tools를 켜고 경로 하나(이야기 폴더)를 넘긴다. 했으면 <c>null</c>, 못 했으면 까닭.</summary>
    string? OpenStoryTools(string path, string? line = null);

    /// <summary>플레이어의 실행 파일 — PC의 자리 파일(<c>player.txt</c>)을 읽기만 한다. 없으면 <c>null</c>과 까닭.</summary>
    string? FindPlayer(out string why);

    /// <summary>플레이어를 켠다 — 인자는 하나씩 넘긴다(<see cref="PlayerLink"/>가 정한다). 했으면 <c>null</c>, 못 했으면 까닭.</summary>
    string? StartPlayer(string player, IReadOnlyList<string> arguments);

    /// <summary>
    /// 파일이나 폴더를 휴지통으로 보낸다(N2 — 재료 빼기 · 바꿔 넣기). <b>지우지 않는다</b> — 휴지통에 보낼 수 없으면 그대로 두고 까닭을 돌려준다.
    /// 했으면 <c>null</c>.
    /// </summary>
    string? Trash(string path);
}

/// <summary>
/// 진짜 바깥 — 탐색기(Windows는 <c>explorer.exe /select,</c>)와 Story Tools(<c>st</c> 곁의 <c>St.App.exe</c> — 릴리스의 묶음이 한 폴더에 둔다) · 플레이어.
/// Story Tools의 자리는 <c>st</c>와 같이 자리 파일(<c>st.txt</c>)로, 플레이어의 자리는 <c>player.txt</c>로 찾는다 — 둘 다 같은 폴더(<see cref="StScriptQuery.DefaultProgramsFolder"/>)에 있고 읽기만 한다.
/// </summary>
public sealed class DesktopOutside(StScriptQuery st) : IOutside
{
    // Story Tools의 화면 실행 파일 — Windows의 것이 먼저다(st와 한 폴더).
    private static readonly string[] StoryToolsNames = ["St.App.exe", "St.App"];

    public string? Reveal(FolderSpot spot)
    {
        string path = spot.Path;

        // 열 폴더가 아직 없으면(재료를 넣을 자리) 있는 위 폴더를 연다.
        if (!spot.Select)
        {
            while (!Directory.Exists(path) && Path.GetDirectoryName(path) is { } parent)
            {
                path = parent;
            }
        }
        else if (!File.Exists(path) && !Directory.Exists(path))
        {
            return $"없는 파일이다 — {path}";
        }

        try
        {
            ProcessStartInfo info = OperatingSystem.IsWindows()
                ? new("explorer.exe", spot.Select ? $"/select,\"{path}\"" : $"\"{path}\"")
                : OperatingSystem.IsMacOS()
                    ? new("open", spot.Select ? $"-R \"{path}\"" : $"\"{path}\"")
                    : new("xdg-open", $"\"{(spot.Select ? Path.GetDirectoryName(path) ?? path : path)}\"");

            info.UseShellExecute = false;
            using Process? process = Process.Start(info);
            return process is null ? "탐색기를 열지 못했다" : null;
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception or IOException)
        {
            return $"탐색기를 열지 못했다 — {exception.Message}";
        }
    }

    public string? OpenStoryTools(string path, string? line = null)
    {
        if (st.FindSt(out string why) is not { } executable)
        {
            return $"Story Tools를 찾지 못했다 — {why}";
        }

        string folder = Path.GetDirectoryName(executable) ?? string.Empty;

        if (StoryToolsNames.Select(name => Path.Combine(folder, name)).FirstOrDefault(File.Exists) is not { } app)
        {
            return $"Story Tools를 찾지 못했다 — st 곁에 {StoryToolsNames[0]}이 없다({folder})";
        }

        try
        {
            ProcessStartInfo info = new(app) { UseShellExecute = false, WorkingDirectory = folder };
            info.ArgumentList.Add(path);
            if (!string.IsNullOrEmpty(line))
            {
                info.ArgumentList.Add("--line");
                info.ArgumentList.Add(line);
            }
            using Process? process = Process.Start(info);
            return process is null ? "Story Tools를 켜지 못했다" : null;
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception or IOException)
        {
            return $"Story Tools를 켜지 못했다 — {exception.Message}";
        }
    }

    public string? FindPlayer(out string why)
    {
        string file = Path.Combine(StScriptQuery.DefaultProgramsFolder(), PlayerLink.LocationFileName);

        try
        {
            string written = File.Exists(file) ? File.ReadAllText(file).Trim() : string.Empty;

            if (written.Length == 0)
            {
                why = $"플레이어의 자리가 없다({file}) — 런처에서 Player를 받거나 플레이어를 한 번 켠다";
                return null;
            }

            if (!File.Exists(written))
            {
                why = $"플레이어의 자리에 실행 파일이 없다({written}) — 런처에서 Player를 다시 받는다";
                return null;
            }

            why = string.Empty;
            return written;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            why = $"플레이어의 자리를 읽지 못했다 — {file}: {exception.Message}";
            return null;
        }
    }

    public string? StartPlayer(string player, IReadOnlyList<string> arguments)
    {
        try
        {
            ProcessStartInfo info = new(player) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(player) ?? string.Empty };

            // 인자는 하나씩 넘긴다 — 빈칸이 든 경로를 따옴표로 싸는 일은 운영체제에 맞게 해 준다.
            foreach (string argument in arguments)
            {
                info.ArgumentList.Add(argument);
            }

            using Process? process = Process.Start(info);
            return process is null ? "플레이어를 켜지 못했다" : null;
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception or IOException)
        {
            return $"플레이어를 켜지 못했다 — {exception.Message}";
        }
    }

    // Windows의 휴지통 — .NET에 든 Microsoft.VisualBasic의 파일 일(패키지가 아니다). 다른 운영체제에는 휴지통의 약속이 없어 지우지 않고 까닭을 돌려준다.
    public string? Trash(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            return "휴지통은 Windows에서만 쓴다 — 지우지 않았다";
        }

        try
        {
            if (Directory.Exists(path))
            {
                Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
            }
            else if (File.Exists(path))
            {
                Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
            }
            else
            {
                return $"없는 파일이다 — {path}";
            }

            return File.Exists(path) || Directory.Exists(path) ? $"휴지통으로 보내지 못했다 — 그대로 있다({path})" : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or OperationCanceledException or System.Security.SecurityException or NotSupportedException or PlatformNotSupportedException)
        {
            return $"휴지통으로 보내지 못했다 — {exception.Message}";
        }
    }
}
