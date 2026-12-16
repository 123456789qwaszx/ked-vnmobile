namespace Kl.Core;

/// <summary>
/// 프로젝트 목록의 한 줄(docs/SPEC.md §8.4) — 화면은 이것을 그리기만 한다. 기억하는 프로젝트마다 하나, 마지막에 연 차례.
/// </summary>
/// <param name="Folder">기억하는 프로젝트 폴더.</param>
/// <param name="Name">프로젝트 파일의 <c>name</c> — 못 읽었으면 폴더 이름.</param>
/// <param name="Problem">못 읽은 까닭(폴더가 없다 · 프로젝트가 아니다 · 깨졌다) — 읽었으면 <c>null</c>.</param>
/// <param name="Player">프로젝트가 맞춘 플레이어의 판과 깐 판을 견준 것 — <c>player</c> 칸이 없거나 못 읽었으면 <c>null</c>.</param>
/// <param name="Opened">마지막으로 연 때 — 모르면(옛 런처가 기억한 것) <c>null</c>.</param>
/// <param name="IsSample">런처의 견본(<c>samples\sample-project</c>)이다.</param>
/// <param name="NewerSample">견본이고, 깐 플레이어에 더 새 견본이 있으면 그 판 — 「견본 새로 받기」가 선다.</param>
public sealed record ProjectRow(
    string Folder,
    string Name,
    string? Problem,
    PlayerMatch? Player,
    DateTimeOffset? Opened,
    bool IsSample,
    ToolVersion? NewerSample)
{
    public bool IsPinned { get; init; }
    public string? Story { get; init; }
    public bool StoryMissing { get; init; }
    public DateTimeOffset? LastUsed { get; init; }

    /// <summary>읽을 수 있는 프로젝트다 — 누르면 작업대로 간다.</summary>
    public bool CanOpen => Problem is null;

    /// <summary>"폴더가 없다"의 까닭 — 그 줄에는 「다시 찾기…」가 선다.</summary>
    public const string MissingProblem = "폴더가 없다";

    /// <summary>폴더가 사라졌다 — 「다시 찾기…」로 옮긴 자리를 고른다.</summary>
    public bool IsMissing => Problem == MissingProblem;

    /// <summary>찾기 칸의 글이 이름이나 자리에 드는가 — 대소문자를 가리지 않는다. 빈 글이면 늘 든다.</summary>
    public bool Matches(string? query)
        => string.IsNullOrWhiteSpace(query)
            || Name.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase)
            || Folder.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase)
            || Story?.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>마지막으로 연 때를 사람의 말로 — 오늘 21:40 · 어제 · 12월 9일 · 2025년 12월 9일 · 모르면 —.</summary>
    public static string When(DateTimeOffset? opened, DateTimeOffset now)
    {
        if (opened is not { } value)
        {
            return "—";
        }

        DateTime day = value.ToOffset(now.Offset).Date;
        DateTime today = now.Date;

        return day == today ? $"오늘 {value.ToOffset(now.Offset):HH:mm}"
            : day == today.AddDays(-1) ? "어제"
            : day.Year == today.Year ? $"{day.Month}월 {day.Day}일"
            : $"{day.Year}년 {day.Month}월 {day.Day}일";
    }

    /// <summary>
    /// 경로의 가운데를 줄인다 — 앞(드라이브)과 끝 폴더들을 남긴다(<c>C:\…\ked-launcher\samples\sample-project</c>).
    /// 끝 폴더 하나로도 넘치면 끝에서 자른다.
    /// </summary>
    public static string ShortPath(string path, int max = 64)
    {
        if (path.Length <= max)
        {
            return path;
        }

        char separator = path.Contains('\\') ? '\\' : '/';
        string[] parts = path.Split(separator);
        string head = parts[0].Length == 0 && parts.Length > 1 ? separator + parts[1] : parts[0];

        for (int keep = Math.Min(parts.Length - 2, 3); keep >= 1; keep--)
        {
            string candidate = $"{head}{separator}…{separator}{string.Join(separator, parts[^keep..])}";

            if (candidate.Length <= max)
            {
                return candidate;
            }
        }

        return "…" + path[^(max - 1)..];
    }
}
