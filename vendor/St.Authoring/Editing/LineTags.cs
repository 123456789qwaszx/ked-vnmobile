using System.Text.RegularExpressions;

namespace St.Authoring.Editing;

/// <summary>커맨드 줄의 접힘 표시(docs/PLAN.md §2.9 N1 · N3).</summary>
public enum FoldMark
{
    /// <summary>표시가 없다 — 세우기는 접히고, 다른 종류는 보인다.</summary>
    None,

    /// <summary><c>// fold</c> — 접어 두었다.</summary>
    Fold,

    /// <summary><c>// open</c> — 꺼내 두었다(세우기를 늘 보이게).</summary>
    Open,
}

/// <summary>
/// 커맨드 줄 끝의 표지 주석 — 카드의 출처와 접힘 표시가 한 주석에 낱말로 선다(<c>// card:E04 fold</c> — docs/PLAN.md P5 · §2.9 N1).
/// 표지만으로 된 주석일 때만 읽는다 — 다른 글이 섞인 주석(<c>// 볼 것: …</c>)은 사람의 글이라 건드리지 않는다.
/// 쓸 때는 출처가 먼저, 표시가 뒤다.
/// </summary>
public static partial class LineTags
{
    private const string Card = @"card:[A-Za-z0-9_]+(?:#\d+)?";
    private const string Tag = Card + "|fold|open";

    [GeneratedRegex(@"\s*//\s*(?<tags>(?:" + Tag + @")(?:\s+(?:" + Tag + @"))*)\s*$")]
    private static partial Regex CommentPattern();

    [GeneratedRegex(@"^card:(?<id>[A-Za-z0-9_]+)(?:#(?<n>\d+))?$")]
    private static partial Regex CardPattern();

    /// <summary>한 줄(줄바꿈은 있어도 된다)의 표지 — 카드의 출처(<c>E04</c> · <c>F02#2</c>, 없으면 null)와 접힘 표시.</summary>
    public static (string? Card, FoldMark Mark) Read(string raw)
    {
        ArgumentNullException.ThrowIfNull(raw);

        Match comment = CommentPattern().Match(raw.TrimEnd('\r', '\n'));

        if (!comment.Success)
        {
            return (null, FoldMark.None);
        }

        string? card = null;
        FoldMark mark = FoldMark.None;

        foreach (string tag in comment.Groups["tags"].Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            Match match = CardPattern().Match(tag);

            if (match.Success)
            {
                card = match.Groups["id"].Value + (match.Groups["n"].Success ? $"#{match.Groups["n"].Value}" : string.Empty);
            }
            else
            {
                mark = tag == "fold" ? FoldMark.Fold : FoldMark.Open;
            }
        }

        return (card, mark);
    }

    /// <summary>
    /// 그 줄의 표지를 갈아 쓴다 — 표지 주석이 있으면 걷고, 남길 것이 있으면 끝에 하나로 붙인다. 커맨드 · 들여쓰기 · 줄바꿈은 그대로다.
    /// 표지가 아닌 주석이 있는 줄에는 그 뒤에 붙인다(사람의 글은 그대로).
    /// </summary>
    public static string With(string raw, string? card, FoldMark mark)
    {
        ArgumentNullException.ThrowIfNull(raw);

        string code = raw.TrimEnd('\r', '\n');
        string eol = raw[code.Length..];
        Match comment = CommentPattern().Match(code);

        if (comment.Success)
        {
            code = code[..comment.Index];
        }

        return Comment(card, mark) is { } tags ? $"{code} // {tags}{eol}" : $"{code}{eol}";
    }

    /// <summary>남길 표지의 글(<c>//</c> 뒤) — 출처가 먼저. 남길 것이 없으면 null.</summary>
    public static string? Comment(string? card, FoldMark mark)
    {
        List<string> tags = [];

        if (card is not null)
        {
            tags.Add("card:" + card);
        }

        if (mark != FoldMark.None)
        {
            tags.Add(mark == FoldMark.Fold ? "fold" : "open");
        }

        return tags.Count > 0 ? string.Join(" ", tags) : null;
    }
}
