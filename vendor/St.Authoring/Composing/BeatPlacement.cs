using System.Text.RegularExpressions;

namespace St.Authoring.Composing;

/// <summary>대사 글 안의 박자 하나 — 화면이 글 위에 그리고 옮긴다.</summary>
/// <param name="Index">그 줄의 박자 가운데 몇 번째인가 — 옮길 때 이것으로 가리킨다.</param>
/// <param name="Name">박자의 이름 — <c>&lt;&lt;at 이름 …&gt;&gt;</c>이 이 이름을 가리킨다.</param>
/// <param name="Position">화자를 뺀 글에서의 자리 — 이 글자가 드러나기 직전에 열린다. 글의 길이면 글 끝이다.</param>
/// <param name="Movable">옮길 수 있는가 — 글 첫머리의 박자(대사창이 열리기 전의 앞 앵커)는 그 자리에 둔다.</param>
public sealed record BeatSpot(int Index, string Name, int Position, bool Movable);

/// <summary>대사 줄 하나의 글과 그 안의 박자.</summary>
/// <param name="Speaker">화자 — 없으면 빈 글.</param>
/// <param name="Body">화자와 박자 표시를 뺀 글.</param>
public sealed record BeatLine(string Speaker, string Body, IReadOnlyList<BeatSpot> Beats);

/// <summary>
/// 박자 놓기(K8 I5 — docs/PLAN.md §2.5 L5 · P4) — 대사 줄의 박자 표시를 글의 다른 자리로 옮긴다. 글은 바뀌지 않는다.
/// 글이 바뀌어 줄 끝으로 밀린 박자를 사람이 다시 놓는 길이다. 새 박자를 놓고 빈 박자를 걷는 것도 여기다(§2.5 I8 — 2026-11-29).
/// 순수 함수 — 물리 줄을 받아 물리 줄을 낸다.
/// </summary>
public static partial class BeatPlacement
{
    // 묶음에서 앵커를 가리키는 자리 — <<at 이름 …>> · <<gap 이름 …>>. 줄 읽기는 표지가 없는 at을 end로 보내 이름을 남기지 않으므로 원문에서 센다.
    [GeneratedRegex(@"<<\s*(?:at|gap)\s+(?<name>[^\s>]+)")]
    private static partial Regex AnchorReferencePattern();

    /// <summary>그 대사 줄의 글과 박자.</summary>
    public static BeatLine Read(string line)
    {
        ArgumentNullException.ThrowIfNull(line);

        LineText text = LineText.Parse(line);

        return new BeatLine(
            text.Speaker,
            text.Body,
            text.Beats.Select((b, i) => new BeatSpot(i, b.Name, Math.Max(0, b.Position - text.BodyStart), b.Position > text.BodyStart)).ToList());
    }

    /// <summary>
    /// 그 박자를 <paramref name="position"/>(화자를 뺀 글에서 1 ~ 글의 길이)으로 옮긴 줄 — 줄 끝 문자는 받은 대로다.
    /// 옮길 수 없으면(글 첫머리의 박자 · 글 밖의 자리 · 옮기면 글이 달라지는 자리) null.
    /// </summary>
    public static string? Move(string line, int index, int position)
    {
        ArgumentNullException.ThrowIfNull(line);

        LineText text = LineText.Parse(line);
        return text.WithBeatAt(index, position) is { } moved ? moved + text.Eol : null;
    }

    /// <summary>
    /// 그 줄에 새 박자를 놓을 때 붙일 이름 — <c>a</c>부터 <c>z</c>까지에서 이 줄의 박자 표시와 묶음(<paramref name="lead"/>)의
    /// <c>&lt;&lt;at&gt;&gt;</c> · <c>&lt;&lt;gap&gt;&gt;</c>이 아직 쓰지 않은 첫 글자. 묶음을 보는 까닭: 표지 없이 남은 <c>&lt;&lt;at b …&gt;&gt;</c>가
    /// 새 박자에 엉뚱하게 걸리지 않게. 모두 쓰였으면 null.
    /// </summary>
    public static string? NextName(string line, string lead)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(lead);

        HashSet<string> taken = [.. LineText.Parse(line).Beats.Select(b => b.Name), .. Referenced(lead)];

        for (char c = 'a'; c <= 'z'; c++)
        {
            if (!taken.Contains(c.ToString()))
            {
                return c.ToString();
            }
        }

        return null;
    }

    /// <summary>
    /// 그 글자 앞에 새 박자를 놓은 줄과 붙인 이름(<see cref="NextName"/>) — 줄 끝 문자는 받은 대로다. <paramref name="position"/>은
    /// <see cref="Move"/>와 같다. 놓을 수 없으면(글 첫머리 · 글 밖 · 붙일 이름이 없다 · 놓으면 글이 달라지는 자리) null.
    /// </summary>
    public static (string Line, string Name)? Add(string line, string lead, int position)
    {
        ArgumentNullException.ThrowIfNull(line);

        if (NextName(line, lead) is not { } name)
        {
            return null;
        }

        LineText text = LineText.Parse(line);
        return text.WithNewBeat(name, position) is { } added ? (added + text.Eol, name) : null;
    }

    /// <summary>
    /// 그 박자 표시를 뺀 줄 — 줄 끝 문자는 받은 대로다. 묶음이 무엇을 거는지는 보지 않는다 — 부르는 쪽이 <see cref="IsReferenced"/>로 먼저 본다.
    /// 뺄 수 없으면(글 첫머리의 박자 · 없는 박자) null.
    /// </summary>
    public static string? Remove(string line, int index)
    {
        ArgumentNullException.ThrowIfNull(line);

        LineText text = LineText.Parse(line);
        return text.WithoutBeat(index) is { } removed ? removed + text.Eol : null;
    }

    /// <summary>묶음의 <c>&lt;&lt;at&gt;&gt;</c> · <c>&lt;&lt;gap&gt;&gt;</c> 가운데 그 이름을 가리키는 것이 있는가 — 있으면 그 박자는 비지 않았다.</summary>
    public static bool IsReferenced(string lead, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return Referenced(lead).Contains(name);
    }

    private static IEnumerable<string> Referenced(string lead)
    {
        ArgumentNullException.ThrowIfNull(lead);

        foreach (string row in lead.Split('\n'))
        {
            // 주석 줄(지워 둔 커맨드 따위)은 보지 않는다. 줄 끝의 주석(// card:…)에는 커맨드가 없다.
            if (row.TrimStart().StartsWith("//", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (Match match in AnchorReferencePattern().Matches(row))
            {
                yield return match.Groups["name"].Value;
            }
        }
    }
}
