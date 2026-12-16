using System.Diagnostics;
using System.Text;
using Vn.Authoring.Playing;
using Vn.Authoring.Strings;

namespace Vn.Authoring.Composing;

/// <summary>
/// 진짜 바깥 — PC의 한 곳에 적힌 <c>st</c>의 자리(<c>st.txt</c> — 런타임 docs/PLAN_player.md §5.5)를 읽고, 창 없이 돌려 두 출력을 받는다.
/// </summary>
public sealed class StOutside : IStOutside
{
    /// <summary>Story Tools가 켜질 때마다 명령줄 <c>st</c>의 절대 경로 한 줄을 적는 파일.</summary>
    public const string LocationFileName = "st.txt";

    private readonly string _programsFolder;

    public StOutside() : this(ProgramLocation.DefaultFolder())
    {
    }

    /// <param name="programsFolder">자리를 적어 두는 폴더 — 시험이 지어낸 폴더를 준다.</param>
    public StOutside(string programsFolder)
    {
        ArgumentNullException.ThrowIfNull(programsFolder);
        _programsFolder = programsFolder;
    }

    public string? FindSt(out string why) => ProgramLocation.Find(_programsFolder, LocationFileName, out why);

    public StRun Run(string executable, IReadOnlyList<string> arguments, TimeSpan limit)
    {
        ArgumentNullException.ThrowIfNull(executable);
        ArgumentNullException.ThrowIfNull(arguments);

        // 두 출력은 UTF-8로 받는다 — 인자에 --utf8을 주어 st가 그렇게 내게 한다(주지 않으면 콘솔의 코드 페이지라 한글이 깨진다).
        ProcessStartInfo info = new(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = Path.GetDirectoryName(executable) ?? string.Empty
        };

        // 인자는 하나씩 넘긴다 — 빈칸이 든 경로를 따옴표로 싸는 일은 운영체제에 맞게 해 준다.
        foreach (string argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(info) ?? throw new InvalidOperationException(Msg.Play_ProcessDidNotStart);

        // 두 출력을 함께 읽는다 — 하나만 기다리면 다른 쪽의 관이 차서 서로 멈춘다.
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();

        if (!process.WaitForExit(limit))
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // 그 사이에 끝났다 — 끊을 것이 없다.
            }

            return new StRun(-1, string.Empty, string.Empty, TimedOut: true);
        }

        process.WaitForExit();   // 출력의 끝까지
        return new StRun(process.ExitCode, output.GetAwaiter().GetResult(), error.GetAwaiter().GetResult());
    }
}
