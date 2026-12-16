using System.Diagnostics;
using System.Text;

namespace Sa.Core;

/// <summary>
/// <b>진짜 <c>st</c>에게 묻는다</b> — PC의 자리 파일(<c>%LOCALAPPDATA%\Ked\programs\st.txt</c> — 런처와 Story Tools가 적는다)로
/// <c>st.exe</c>를 찾아 <c>st assets &lt;프로젝트&gt; --json --utf8</c>로 부르고 기다린다(<see cref="TimeLimit"/>).
/// 출력을 읽는 일은 <see cref="StAssetsOutput"/>이 한다 — 여기는 찾고 · 켜고 · 기다리는 얇은 껍데기다.
///
/// 자리 파일을 읽기만 한다 — 쓰지 않는다. 시험은 이것을 쓰지 않고 가짜(<see cref="IScriptQuery"/>)를 준다.
/// </summary>
public sealed class StScriptQuery : IScriptQuery
{
    /// <summary>자리 파일의 이름 — 프로그램마다 하나(<see cref="DefaultProgramsFolder"/> 안).</summary>
    public const string LocationFileName = "st.txt";

    /// <summary>이보다 오래 걸리면 끊고 까닭을 답한다.</summary>
    public static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(20);

    private readonly string _programsFolder;

    public StScriptQuery()
        : this(DefaultProgramsFolder())
    {
    }

    /// <param name="programsFolder">자리 파일이 든 폴더.</param>
    public StScriptQuery(string programsFolder) => _programsFolder = programsFolder;

    /// <summary>PC의 자리 파일들이 든 곳 — <c>%LOCALAPPDATA%\Ked\programs</c>(플레이어의 <c>player.txt</c>와 같은 곳).</summary>
    public static string DefaultProgramsFolder()
        => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Ked", "programs");

    /// <summary>적힌 <c>st</c>의 자리 — 앞뒤 공백을 걷는다. 파일이 없거나 그 자리에 실행 파일이 없으면 <c>null</c>과 까닭. 던지지 않는다.</summary>
    public string? FindSt(out string why)
    {
        string file = Path.Combine(_programsFolder, LocationFileName);
        string written;

        try
        {
            if (!File.Exists(file))
            {
                why = $"st의 자리가 없다({file}이 없다) — 런처에서 Story Tools를 받는다";
                return null;
            }

            written = File.ReadAllText(file).Trim();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            why = $"st의 자리를 읽지 못했다 — {file}: {exception.Message}";
            return null;
        }

        if (written.Length == 0)
        {
            why = $"st의 자리가 없다({file}이 비어 있다) — 런처에서 Story Tools를 받는다";
            return null;
        }

        if (!File.Exists(written))
        {
            why = $"st의 자리에 실행 파일이 없다({written}) — 런처에서 Story Tools를 다시 받는다";
            return null;
        }

        why = string.Empty;
        return written;
    }

    public ScriptMatch Ask(string project)
    {
        if (FindSt(out string why) is not { } st)
        {
            return ScriptMatch.Failed(why);
        }

        ProcessStartInfo info = new(st)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = Path.GetDirectoryName(st) ?? string.Empty,
        };

        // 인자는 하나씩 넘긴다 — 빈칸이 든 경로를 따옴표로 싸는 일은 운영체제에 맞게 해 준다.
        foreach (string argument in new[] { "assets", project, "--json", "--utf8" })
        {
            info.ArgumentList.Add(argument);
        }

        try
        {
            using Process process = Process.Start(info) ?? throw new InvalidOperationException("프로세스가 시작되지 않았다");
            Task<string> stdout = process.StandardOutput.ReadToEndAsync();
            Task<string> stderr = process.StandardError.ReadToEndAsync();

            if (!process.WaitForExit(TimeLimit))
            {
                Stop(process);
                return ScriptMatch.Failed($"st가 {TimeLimit.TotalSeconds:0}초 안에 답하지 않았다 — 끊었다");
            }

            process.WaitForExit();   // 출력을 다 받을 때까지
            return StAssetsOutput.Read(process.ExitCode, stdout.GetAwaiter().GetResult(), stderr.GetAwaiter().GetResult());
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception or IOException)
        {
            return ScriptMatch.Failed($"st를 켜지 못했다 — {exception.Message}");
        }
    }

    private static void Stop(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // 그 사이에 끝났다.
        }
    }
}
