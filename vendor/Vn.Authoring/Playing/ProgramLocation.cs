using Vn.Authoring.Strings;

namespace Vn.Authoring.Playing;

/// <summary>
/// <b>프로그램의 자리</b>(런타임 docs/PLAN_player.md §5.5) — 플레이어와 Story Tools의 명령줄은 켜질 때마다 제 실행 파일의 절대 경로
/// 한 줄을 PC의 한 곳(<c>%LOCALAPPDATA%\Ked\programs</c>)에 적는다. 프로그램마다 파일 하나다 — <c>player.txt</c> · <c>st.txt</c>.
/// 이 툴은 읽기만 한다 — 툴마다 PC마다 "어디 깔렸는가"를 적지 않는다.
/// </summary>
public static class ProgramLocation
{
    /// <summary>
    /// 시험이 돌려세우는 자리 — 화면의 시험은 창을 띄우면 진짜 바깥(<see cref="PlayerOutside"/> · <c>StOutside</c>)이 서는데, 그것이 이 PC의
    /// 진짜 자리를 읽어 진짜 플레이어 · 진짜 <c>st</c>를 켜면 안 된다(<c>TestProcessIsolation</c>).
    /// </summary>
    internal static string? FolderOverride { get; set; }

    /// <summary>프로그램마다 제 자리를 적는 곳 — <c>%LOCALAPPDATA%\Ked\programs</c>.</summary>
    public static string DefaultFolder() => FolderOverride ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Ked", "programs");

    /// <summary>
    /// 적힌 자리 — 앞뒤 공백을 걷는다. 파일이 없거나 · 비었거나 · 그 자리에 실행 파일이 없으면 찾지 못한 것이다(null — <paramref name="why"/>에 까닭).
    /// </summary>
    public static string? Find(string programsFolder, string fileName, out string why)
    {
        ArgumentNullException.ThrowIfNull(programsFolder);
        ArgumentNullException.ThrowIfNull(fileName);

        string file = Path.Combine(programsFolder, fileName);
        string written;

        try
        {
            if (!File.Exists(file))
            {
                why = string.Format(Msg.Play_NoLocationFile, file);
                return null;
            }

            written = File.ReadAllText(file).Trim();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            why = string.Format(Msg.Play_CouldNotReadLocation, file, exception.Message);
            return null;
        }

        if (written.Length == 0)
        {
            why = string.Format(Msg.Play_EmptyLocation, file);
            return null;
        }

        if (!File.Exists(written))
        {
            why = string.Format(Msg.Play_NoExecutable, written);
            return null;
        }

        why = string.Empty;
        return written;
    }
}
