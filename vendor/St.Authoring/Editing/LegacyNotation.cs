using System.Globalization;
using Ked.Presentation.Core;

namespace St.Authoring.Editing;

/// <summary>옛 표기 한 곳. 새 명령이 없으면 검토만 하고 원문을 남긴다.</summary>
public sealed record LegacyItem(string LineId, string Anchor, int Row, string Before, string? After, string? Review)
{
    internal UpgradeCommand? Edit { get; init; }
}

/// <summary>명세 표에는 새 어휘만 둔다. 옛 토큰을 해석하는 곳은 여기 하나다.</summary>
public static class LegacyNotation
{
    public static IReadOnlyList<LegacyItem> Scan(YarnFileRead file)
    {
        List<LegacyItem> items = [];
        foreach (LineRead line in file.Lines)
        {
            foreach (LineReadCommand command in line.Steps.SelectMany(s => s.Commands))
            {
                if (Convert(command.Name, command.Args) is not { } result) continue;
                string before = string.Join(' ', [command.Name, .. command.Args]);
                string? review = result.Review;
                UpgradeCommand? edit = null;
                if (result.Name is { } name)
                {
                    if (LineEditor.IsEditable(line, out string reason))
                        edit = new(line.LineId, command, name, result.Args);
                    else
                        review = reason;
                }
                items.Add(new(CommandAddress.ShortLineId(line.LineId), command.Anchor, command.Line, before,
                    edit == null ? null : string.Join(' ', [edit.Name, .. edit.Args]), review) { Edit = edit });
            }
        }
        return items;
    }

    public static LineEdit[] Edits(IEnumerable<LegacyItem> items) => items.Select(i => i.Edit).OfType<LineEdit>().ToArray();

    private sealed record Change(string? Name, string[] Args, string? Review = null);

    private static string? Level(string token)
    {
        float? value = token.ToLowerInvariant() switch
        {
            "far" => DepthLevelLabels.Far,
            "back" => DepthLevelLabels.Back,
            "mid" => DepthLevelLabels.Mid,
            "front" => DepthLevelLabels.Front,
            "close" => DepthLevelLabels.Close,
            _ => null,
        };
        return value?.ToString(CultureInfo.InvariantCulture);
    }

    private static bool Numeric(string token) => NumberToken.TryParseFloat(token, out float n) && float.IsFinite(n);

    private static readonly Change Manual = new(null, [], "인자를 확인하고 직접 옮긴다");

    private static Change? Convert(string name, IReadOnlyList<string> args)
    {
        switch (name)
        {
            case "slot":
            case "bg_spawn":
            case "depth":
                int index = name == "slot" ? 2 : name == "bg_spawn" ? 3 : 1;
                if (args.Count <= index || Numeric(args[index])) return null;
                if (Level(args[index]) is not { } level) return Manual;
                string[] numeric = [.. args];
                numeric[index] = level;
                return new(name, numeric);

            case "size":
                if (args.Count < 2) return Manual;
                string token = args[1];
                bool keep = args.Count > 2 && args[2].Equals("keep_y", StringComparison.OrdinalIgnoreCase);
                string[] tail = [.. args.Skip(keep ? 3 : 2)];
                if (token.StartsWith('x') || token.StartsWith('X'))
                {
                    if (!NumberToken.TryParseFloat(token[1..], out float scale) || !float.IsFinite(scale) || scale <= 0)
                        return Manual;
                    return new("focus_scale", [args[0], token[1..], .. tail], "초점 계층의 배율로 바뀐다. 화면 크기를 확인한다");
                }
                string depth = Level(token) ?? token;
                if (!Numeric(depth)) return Manual;
                return new("depth", [args[0], depth, .. tail], keep ? "keep_y가 사라져 Y와 앞뒤 차례도 바뀐다" : null);

            case "size_reset":
                if (args.Count is < 1 or > 3 || (args.Count > 1 && !Numeric(args[1]))) return Manual;
                // 옛 생략값은 즉시 복귀다. depth의 생략값(13fr)을 쓰지 않는다.
                return new("depth", [args[0], DepthLevelLabels.Mid.ToString(CultureInfo.InvariantCulture), (args.Count > 1 ? args[1] : "0") + "s", .. args.Skip(2)]);

            case "stage_dim":
                if (args.Count == 0 || Numeric(args[0])) return null;
                if (!args[0].Equals("all", StringComparison.OrdinalIgnoreCase))
                    return new(null, [], "층에 해당하는 슬롯을 확인해 dim 또는 뒤 무대의 stage_dim으로 옮긴다");
                return args.Count > 1 && Numeric(args[1]) ? new(name, [.. args.Skip(1)]) : Manual;

            default:
                return null;
        }
    }
}

// 사라진 명령에는 종류별 순번이 없다. 줄 수가 바뀌지 않는 교체에서만 원문 행과 명령 전체로 대조한다.
internal sealed record UpgradeCommand(string Id, LineReadCommand Original, string Name, string[] Args) : LineEdit(Id);
