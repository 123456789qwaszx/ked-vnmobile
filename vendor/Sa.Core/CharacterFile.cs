using System.Text.Json;
using System.Text.Json.Nodes;

namespace Sa.Core;

/// <summary>무대의 한 점(px) — 인물 파일의 <c>[x, y]</c>.</summary>
public readonly record struct Point2(double X, double Y);

/// <summary>
/// 옷마다의 배율 · 서는 자리 — 인물 파일의 <c>outfits.&lt;옷&gt;.scale</c> · <c>offset</c>(플레이어 0.5부터 — 런타임 <c>docs/PLAN_player.md</c> §7.9).
/// 적지 않은 칸(<c>null</c>)은 <b>칸마다</b> 인물의 값을 따른다.
/// </summary>
public sealed record OutfitAnchor(double? Scale, Point2? Offset)
{
    /// <summary>두 칸 모두 비었다 — 인물의 값을 따른다(파일에 적지 않는다).</summary>
    public bool IsEmpty => Scale is null && Offset is null;
}

/// <summary>인물의 값 — 인물 파일에 적힌 것. 적지 않은 칸은 기본값이다.</summary>
/// <param name="Scale">배율 — 기본 1.</param>
/// <param name="Offset">서는 자리의 어긋남(px) — 기본 (0, 0).</param>
/// <param name="Emoji">이모지가 뜨는 자리(발에서 잰 px — y는 위). 적지 않았으면 <c>null</c> — 무대의 기본 자리에 뜬다.</param>
/// <param name="OutfitEmoji">옷마다 다른 이모지의 자리 — 옷의 이름(적힌 그대로) → 자리.</param>
public sealed record CharacterValues(double Scale, Point2 Offset, Point2? Emoji, IReadOnlyDictionary<string, Point2> OutfitEmoji)
{
    private static readonly IReadOnlyDictionary<string, string> NoNames = new Dictionary<string, string>();

    // Default보다 앞에 둔다 — 정적 칸은 적힌 차례로 채워진다.
    private static readonly IReadOnlyDictionary<string, OutfitAnchor> NoAnchors = new Dictionary<string, OutfitAnchor>();

    public static CharacterValues Default { get; } = new(1, new Point2(0, 0), null, new Dictionary<string, Point2>());

    /// <summary>
    /// 표정의 이름 — 두 자리 번호("01") → 이름. 인물마다 하나이고 옷이 함께 쓴다(docs/PLAN.md §7 A10).
    /// 칸은 <c>"expressions"</c>이고 <b>툴만 쓴다</b> — 플레이어는 모르는 칸을 넘어간다(§4.3에 적어 넘긴다).
    /// </summary>
    public IReadOnlyDictionary<string, string> ExpressionNames { get; init; } = NoNames;

    /// <summary>옷마다의 배율 · 서는 자리 — 옷의 이름(적힌 그대로) → 값. 빈 값은 담지 않는다.</summary>
    public IReadOnlyDictionary<string, OutfitAnchor> OutfitAnchors { get; init; } = NoAnchors;

    /// <summary>그 옷에 적힌 값 — 이름은 대소문자를 가리지 않는다(플레이어와 같다 · 같은 이름이 둘이면 나중 것). 없으면 <c>null</c>.</summary>
    public OutfitAnchor? AnchorOf(string outfit)
    {
        OutfitAnchor? found = null;

        foreach ((string key, OutfitAnchor anchor) in OutfitAnchors)
        {
            if (string.Equals(key.Trim(), outfit.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                found = anchor;
            }
        }

        return found;
    }

    /// <summary>그 옷으로 설 때의 배율 — 옷에 적었으면 그것, 아니면 인물의 배율(플레이어 0.5의 셈).</summary>
    public double ScaleFor(string outfit) => AnchorOf(outfit)?.Scale ?? Scale;

    /// <summary>그 옷으로 설 때의 서는 자리 — 옷에 적었으면 그것, 아니면 인물의 자리.</summary>
    public Point2 OffsetFor(string outfit) => AnchorOf(outfit)?.Offset ?? Offset;
}

/// <summary>인물 파일을 읽은 결과.</summary>
/// <param name="Exists">파일이 있다. 없으면 <paramref name="Values"/>는 기본값이고 까닭은 없다 — 흔한 일이다.</param>
/// <param name="Values">읽은 값. 읽지 못했으면 기본값 — 플레이어도 그 인물을 기본값으로 세운다.</param>
/// <param name="Problem">읽지 못한 까닭. 읽었으면 <c>null</c>.</param>
/// <param name="Text">읽은 글 그대로 — 쓸 때 "읽은 뒤 바깥에서 바뀌었는가"를 이것과 견준다(<see cref="CharacterFile.Write"/>). 없거나 읽지 못했으면 <c>null</c>.</param>
public sealed record CharacterFileRead(bool Exists, CharacterValues Values, string? Problem, string? Text = null);

/// <summary>
/// <b>인물 파일</b> — <c>assets/portraits/&lt;인물&gt;/character.json</c>.
///
/// <code>
/// {
///   "format": "ked-character/1",
///   "scale": 0.585366,
///   "offset": [0, 223.9024],
///   "emoji": [0, 800],
///   "outfits": { "b": { "scale": 0.52, "offset": [0, 190], "emoji": [0, 760] } }
/// }
/// </code>
///
/// 읽는 규칙의 정본은 플레이어다 — 런타임의 <c>ProjectCharacters</c>. 여기는 그것과 같은 답을 내야 한다:
/// <c>format</c>은 글자 그대로 같아야 하고, <c>scale</c>은 0보다 커야 하고(옷의 것도), 자리는 수 둘의 배열이다. 모르는 칸은 넘어간다.
/// 플레이어가 받지 않는 파일을 여기서 받으면, 툴은 괜찮다 하는데 틀면 기본값으로 서는 일이 생긴다.
/// </summary>
public static partial class CharacterFile
{
    public const string Format = "ked-character/1";

    private static readonly CharacterFileRead Missing = new(false, CharacterValues.Default, null);

    /// <summary>파일을 읽는다. 던지지 않는다 — 없으면 없다고, 못 읽으면 까닭을 답한다.</summary>
    public static CharacterFileRead Read(string file)
    {
        try
        {
            if (!File.Exists(file))
            {
                return Missing;
            }

            string text = File.ReadAllText(file);
            return Parse(text) with { Text = text };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Broken(exception.Message);
        }
    }

    /// <summary>파일의 글을 읽는다 — 다 읽은 뒤에만 값을 낸다(깨진 파일의 반쪽을 내지 않는다).</summary>
    internal static CharacterFileRead Parse(string text)
    {
        JsonObject root;

        try
        {
            if (JsonNode.Parse(text) is not JsonObject parsed)
            {
                return Broken("JSON 객체가 아니다");
            }

            root = parsed;
        }
        catch (JsonException exception)
        {
            return Broken($"JSON으로 읽지 못했다({exception.Message})");
        }

        if (root["format"] is not JsonValue formatValue || !formatValue.TryGetValue(out string? format) || format != Format)
        {
            return Broken($"\"format\"이 \"{Format}\"가 아니다");
        }

        double scale = 1;

        if (root["scale"] is { } scaleNode && (!TryNumber(scaleNode, out scale) || !(scale > 0)))
        {
            return Broken("\"scale\"은 0보다 큰 수여야 한다");
        }

        if (!TryPoint(root, "offset", out Point2? offset))
        {
            return Broken("\"offset\"은 [x, y]여야 한다");
        }

        if (!TryPoint(root, "emoji", out Point2? emoji))
        {
            return Broken("\"emoji\"는 [x, y]여야 한다");
        }

        Dictionary<string, Point2> outfitEmoji = new(StringComparer.Ordinal);
        Dictionary<string, OutfitAnchor> outfitAnchors = new(StringComparer.Ordinal);

        if (root["outfits"] is { } outfitsNode)
        {
            if (outfitsNode is not JsonObject outfits)
            {
                return Broken("\"outfits\"는 { \"옷\": { \"scale\": 1, \"offset\": [x, y], \"emoji\": [x, y] } } 꼴이어야 한다");
            }

            foreach ((string outfit, JsonNode? node) in outfits)
            {
                if (node is not JsonObject values || !TryPoint(values, "emoji", out Point2? point) || !TryPoint(values, "offset", out Point2? outfitOffset))
                {
                    return Broken($"\"outfits\"의 \"{outfit}\"은 {{ \"scale\": 1, \"offset\": [x, y], \"emoji\": [x, y] }} 꼴이어야 한다");
                }

                double? outfitScale = null;

                if (values["scale"] is { } outfitScaleNode)
                {
                    if (!TryNumber(outfitScaleNode, out double number) || !(number > 0))
                    {
                        return Broken($"\"outfits.{outfit}.scale\"은 0보다 큰 수여야 한다");
                    }

                    outfitScale = number;
                }

                if (point is { } position)
                {
                    outfitEmoji[outfit] = position;
                }

                if (outfitScale is not null || outfitOffset is not null)
                {
                    outfitAnchors[outfit] = new OutfitAnchor(outfitScale, outfitOffset);
                }
            }
        }

        return new CharacterFileRead(true, new CharacterValues(scale, offset ?? new Point2(0, 0), emoji, outfitEmoji) { ExpressionNames = ReadNames(root), OutfitAnchors = outfitAnchors }, null);
    }

    // 표정의 이름 — 툴만 쓰는 칸이라 꼴이 틀려도 파일을 깨진 것으로 보지 않는다(플레이어는 이 칸을 읽지 않고 그 인물을 바르게 세운다).
    // 번호로 읽히지 않는 칸 · 글이 아닌 값 · 빈 이름은 넘어간다. 번호는 그림의 이름과 같게 두 자리로 맞춘다("1" → "01").
    private static Dictionary<string, string> ReadNames(JsonObject root)
    {
        Dictionary<string, string> names = new(StringComparer.Ordinal);

        if (root["expressions"] is not JsonObject expressions)
        {
            return names;
        }

        foreach ((string key, JsonNode? node) in expressions)
        {
            string code = AssetLibrary.NormalizeExpressionCode(key);

            if (code.Length > 0 && node is JsonValue value && value.TryGetValue(out string? name) && name.Trim() is { Length: > 0 } trimmed)
            {
                names[code] = trimmed;
            }
        }

        return names;
    }

    private static CharacterFileRead Broken(string problem) => new(true, CharacterValues.Default, problem);

    private static bool TryNumber(JsonNode? node, out double number)
    {
        number = 0;
        return node is JsonValue value && value.GetValueKind() == JsonValueKind.Number && value.TryGetValue(out number);
    }

    // [x, y] — 칸이 없으면 point는 null이고 참이다. 칸이 있는데 꼴이 다르면 거짓이다.
    private static bool TryPoint(JsonObject owner, string name, out Point2? point)
    {
        point = null;

        if (owner[name] is not { } node)
        {
            return true;
        }

        if (node is not JsonArray { Count: 2 } pair || !TryNumber(pair[0], out double x) || !TryNumber(pair[1], out double y))
        {
            return false;
        }

        point = new Point2(x, y);
        return true;
    }
}
