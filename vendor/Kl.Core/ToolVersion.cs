using System.Globalization;

namespace Kl.Core;

/// <summary>
/// 툴의 판 번호 — <c>주.부.수</c>(예: 0.10.2). 미리 내는 판의 꼬리(<c>-rc1</c>)는 읽지 않는다 —
/// 런처 v1은 그런 판을 보이지 않는다(docs/SPEC.md §4.1).
/// </summary>
public readonly record struct ToolVersion(int Major, int Minor, int Patch) : IComparable<ToolVersion>
{
    public static bool TryParse(string? text, out ToolVersion version)
    {
        version = default;

        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        string[] parts = text.Split('.');

        if (parts.Length != 3)
        {
            return false;
        }

        int[] numbers = new int[3];

        for (int i = 0; i < 3; i++)
        {
            // "01" · "+1" · " 1" 같은 것은 판 번호가 아니다 — 폴더 이름으로도 쓰이므로 꼴을 하나로 둔다.
            if (parts[i].Length == 0
                || (parts[i].Length > 1 && parts[i][0] == '0')
                || !parts[i].All(char.IsAsciiDigit)
                || !int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[i]))
            {
                return false;
            }
        }

        version = new ToolVersion(numbers[0], numbers[1], numbers[2]);
        return true;
    }

    /// <summary>릴리스의 태그(<c>v0.1.0</c>)에서 읽는다.</summary>
    public static bool TryParseTag(string? tag, out ToolVersion version)
    {
        version = default;
        return tag is { Length: > 1 } && tag[0] == 'v' && TryParse(tag[1..], out version);
    }

    public int CompareTo(ToolVersion other)
    {
        int major = Major.CompareTo(other.Major);

        if (major != 0)
        {
            return major;
        }

        int minor = Minor.CompareTo(other.Minor);
        return minor != 0 ? minor : Patch.CompareTo(other.Patch);
    }

    public static bool operator <(ToolVersion left, ToolVersion right) => left.CompareTo(right) < 0;

    public static bool operator >(ToolVersion left, ToolVersion right) => left.CompareTo(right) > 0;

    public static bool operator <=(ToolVersion left, ToolVersion right) => left.CompareTo(right) <= 0;

    public static bool operator >=(ToolVersion left, ToolVersion right) => left.CompareTo(right) >= 0;

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Major}.{Minor}.{Patch}");
}
