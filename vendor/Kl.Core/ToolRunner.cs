using System.Diagnostics;

namespace Kl.Core;

/// <summary>런처가 연 프로세스 — 아직 도는지 묻는다(「재생」이 방금 켠 플레이어가 켜지는 중인지 안다).</summary>
public interface IStartedProcess
{
    bool HasExited { get; }
}

/// <summary>여는 일의 결과 — 열었으면 <paramref name="Process"/>, 못 열었으면 <paramref name="Problem"/>에 까닭.</summary>
public sealed record StartResult(IStartedProcess? Process, string? Problem)
{
    public bool Ok => Problem is null;
}

/// <summary>프로세스를 여는 바깥 — 시험은 가짜를 꽂는다.</summary>
public interface IProcessStarter
{
    /// <summary>실행 파일을 인자와 함께 연다. 끝나기를 기다리지 않는다.</summary>
    StartResult Start(string fileName, string workingDirectory, IReadOnlyList<string> arguments);

    /// <summary>주소를 브라우저로 연다. 열지 못하면 까닭을 돌려준다.</summary>
    string? Open(string url);
}

public sealed class SystemProcessStarter : IProcessStarter
{
    public StartResult Start(string fileName, string workingDirectory, IReadOnlyList<string> arguments)
    {
        ProcessStartInfo info = new(fileName) { WorkingDirectory = workingDirectory, UseShellExecute = false };

        // 인자는 하나씩 넘긴다 — 빈칸이 든 경로를 따옴표로 싸는 일은 운영체제에 맞게 해 준다.
        foreach (string argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        try
        {
            return Process.Start(info) is { } process
                ? new StartResult(new Started(process), null)
                : new StartResult(null, "프로세스가 시작되지 않았다");
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            return new StartResult(null, exception.Message);
        }
    }

    public string? Open(string url)
    {
        try
        {
            using Process? process = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            return null;
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            return exception.Message;
        }
    }

    private sealed class Started(Process process) : IStartedProcess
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

public sealed record RunResult(bool Ok, string? Reason = null);

/// <summary>
/// 깔린 판을 연다(docs/SPEC.md §6) — 작업 폴더는 그 판의 폴더. 카드의 「실행」은 인자 없이, 프로젝트의 단추는 열 것의 경로 하나를 넘긴다(§8.4).
/// 끝나기를 기다리지 않는다.
/// </summary>
public sealed class ToolRunner(IProcessStarter starter)
{
    /// <summary>그 판의 여는 파일 — 이 PC용 꾸러미가 아니거나 파일이 사라졌으면 <paramref name="problem"/>에 까닭.</summary>
    public static string? Executable(InstalledVersion installed, out string? problem)
    {
        if (!installed.Manifest.Packages.TryGetValue(ToolInstaller.Platform, out ReleasePackage? package))
        {
            problem = "이 PC용 꾸러미가 아니다";
            return null;
        }

        string path = Path.Combine(installed.Directory, package.Run);

        if (!File.Exists(path))
        {
            problem = $"이 판이 망가졌다 — {package.Run}이 없다. 판을 지우고 다시 받는다";
            return null;
        }

        problem = null;
        return path;
    }

    public RunResult Run(InstalledVersion installed, params string[] arguments)
    {
        if (Executable(installed, out string? broken) is not { } executable)
        {
            return new RunResult(false, broken);
        }

        return starter.Start(executable, installed.Directory, arguments) is { Problem: { } problem }
            ? new RunResult(false, $"열지 못했다 — {problem}")
            : new RunResult(true);
    }
}
