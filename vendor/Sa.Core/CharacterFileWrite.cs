using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Sa.Core;

/// <summary>인물 파일을 쓴 결과의 갈래.</summary>
public enum CharacterWriteOutcome
{
    /// <summary>썼다.</summary>
    Written,

    /// <summary>파일의 값과 같아 쓰지 않았다.</summary>
    Same,

    /// <summary>읽은 뒤 바깥에서 바뀌어(생기거나 지워져도) 쓰지 않았다 — 다시 읽어야 한다.</summary>
    ChangedOutside,

    /// <summary>파일이 깨져 있어 쓰지 않았다 — 손으로 고치게 둔다.</summary>
    Broken,

    /// <summary>쓰다가 막혔다(디스크 · 권한) — 파일은 그대로다.</summary>
    Failed,
}

/// <summary>인물 파일을 쓴 결과 — 갈래 · 지금 파일의 글(다음에 쓸 때 견줄 것) · 까닭.</summary>
/// <param name="Text">쓴 뒤(또는 쓰지 않았으면 지금) 파일의 글. 없으면 <c>null</c>.</param>
public sealed record CharacterWrite(CharacterWriteOutcome Outcome, string? Text, string? Problem)
{
    /// <summary>알림 줄에 적을 글 — <paramref name="where"/>는 프로젝트에서 본 파일의 자리.</summary>
    public string Describe(string where) => Outcome switch
    {
        CharacterWriteOutcome.Written => $"저장했다 — {where}",
        CharacterWriteOutcome.Same => $"같은 값이라 쓰지 않았다 — {where}",
        CharacterWriteOutcome.ChangedOutside => $"{where}이 읽은 뒤 바깥에서 바뀌어 쓰지 않았다 — 다시 읽었다. 고칠 값을 다시 넣는다",
        CharacterWriteOutcome.Broken => $"{where}이 깨져 있어 쓰지 않는다 — 손으로 고치거나 지우면 화면에서 고칠 수 있다({Problem})",
        _ => $"{where}에 쓰지 못했다 — {Problem}",
    };
}

// 인물 파일 쓰기(docs/PLAN.md §9.2) — 한 번에 바꿔 쓴다(.tmp에 쓰고 이름을 바꾼다 — 켜 둔 플레이어가 0.5초마다 읽는다) ·
// 모르는 칸을 지킨다(플레이어의 새 판이 더한 칸) · 같은 값이면 쓰지 않는다 · 읽은 뒤 바깥에서 바뀌었으면 쓰지 않는다 ·
// 깨진 파일은 쓰지 않는다. 꼴은 견본과 같다 — 들여쓰기 두 칸 · 자리는 한 줄 배열 · 줄 끝은 LF.
public static partial class CharacterFile
{
    /// <summary>배율은 소수 여섯 자리까지 적는다(견본의 값과 같다).</summary>
    public const int ScaleDigits = 6;

    /// <summary>자리는 소수 넷째 자리까지 적는다(견본의 값과 같다).</summary>
    public const int PointDigits = 4;

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    // 한글을 \uXXXX로 바꾸지 않는다 — 손으로 열어 읽을 파일이다.
    private static readonly JsonSerializerOptions Readable = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>
    /// 인물 파일에 값을 쓴다. 던지지 않는다.
    /// <paramref name="expected"/>는 부르는 쪽이 마지막으로 본 글이다(<see cref="CharacterFileRead.Text"/> · 앞서 쓴 <see cref="CharacterWrite.Text"/> — 파일이 없었으면 <c>null</c>).
    /// 지금 파일이 그것과 다르면 쓰지 않는다. 파일이 없으면 만든다(인물 폴더는 있어야 한다).
    /// </summary>
    public static CharacterWrite Write(string file, string? expected, CharacterValues values)
    {
        string? current;

        try
        {
            current = File.Exists(file) ? File.ReadAllText(file) : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new CharacterWrite(CharacterWriteOutcome.Failed, null, $"읽지 못했다({exception.Message})");
        }

        if (current != expected)
        {
            return new CharacterWrite(CharacterWriteOutcome.ChangedOutside, current, null);
        }

        JsonObject root = new();

        if (current is not null)
        {
            CharacterFileRead read = Parse(current);

            if (read.Problem is not null)
            {
                return new CharacterWrite(CharacterWriteOutcome.Broken, current, read.Problem);
            }

            if (Same(read.Values, values))
            {
                return new CharacterWrite(CharacterWriteOutcome.Same, current, null);
            }

            root = (JsonObject)JsonNode.Parse(current)!;
        }

        return Commit(file, current, Compose(root, values));
    }

    // 실행 취소도 일반 저장과 같은 외부 변경 검사를 거친다. 첫 저장 취소는 직접 만든 파일만 휴지통으로 보낸다.
    public static CharacterWrite Restore(string file, string? expected, string? snapshot, IOutside outside)
    {
        CharacterFileRead current = Read(file);
        if (current.Problem != null || current.Text != expected || current.Exists != (expected != null))
            return new(CharacterWriteOutcome.ChangedOutside, current.Text, null);
        if (snapshot == expected) return new(CharacterWriteOutcome.Same, expected, null);
        if (snapshot == null)
            return outside.Trash(file) is { } problem
                ? new(CharacterWriteOutcome.Failed, expected, problem)
                : new(CharacterWriteOutcome.Written, null, null);
        if (Parse(snapshot).Problem is { } reason) return new(CharacterWriteOutcome.Broken, expected, reason);
        return Commit(file, expected, snapshot);
    }

    private static CharacterWrite Commit(string file, string? current, string text)
    {
        string temporary = file + ".tmp";

        try
        {
            File.WriteAllText(temporary, text, Utf8);
            File.Move(temporary, file, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            try
            {
                File.Delete(temporary);
            }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
            {
                // 남은 .tmp는 플레이어가 읽지 않는다(이름이 character.json이 아니다).
            }

            return new CharacterWrite(CharacterWriteOutcome.Failed, current, exception.Message);
        }

        return new CharacterWrite(CharacterWriteOutcome.Written, text, null);
    }

    /// <summary>배율을 파일에 적는 자리수로 — 쓰기 · 「화면 높이에 맞추기」 · 화면이 함께 쓴다.</summary>
    public static double RoundScale(double scale) => Clean(Math.Round(scale, ScaleDigits, MidpointRounding.AwayFromZero));

    /// <summary>자리의 수 하나를 파일에 적는 자리수로.</summary>
    public static double RoundPoint(double value) => Clean(Math.Round(value, PointDigits, MidpointRounding.AwayFromZero));

    private static Point2 Round(Point2 point) => new(RoundPoint(point.X), RoundPoint(point.Y));

    // -0을 0으로.
    private static double Clean(double value) => value == 0 ? 0 : value;

    // 파일에 적힐 값으로 견준다 — 자리수 밖의 차이는 같은 값이다.
    private static bool Same(CharacterValues a, CharacterValues b)
        => RoundScale(a.Scale) == RoundScale(b.Scale)
           && Round(a.Offset) == Round(b.Offset)
           && (a.Emoji is { } ae ? b.Emoji is { } be && Round(ae) == Round(be) : b.Emoji is null)
           && a.OutfitEmoji.Count == b.OutfitEmoji.Count
           && a.OutfitEmoji.All(pair => b.OutfitEmoji.TryGetValue(pair.Key, out Point2 other) && Round(pair.Value) == Round(other))
           && Names(a).Count == Names(b).Count
           && Names(a).All(pair => Names(b).TryGetValue(pair.Key, out string? other) && other == pair.Value)
           && Anchors(a).Count == Anchors(b).Count
           && Anchors(a).All(pair => Anchors(b).TryGetValue(pair.Key, out OutfitAnchor? other) && SameAnchor(pair.Value, other));

    // 적을 옷의 값 — 빈 값은 없는 것이다.
    private static Dictionary<string, OutfitAnchor> Anchors(CharacterValues values)
        => values.OutfitAnchors.Where(pair => !pair.Value.IsEmpty).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);

    private static bool SameAnchor(OutfitAnchor a, OutfitAnchor b)
        => (a.Scale is { } aScale ? b.Scale is { } bScale && RoundScale(aScale) == RoundScale(bScale) : b.Scale is null)
           && (a.Offset is { } aOffset ? b.Offset is { } bOffset && Round(aOffset) == Round(bOffset) : b.Offset is null);

    // 적을 이름 — 번호는 두 자리로, 이름은 앞뒤를 다듬고, 빈 이름은 없는 것이다.
    private static Dictionary<string, string> Names(CharacterValues values)
    {
        Dictionary<string, string> names = new(StringComparer.Ordinal);

        foreach ((string key, string name) in values.ExpressionNames)
        {
            string code = AssetLibrary.NormalizeExpressionCode(key);

            if (code.Length > 0 && name.Trim() is { Length: > 0 } trimmed)
            {
                names[code] = trimmed;
            }
        }

        return names;
    }

    // 값을 칸에 넣는다 — 있던 칸의 자리는 그대로, 모르는 칸은 손대지 않는다.
    private static string Compose(JsonObject root, CharacterValues values)
    {
        root["format"] = Format;
        root["scale"] = RoundScale(values.Scale);
        root["offset"] = PointNode(values.Offset);

        if (values.Emoji is { } emoji)
        {
            root["emoji"] = PointNode(emoji);
        }
        else
        {
            root.Remove("emoji");
        }

        JsonObject outfits = root["outfits"] as JsonObject ?? new JsonObject();
        Dictionary<string, OutfitAnchor> anchors = Anchors(values);

        // 값에 없는 옷의 칸은 걷는다 — 이모지의 자리 · 배율 · 서는 자리. 옷의 다른 칸(모르는 칸)은 지키고, 빈 옷은 걷는다.
        foreach (string outfit in outfits.Select(pair => pair.Key).ToList())
        {
            if (outfits[outfit] is not JsonObject owner)
            {
                continue;
            }

            if (!values.OutfitEmoji.ContainsKey(outfit))
            {
                owner.Remove("emoji");
            }

            OutfitAnchor? anchor = anchors.GetValueOrDefault(outfit);

            if (anchor?.Scale is null)
            {
                owner.Remove("scale");
            }

            if (anchor?.Offset is null)
            {
                owner.Remove("offset");
            }

            if (owner.Count == 0)
            {
                outfits.Remove(outfit);
            }
        }

        // 옷의 칸은 인물의 칸과 같은 차례로 — 배율 · 서는 자리 · 이모지.
        foreach (string outfit in anchors.Keys.Union(values.OutfitEmoji.Keys).Order(StringComparer.Ordinal))
        {
            if (outfits[outfit] is not JsonObject owner)
            {
                owner = new JsonObject();
                outfits[outfit] = owner;
            }

            if (anchors.TryGetValue(outfit, out OutfitAnchor? anchor))
            {
                if (anchor.Scale is { } scale)
                {
                    Put(owner, "scale", RoundScale(scale));
                }

                if (anchor.Offset is { } offset)
                {
                    Put(owner, "offset", PointNode(offset));
                }
            }

            if (values.OutfitEmoji.TryGetValue(outfit, out Point2 point))
            {
                Put(owner, "emoji", PointNode(point));
            }
        }

        if (outfits.Count > 0)
        {
            root["outfits"] = outfits;
        }
        else
        {
            root.Remove("outfits");
        }

        // 표정의 이름 — 번호 순. 없으면 칸을 걷는다(툴만 쓰는 칸이다).
        Dictionary<string, string> names = Names(values);

        if (names.Count > 0)
        {
            JsonObject expressions = [];

            foreach ((string code, string name) in names.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                expressions[code] = name;
            }

            root["expressions"] = expressions;
        }
        else
        {
            root.Remove("expressions");
        }

        StringBuilder text = new();
        AppendNode(text, root, 0);
        text.Append('\n');
        return text.ToString();
    }

    private static JsonArray PointNode(Point2 point) => [RoundPoint(point.X), RoundPoint(point.Y)];

    // 칸에 값을 넣는다 — 있던 칸은 그 자리에서 바꾸고, 새 칸은 차례를 지켜 넣는다(배율 · 서는 자리 · 이모지 · 그 밖).
    private static void Put(JsonObject owner, string name, JsonNode value)
    {
        if (owner.ContainsKey(name))
        {
            owner[name] = value;
            return;
        }

        string[] order = ["scale", "offset", "emoji"];
        int rank = Array.IndexOf(order, name);
        int at = owner.Count;

        for (int i = 0; i < owner.Count; i++)
        {
            int other = Array.IndexOf(order, owner.GetAt(i).Key);

            if (other < 0 || other > rank)
            {
                at = i;
                break;
            }
        }

        owner.Insert(at, name, value);
    }

    // 견본의 꼴 — 객체는 칸마다 한 줄(들여쓰기 두 칸), 수 · 글 · 참거짓만 든 배열은 한 줄, 나머지는 한 줄 JSON.
    private static void AppendNode(StringBuilder text, JsonNode? node, int depth)
    {
        switch (node)
        {
            case JsonObject { Count: > 0 } owner:
                text.Append("{\n");
                int index = 0;

                foreach ((string name, JsonNode? child) in owner)
                {
                    text.Append(' ', (depth + 1) * 2).Append(JsonSerializer.Serialize(name, Readable)).Append(": ");
                    AppendNode(text, child, depth + 1);
                    text.Append(++index < owner.Count ? ",\n" : "\n");
                }

                text.Append(' ', depth * 2).Append('}');
                break;

            case JsonArray array when array.All(item => item is JsonValue):
                text.Append('[').Append(string.Join(", ", array.Select(Scalar))).Append(']');
                break;

            default:
                text.Append(node is null ? "null" : node.ToJsonString(Readable));
                break;
        }
    }

    // 읽은 수는 적힌 그대로, 넣은 수는 가장 짧은 꼴로(System.Text.Json이 그렇게 쓴다).
    private static string Scalar(JsonNode? node) => node?.ToJsonString(Readable) ?? "null";
}
