using System.Text.Json;
using System.Text.Json.Nodes;

namespace Sa.Core;

/// <summary>
/// 대본이 부르는 재료 하나 — Story Tools의 <c>st assets</c>(꼴 <c>st-assets/1</c>)가 낸 <c>uses</c>의 한 칸. 이 툴은 yarn을 읽지 않는다 —
/// 대본이 무엇을 부르는지는 이 목록으로만 안다(docs/PLAN.md §2의 4).
/// </summary>
/// <param name="Catalog">명세 표의 목록 — <c>background</c> · <c>cutin_panel</c> · <c>popup</c> · <c>character</c> · <c>face</c> · <c>emoji</c> · <c>bgm</c> · <c>sfx</c> · <c>voice</c> …. 모르는 목록은 넘어간다.</param>
/// <param name="Name">대본에 적힌 그대로의 이름 — 맞출 때 이 툴이 소문자로 맞춘다.</param>
/// <param name="Story">이야기(<c>game/story/</c> 아래 첫 폴더). 그 밖에 둔 대본이면 <c>null</c>.</param>
/// <param name="File">대본 파일 — 프로젝트에서 본 자리(<c>/</c>로 잇는다).</param>
/// <param name="Line">그 커맨드가 딸린 줄의 ID. 줄에 딸리지 않으면 <c>null</c>.</param>
/// <param name="Character">표정 · 포즈일 때 그 슬롯의 인물 — <c>st</c>가 알 때만.</param>
/// <param name="Pose">표정일 때 그 인물의 옷 — <c>st</c>가 알 때만.</param>
public sealed record ScriptUse(string Catalog, string Name, string? Story, string File, string? Line, string Command, string? Character = null, string? Pose = null)
{
    /// <summary>"어디서"의 글 — "game/story/…/x.yarn · 줄 db01_003". 줄이 없으면 파일만.</summary>
    public string Where => Line is null ? File : $"{File} · 줄 {Line}";
}

/// <summary><c>st</c>가 읽지 못한 대본 하나.</summary>
public sealed record ScriptProblem(string File, string Why);

/// <summary>
/// <b>대본과 맞댄 결과</b> — 맞댔다(대본이 부르는 것의 목록) 또는 맞대지 못했다(까닭). 던지지 않는다 — 맞대지 못해도 폴더만 보는 점검은 그대로 선다.
/// </summary>
public sealed record ScriptMatch(IReadOnlyList<ScriptUse> Uses, IReadOnlyList<ScriptProblem> Problems, string? Why)
{
    /// <summary>점검 탭에 뜨는 한 줄 — 맞대는 동안.</summary>
    public const string MatchingText = "대본 검사 중…";

    /// <summary>맞댔는가. 거짓이면 <see cref="Why"/>가 까닭이다.</summary>
    public bool Matched => Why is null;

    public static ScriptMatch Of(IReadOnlyList<ScriptUse> uses, IReadOnlyList<ScriptProblem> problems) => new(uses, problems, null);

    public static ScriptMatch Failed(string why) => new([], [], why);

    /// <summary>점검 탭에 뜨는 한 줄 — 맞댔는지 · 못 맞댔으면 왜.</summary>
    public string Describe() => Matched
        ? $"대본 참조 {Uses.Count}곳 · Story Tools · game/story"
        : $"대본 검사 실패 · {Why}. 프로젝트 폴더만 검사했습니다.";
}

/// <summary>대본에 묻는 쪽 — 진짜는 <see cref="StScriptQuery"/>(<c>st</c>를 부른다), 시험은 가짜를 준다.</summary>
public interface IScriptQuery
{
    /// <summary>그 프로젝트의 대본이 부르는 재료. 오래 걸릴 수 있다 — 창의 스레드에서 부르지 않는다. 던지지 않는다.</summary>
    ScriptMatch Ask(string project);
}

/// <summary>
/// <c>st assets &lt;프로젝트&gt; --json --utf8</c>의 출력을 읽는다 — 꼴은 Story Tools <c>docs/CLI.md</c> 「재료의 목록」이고, 그 꼴이 두 저장소의 약속이다.
/// 프로세스 없이 시험한다(종료 코드와 두 출력만 받는다).
/// </summary>
public static class StAssetsOutput
{
    /// <summary>이 툴이 읽는 꼴 — Story Tools가 뜻을 바꾸면 수를 올린다.</summary>
    public const string Format = "st-assets/1";

    /// <summary><c>st</c>의 종료 코드와 출력으로 맞댄 결과를 짓는다. 던지지 않는다.</summary>
    public static ScriptMatch Read(int exitCode, string stdout, string stderr)
    {
        // 2는 쓰는 법이 틀렸다는 뜻이다 — 이 툴이 넘기는 인자는 정해져 있으니, 옛 st가 assets를 모르는 것이다.
        if (exitCode == 2)
        {
            return ScriptMatch.Failed("st가 assets를 모른다 — Story Tools 0.2.4 이상이 있어야 한다(런처에서 새 판을 받는다)");
        }

        JsonObject? root;

        try
        {
            root = JsonNode.Parse(stdout) as JsonObject;
        }
        catch (JsonException exception)
        {
            return ScriptMatch.Failed(exitCode != 0 && FirstLine(stderr) is { } refused
                ? $"st가 거절했다 — {refused}"
                : $"st의 출력을 읽지 못했다 — {exception.Message}");
        }

        if (root is null)
        {
            return ScriptMatch.Failed("st의 출력을 읽지 못했다 — JSON 하나가 아니다");
        }

        if (Text(root["format"]) is not { } format || format != Format)
        {
            return ScriptMatch.Failed($"st의 출력을 읽지 못했다 — 꼴이 {Text(root["format"]) ?? "적혀 있지 않다"}(이 툴은 {Format}을 읽는다)");
        }

        if (exitCode != 0 || root["ok"] is JsonValue ok && ok.TryGetValue(out bool okay) && !okay)
        {
            return ScriptMatch.Failed($"st가 거절했다 — {Text(root["message"]) ?? FirstLine(stderr) ?? $"종료 코드 {exitCode}"}");
        }

        if (root["uses"] is not JsonArray uses)
        {
            return ScriptMatch.Failed("st의 출력을 읽지 못했다 — uses가 없다");
        }

        List<ScriptUse> read = [];

        foreach (JsonObject use in uses.OfType<JsonObject>())
        {
            // 꼭 있는 칸이 빈 것은 건너뛴다 — 한 칸이 목록 전체를 막지 않는다.
            if (Text(use["catalog"]) is { Length: > 0 } catalog
                && Text(use["name"]) is { Length: > 0 } name
                && Text(use["file"]) is { Length: > 0 } file)
            {
                read.Add(new ScriptUse(
                    catalog, name, Text(use["story"]), file, Text(use["line"]), Text(use["command"]) ?? string.Empty,
                    Text(use["character"]), Text(use["pose"])));
            }
        }

        List<ScriptProblem> problems = (root["problems"] as JsonArray ?? [])
            .OfType<JsonObject>()
            .Select(problem => new ScriptProblem(Text(problem["file"]) ?? "?", Text(problem["why"]) ?? string.Empty))
            .ToList();

        return ScriptMatch.Of(read, problems);
    }

    private static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue(out string? text) ? text : null;

    private static string? FirstLine(string text)
        => text.Split('\n').Select(line => line.Trim()).FirstOrDefault(line => line.Length > 0) is { } line
            ? (line.StartsWith("거절:", StringComparison.Ordinal) ? line["거절:".Length..].Trim() : line)
            : null;
}
