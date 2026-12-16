using System.Diagnostics;

namespace St.Authoring.Playing;

/// <summary>
/// 진짜 바깥(런타임 docs/PLAN_player.md §5.5) — 잠금 파일을 쓰기로 열어 보고, PC의 한 곳에 적힌 자리를 읽고, 프로세스를 켠다.
/// </summary>
public sealed class PlayerOutside : IPlayerOutside
{
    /// <summary>플레이어가 켜질 때마다 제 실행 파일의 절대 경로 한 줄을 적는 파일.</summary>
    public const string LocationFileName = "player.txt";

    private readonly string _programsFolder;

    public PlayerOutside() : this(DefaultProgramsFolder())
    {
    }

    /// <param name="programsFolder">자리를 적어 두는 폴더 — 테스트가 지어낸 폴더를 준다.</param>
    public PlayerOutside(string programsFolder)
    {
        ArgumentNullException.ThrowIfNull(programsFolder);
        _programsFolder = programsFolder;
    }

    /// <summary>프로그램마다 제 자리를 적는 곳 — <c>%LOCALAPPDATA%\Ked\programs</c>.</summary>
    public static string DefaultProgramsFolder()
        => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Ked", "programs");

    /// <summary>
    /// 있는 잠금 파일을 쓰기로 열어 보고 곧바로 닫는다 — 열리지 않으면 켜져 있는 것이고, 열리거나 파일이 없으면 꺼진 것이다.
    /// 파일이 남아 있는 것만으로는 켜져 있는 것이 아니다. 파일을 만들지 않고, 쥐고 있지도 않는다.
    /// </summary>
    public bool IsRunning(string project)
    {
        ArgumentNullException.ThrowIfNull(project);
        string path = Path.Combine(project, PlayerLink.LockFileName);

        if (!File.Exists(path))
        {
            return false;
        }

        try
        {
            using FileStream probe = new(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
            return false;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    /// <summary>적힌 자리 — 앞뒤 공백을 걷는다. 파일이 없거나 그 자리에 실행 파일이 없으면 찾지 못한 것이다.</summary>
    public string? FindPlayer(out string why)
    {
        string file = Path.Combine(_programsFolder, LocationFileName);
        string written;

        try
        {
            if (!File.Exists(file))
            {
                why = $"{file}이 없다";
                return null;
            }

            written = File.ReadAllText(file).Trim();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            why = $"{file}을 읽지 못했다 — {exception.Message}";
            return null;
        }

        if (written.Length == 0)
        {
            why = $"{file}이 비어 있다";
            return null;
        }

        if (!File.Exists(written))
        {
            why = $"적힌 자리에 실행 파일이 없다 — {written}";
            return null;
        }

        why = string.Empty;
        return written;
    }

    public IStartedPlayer Start(string executable, IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(executable);
        ArgumentNullException.ThrowIfNull(arguments);

        ProcessStartInfo info = new(executable)
        {
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(executable) ?? string.Empty,
        };

        // 인자는 하나씩 넘긴다 — 빈칸이 든 경로를 따옴표로 싸는 일은 운영체제에 맞게 해 준다.
        foreach (string argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        Process process = Process.Start(info) ?? throw new InvalidOperationException("프로세스가 시작되지 않았다");
        return new Started(process);
    }

    private sealed class Started(Process process) : IStartedPlayer
    {
        public bool HasExited
        {
            get
            {
                try
                {
                    return process.HasExited;
                }
                catch (InvalidOperationException)
                {
                    return true;
                }
            }
        }
    }
}
