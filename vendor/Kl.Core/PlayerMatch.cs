namespace Kl.Core;

/// <summary>
/// 프로젝트가 맞춘 플레이어의 판(<c>ked-project.json</c>의 <c>player</c> — "0.1")과 깐 플레이어를 견준 결과(docs/SPEC.md §8.5).
/// 주 · 부 번호만 본다 — 끝 번호는 고치기만 한 판이다. 깐 것이 같거나 더 새것이면 맞다.
/// </summary>
/// <param name="Ok">깐 플레이어로 이 프로젝트를 틀 수 있다.</param>
/// <param name="Line">작업대의 머리에 보일 한 줄.</param>
/// <param name="Brief">프로젝트 목록의 칸에 보일 짧은 꼴 — <c>0.3 — 맞음</c>.</param>
public sealed record PlayerMatch(bool Ok, string Line, string Brief)
{
    /// <summary>작업대의 오른쪽에 붙일 짧은 안내. 자세한 설명은 도움말로 보인다.</summary>
    public string Label { get; init; } = Line;
    public string Compact { get; init; } = Brief;

    public static PlayerMatch Of(string wanted, ToolVersion? installed)
    {
        if (!TryParse(wanted, out int major, out int minor))
        {
            return new PlayerMatch(false, $"프로젝트 파일의 player 칸을 읽지 못했다 — {wanted}", "player 칸을 읽지 못했다");
        }

        if (installed is not { } version)
        {
            return new PlayerMatch(false, $"플레이어가 설치되지 않았습니다. 필요한 버전은 {wanted}입니다.", $"{wanted} — 플레이어가 없다")
            {
                Label = $"플레이어 설치 · {wanted} 필요",
                Compact = $"{wanted} · 미설치",
            };
        }

        return version.Major > major || (version.Major == major && version.Minor >= minor)
            ? new PlayerMatch(true, $"플레이어 {wanted} — 맞음(깐 판 {version})", $"{wanted} — 맞음") { Label = $"플레이어 {version} · 호환" }
            : new PlayerMatch(false, $"플레이어 {wanted} — 새 판이 필요함(깐 판 {version})", $"{wanted} — 새 판이 필요하다") { Label = $"플레이어 {version} · {wanted} 필요", Compact = $"{wanted} · 업데이트" };
    }

    /// <summary>프로젝트 파일에 적는 꼴 — 주 · 부 번호("0.1").</summary>
    public static string Short(ToolVersion version) => $"{version.Major}.{version.Minor}";

    // "0.1" · "0.1.3" — 앞의 두 수만 읽는다.
    private static bool TryParse(string text, out int major, out int minor)
    {
        major = 0;
        minor = 0;
        string[] parts = text.Trim().Split('.');

        return parts.Length is 2 or 3
            && int.TryParse(parts[0], out major) && major >= 0
            && int.TryParse(parts[1], out minor) && minor >= 0;
    }
}
