using System.Globalization;
using System.Text.RegularExpressions;
using Ked.Presentation.Core;

namespace St.Authoring.Editing;

/// <summary>
/// 수치를 끌어서 고친다(docs/PLAN.md §4.6) — 칸의 이름을 옆으로 끄는 만큼 값이 한 걸음씩 오르내린다.
/// 걸음은 칸의 갈래가 정한다: 길이는 1프레임(초로 적혀 있으면 0.05초), 거리 0.1, 각도 1, 배율 · 수 0.05.
/// 잘게(Shift)는 그 십분의 일이다(프레임은 그대로 1). 단위(u · fr · s)는 적힌 그대로 지킨다.
/// 명세 표가 범위(최소 · 최대)를 적은 칸은 그 안에서만 움직인다 — 그런 칸에는 슬라이더가 선다(K9 — docs/PLAN.md §2.6 G5 · G7).
/// </summary>
public static partial class ValueScrub
{
    [GeneratedRegex(@"^(?<number>[+-]?(\d+\.?\d*|\.\d+))(?<unit>[A-Za-z%]*)$")]
    private static partial Regex NumberPattern();

    /// <summary>끌어서 고칠 수 있는 칸인가 — 수로 읽히는 갈래다.</summary>
    public static bool CanScrub(CommandArgSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return spec.Choices.Count == 0
            && spec.Kind is ArgKind.Duration or ArgKind.Distance or ArgKind.Angle or ArgKind.Scale or ArgKind.Number or ArgKind.Level;
    }

    /// <summary>
    /// <paramref name="token"/>에서 <paramref name="steps"/>걸음 옮긴 값. 비어 있으면 생략값에서 시작한다.
    /// 수로 읽히지 않거나(이름 · 낱말) 끌 수 없는 칸이면 null. 길이는 0 아래로 내려가지 않는다.
    /// </summary>
    public static string? Step(CommandArgSpec spec, string? token, int steps, bool fine = false)
    {
        ArgumentNullException.ThrowIfNull(spec);

        if (!CanScrub(spec))
        {
            return null;
        }

        if (Read(spec, token) is not var (value, unit))
        {
            return null;
        }

        bool frames = spec.Kind == ArgKind.Duration && unit.Equals("fr", StringComparison.OrdinalIgnoreCase);

        double pace = spec.Kind switch
        {
            ArgKind.Duration => frames ? 1 : 0.05,
            ArgKind.Distance => 0.1,
            ArgKind.Angle => 1,
            _ => 0.05,
        };

        if (fine && !frames)
        {
            pace /= 10;
        }

        double moved = Math.Round(value + (steps * pace), 4);

        if (spec.Kind == ArgKind.Duration)
        {
            moved = Math.Max(0, moved);
        }

        // 범위 밖에 적혀 있던 값은 끌어도 갑자기 끝으로 튀지 않는다 — 범위 쪽으로만 움직인다(더 멀어지지 않는다).
        if (Ranged(spec, unit) && spec.Min is { } min && spec.Max is { } max)
        {
            moved = Math.Clamp(moved, Math.Min(min, value), Math.Max(max, value));
        }

        return Format(moved, unit);
    }

    /// <summary>그 칸의 범위 — 명세 표가 최소 · 최대를 적은, 수로 읽히는 칸. 없으면 null(슬라이더가 서지 않는다).</summary>
    public static (double Min, double Max)? RangeOf(CommandArgSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return CanScrub(spec) && spec.Min is { } min && spec.Max is { } max ? (min, max) : null;
    }

    /// <summary>
    /// 적힌 글의 수 — 비어 있으면 생략값, 범위가 있으면 그 안으로. 수로 읽히지 않거나 범위와 단위가 다르면 null. 슬라이더의 손잡이가 설 자리다.
    /// </summary>
    public static double? ValueOf(CommandArgSpec spec, string? token)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return CanScrub(spec) && Read(spec, token) is var (value, unit) && (spec.Min is null || Ranged(spec, unit)) ? Clamp(spec, value) : null;
    }

    /// <summary>
    /// 슬라이더를 그 값에 놓았을 때 칸에 적을 글 — 범위 안으로 자르고 한 걸음(배율 0.05)에 맞춘다. 단위는 적힌 그대로다.
    /// 범위가 없거나 수로 읽히지 않는 칸이면 null.
    /// </summary>
    public static string? Slide(CommandArgSpec spec, string? token, double value)
    {
        ArgumentNullException.ThrowIfNull(spec);

        if (RangeOf(spec) is null || Read(spec, token) is not var (_, unit) || !Ranged(spec, unit))
        {
            return null;
        }

        double pace = spec.Kind switch { ArgKind.Distance => 0.1, ArgKind.Angle => 1, _ => 0.05 };
        return Format(Clamp(spec, Math.Round(value / pace) * pace), unit);
    }

    private static (double Value, string Unit)? Read(CommandArgSpec spec, string? token)
    {
        string start = string.IsNullOrWhiteSpace(token) ? spec.Default ?? string.Empty : token.Trim();

        if (start.Length == 0)
        {
            start = spec.Kind == ArgKind.Duration ? "0fr" : spec.Kind == ArgKind.Distance ? "0u" : spec.Kind == ArgKind.Scale ? "1" : "0";
        }

        Match match = NumberPattern().Match(start);

        return match.Success && double.TryParse(match.Groups["number"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
            ? (value, match.Groups["unit"].Value)
            : null;
    }

    // 범위가 그 글에 듣는가 — 거리의 범위는 u로 적은 것이다(명세 표). 다른 단위로 적은 거리에는 슬라이더가 서지 않는다.
    private static bool Ranged(CommandArgSpec spec, string unit)
        => spec.Min is not null && (spec.Kind != ArgKind.Distance || unit.Equals("u", StringComparison.OrdinalIgnoreCase));

    private static double Clamp(CommandArgSpec spec, double value)
        => spec.Min is { } min && spec.Max is { } max ? Math.Clamp(value, min, max) : value;

    private static string Format(double value, string unit) => Math.Round(value, 4).ToString("0.####", CultureInfo.InvariantCulture) + unit;
}
