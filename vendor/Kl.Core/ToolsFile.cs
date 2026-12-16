using System.Text.Json;

namespace Kl.Core;

/// <summary>
/// 런처가 아는 툴의 목록 <c>tools.json</c>(docs/SPEC.md §2) — 카드의 차례는 이 목록의 차례다.
/// <paramref name="Guide"/>는 처음 쓰는 사람의 안내(머리의 「처음이면 읽기」), <paramref name="Guides"/>는 툴마다의 설명서(카드의 「쓰는 법」) — 둘 다 없어도 된다.
/// <paramref name="Programs"/>는 런처가 PC에 자리를 적어 주는 실행 파일(§6.1), <paramref name="Roles"/>는 프로젝트의 단추가 여는 툴(§8.4) — 없어도 된다.
/// </summary>
public sealed record ToolsFile(
    string Owner,
    IReadOnlyList<string> Tools,
    string? Guide = null,
    IReadOnlyDictionary<string, string>? Guides = null,
    IReadOnlyDictionary<string, ProgramFile>? Programs = null,
    IReadOnlyDictionary<string, string>? Roles = null)
{
    public const string Format = "ked-launcher-tools/1";

    /// <summary>프로젝트를 트는 것 — 「재생」.</summary>
    public const string PlayerRole = "player";

    /// <summary>이야기의 글을 쓰는 툴 — 「쓰기」.</summary>
    public const string WriterRole = "writer";

    /// <summary>이야기의 연출을 붙이는 툴 — 「연출」.</summary>
    public const string StagerRole = "stager";

    /// <summary>몸짓 · 이모지를 짓는 툴 — 「몸짓」.</summary>
    public const string RiggerRole = "rigger";

    /// <summary>작품의 재료(인물 · 그림 · 소리)를 보고 점검하는 툴 — 프로젝트 머리의 「재료」. 프로젝트 폴더를 넘긴다.</summary>
    public const string AssetsRole = "assets";

    /// <summary>그 일을 맡은 툴 — 적지 않았으면 <c>null</c>.</summary>
    public string? ToolOf(string role) => Roles is not null && Roles.TryGetValue(role, out string? tool) ? tool : null;

    /// <summary>그 툴의 설명서 주소 — 없으면 <c>null</c>.</summary>
    public string? GuideOf(string tool) => Guides is not null && Guides.TryGetValue(tool, out string? url) ? url : null;

    /// <summary>못 읽으면 까닭과 함께 던진다 — 이 파일 없이는 런처가 할 일이 없다.</summary>
    public static ToolsFile Read(string path)
    {
        string json;

        try
        {
            json = File.ReadAllText(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new LauncherConfigException($"tools.json을 읽지 못했다 — {exception.Message}");
        }

        return Parse(json);
    }

    public static ToolsFile Parse(string json)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("format", out JsonElement format) || format.ValueKind != JsonValueKind.String
                || format.GetString() != Format)
            {
                throw new LauncherConfigException($"tools.json의 format이 {Format}이 아니다");
            }

            if (!root.TryGetProperty("owner", out JsonElement owner) || owner.ValueKind != JsonValueKind.String
                || !IsName(owner.GetString()))
            {
                throw new LauncherConfigException("tools.json의 owner가 없다");
            }

            if (!root.TryGetProperty("tools", out JsonElement tools) || tools.ValueKind != JsonValueKind.Array)
            {
                throw new LauncherConfigException("tools.json의 tools가 없다");
            }

            List<string> names = [];

            foreach (JsonElement tool in tools.EnumerateArray())
            {
                string? name = tool.ValueKind == JsonValueKind.String ? tool.GetString() : null;

                // 저장소의 이름은 폴더 이름과 주소의 조각으로 쓰인다 — 그 밖의 글자는 받지 않는다.
                if (!IsName(name) || names.Contains(name!))
                {
                    throw new LauncherConfigException($"tools.json의 tools에 쓸 수 없는 이름이 있다: {name}");
                }

                names.Add(name!);
            }

            string? guide = root.TryGetProperty("guide", out JsonElement guideElement) ? Https(guideElement, "guide") : null;
            Dictionary<string, string> guides = new(StringComparer.Ordinal);

            if (root.TryGetProperty("guides", out JsonElement guidesElement))
            {
                if (guidesElement.ValueKind != JsonValueKind.Object)
                {
                    throw new LauncherConfigException("tools.json의 guides가 툴 이름과 주소의 묶음이 아니다");
                }

                foreach (JsonProperty entry in guidesElement.EnumerateObject())
                {
                    if (!names.Contains(entry.Name))
                    {
                        throw new LauncherConfigException($"tools.json의 guides에 tools에 없는 툴이 있다: {entry.Name}");
                    }

                    guides[entry.Name] = Https(entry.Value, $"guides의 {entry.Name}");
                }
            }

            return new ToolsFile(owner.GetString()!, names, guide, guides, ParsePrograms(root, names), ParseRoles(root, names));
        }
        catch (JsonException exception)
        {
            throw new LauncherConfigException($"tools.json이 JSON이 아니다 — {exception.Message}");
        }
    }

    private static Dictionary<string, ProgramFile> ParsePrograms(JsonElement root, List<string> names)
    {
        Dictionary<string, ProgramFile> programs = new(StringComparer.Ordinal);

        if (!root.TryGetProperty("programs", out JsonElement element))
        {
            return programs;
        }

        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new LauncherConfigException("tools.json의 programs가 이름과 실행 파일의 묶음이 아니다");
        }

        foreach (JsonProperty entry in element.EnumerateObject())
        {
            // 이름은 자리 파일의 이름이 된다(<이름>.txt) — 폴더를 벗어나는 글자를 받지 않는다.
            if (!IsName(entry.Name) || entry.Name.Contains('.'))
            {
                throw new LauncherConfigException($"tools.json의 programs에 쓸 수 없는 이름이 있다: {entry.Name}");
            }

            string? tool = entry.Value.ValueKind == JsonValueKind.Object
                && entry.Value.TryGetProperty("tool", out JsonElement toolElement) && toolElement.ValueKind == JsonValueKind.String
                    ? toolElement.GetString()
                    : null;

            string? file = entry.Value.ValueKind == JsonValueKind.Object
                && entry.Value.TryGetProperty("file", out JsonElement fileElement) && fileElement.ValueKind == JsonValueKind.String
                    ? fileElement.GetString()
                    : null;

            if (tool is null || !names.Contains(tool))
            {
                throw new LauncherConfigException($"tools.json의 programs의 {entry.Name} — tools에 없는 툴이다: {tool}");
            }

            if (!IsInsideFolder(file))
            {
                throw new LauncherConfigException($"tools.json의 programs의 {entry.Name} — 깐 폴더 안의 파일이 아니다: {file}");
            }

            programs[entry.Name] = new ProgramFile(tool, file!);
        }

        return programs;
    }

    private static Dictionary<string, string> ParseRoles(JsonElement root, List<string> names)
    {
        Dictionary<string, string> roles = new(StringComparer.Ordinal);

        if (!root.TryGetProperty("roles", out JsonElement element))
        {
            return roles;
        }

        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new LauncherConfigException("tools.json의 roles가 일과 툴 이름의 묶음이 아니다");
        }

        foreach (JsonProperty entry in element.EnumerateObject())
        {
            string? tool = entry.Value.ValueKind == JsonValueKind.String ? entry.Value.GetString() : null;

            if (tool is null || !names.Contains(tool))
            {
                throw new LauncherConfigException($"tools.json의 roles의 {entry.Name} — tools에 없는 툴이다: {tool}");
            }

            roles[entry.Name] = tool;
        }

        return roles;
    }

    /// <summary>깐 폴더에서 본 파일의 자리인가 — 비었거나 폴더 밖을 가리키면(<c>..</c> · 절대 경로) 아니다.</summary>
    private static bool IsInsideFolder(string? file)
        => file is { Length: > 0 and <= 200 }
            && !Path.IsPathRooted(file)
            && !file.Contains(':')
            && !file.Split('/', '\\').Any(part => part is "" or "." or "..");

    /// <summary>브라우저로 여는 주소 — https만 받는다(다른 것은 설정의 잘못이다).</summary>
    private static string Https(JsonElement element, string what)
        => element.ValueKind == JsonValueKind.String
            && element.GetString() is { } url
            && Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)
            && uri.Scheme == Uri.UriSchemeHttps
                ? url
                : throw new LauncherConfigException($"tools.json의 {what}가 https 주소가 아니다");

    internal static bool IsName(string? name)
        => name is { Length: > 0 and <= 100 }
            && name is not ("." or "..")
            && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');
}

/// <summary>런처가 자리를 적어 주는 실행 파일 하나 — <paramref name="Tool"/>의 고른 판의 폴더에서 본 <paramref name="File"/>.</summary>
public sealed record ProgramFile(string Tool, string File);

public sealed class LauncherConfigException(string message) : Exception(message);
