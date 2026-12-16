using St.Authoring.Scripts;

namespace St.Authoring.Playing;

/// <summary>
/// <b>명령줄 <c>st</c>의 자리 적기</b>(docs/PLAN.md §2.12 P-5 · 런타임 docs/PLAN_player.md §5.5) — PC의 한 곳
/// (<c>%LOCALAPPDATA%\Ked\programs\st.txt</c>)에 <c>st</c> 실행 파일의 절대 경로 한 줄을 적는다. ked-story-director가 그것을 읽어
/// 저장한 뒤 합치기(<c>st compose</c>)를 부른다 — 툴마다 PC마다 "Story Tools가 어디인가"를 적지 않는다.
///
///   적는 쪽은 둘이다 — <c>st</c>가 돌 때마다(<see cref="Own"/>), 그리고 화면(St.App)이 켜질 때 곁의 <c>st</c>를(<see cref="Beside"/>).
///   작가의 PC에서는 <c>st</c>를 손으로 돌릴 일이 없어서, 화면을 한 번 켜는 것으로도 자리가 적히게 한다(플레이어의 <c>player.txt</c>와 같다).
///   꼴은 <c>player.txt</c>와 같다 — UTF-8 · BOM 없음 · 한 번에 바꿔 쓴다(<c>st.txt.tmp</c>). 같은 글이면 다시 쓰지 않는다.
/// </summary>
public static class StLocation
{
    /// <summary>자리를 적는 파일 — 프로그램마다 하나(<see cref="PlayerOutside.DefaultProgramsFolder"/> 안).</summary>
    public const string FileName = "st.txt";

    // st 실행 파일의 이름 — Windows의 것이 먼저다.
    private static readonly string[] ExecutableNames = ["st.exe", "st"];

    /// <summary>그 폴더에 놓인 <c>st</c> 실행 파일 — 없으면 null.</summary>
    public static string? Beside(string folder)
    {
        ArgumentNullException.ThrowIfNull(folder);

        return ExecutableNames
            .Select(name => Path.Combine(Path.GetFullPath(folder), name))
            .FirstOrDefault(File.Exists);
    }

    /// <summary>
    /// 지금 도는 <c>st</c>의 실행 파일 — 프로세스가 <c>st</c> 자신이면 그것, <c>dotnet st.dll</c>로 돌았으면(프로세스가 dotnet이다)
    /// 그 dll 곁의 <c>st</c>. 찾지 못하면 null — 그때는 적지 않는다.
    /// </summary>
    /// <param name="processPath">프로세스의 실행 파일(<c>Environment.ProcessPath</c>).</param>
    /// <param name="baseDirectory">프로그램이 놓인 폴더(<c>AppContext.BaseDirectory</c>).</param>
    public static string? Own(string? processPath, string baseDirectory)
    {
        ArgumentNullException.ThrowIfNull(baseDirectory);

        return processPath is not null
            && ExecutableNames.Contains(Path.GetFileName(processPath), StringComparer.OrdinalIgnoreCase)
            && File.Exists(processPath)
                ? Path.GetFullPath(processPath)
                : Beside(baseDirectory);
    }

    /// <summary>그 자리를 적는다 — 적었으면(이미 같은 글이어도) null, 못 적었으면 그 까닭. 던지지 않는다 — 자리를 못 적어도 하던 일은 한다.</summary>
    public static string? Write(string programsFolder, string executable)
    {
        ArgumentNullException.ThrowIfNull(programsFolder);
        ArgumentNullException.ThrowIfNull(executable);

        string file = Path.Combine(programsFolder, FileName);
        string text = Path.GetFullPath(executable) + "\n";

        try
        {
            if (File.Exists(file) && File.ReadAllText(file) == text)
            {
                return null;
            }

            Directory.CreateDirectory(programsFolder);
            AtomicFile.WriteAllText(file, text);
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return $"st의 자리를 적지 못했다 — {file}: {exception.Message}";
        }
    }
}
