using System.Text.Json;

namespace Kl.Core;

/// <summary>플랫폼 하나의 꾸러미 — 릴리스에 붙은 zip과 그것을 푼 폴더에서 열 파일.</summary>
public sealed record ReleasePackage(string Asset, string Run, string? Sha256);

/// <summary>이 판이 런타임의 어느 부품을 어느 커밋에서 떴나 — 툴끼리 짝이 맞는지 보는 재료다(<see cref="PinCheck"/>).</summary>
public sealed record ReleasePin(string Repo, string Part, string Commit);

public enum ManifestProblem
{
    None,

    /// <summary>꼴이 틀렸다 — 그 릴리스는 없는 것으로 본다.</summary>
    Invalid,

    /// <summary>이 런처보다 새 형식이다 — 런처를 새 판으로 바꿔야 읽는다.</summary>
    NewerFormat,
}

public sealed record ManifestRead(ReleaseManifest? Manifest, ManifestProblem Problem, string? Reason);

/// <summary>
/// 릴리스마다 붙는 설명 파일 <c>release.json</c>(<c>ked-release/1</c> — docs/SPEC.md §1.2).
/// 런처가 툴에 대해 아는 것은 이 파일이 전부다.
/// </summary>
public sealed record ReleaseManifest(
    string Tool,
    string Name,
    string? Summary,
    ToolVersion Version,
    IReadOnlyDictionary<string, ReleasePackage> Packages,
    IReadOnlyList<ReleasePin> Pins,
    IReadOnlyList<string> Reads,
    IReadOnlyList<string> Writes)
{
    public bool CanCreateStory { get; init; }

    public const string FormatFamily = "ked-release/";

    public const int FormatVersion = 1;

    /// <summary>
    /// 읽고 거절한다. <paramref name="expectedTool"/> · <paramref name="expectedVersion"/>은 이 파일이 붙어 있던 자리
    /// (저장소 · 태그 · 폴더 이름)가 말하는 것이다 — 파일이 다른 말을 하면 믿지 않는다.
    /// </summary>
    public static ManifestRead Parse(string json, string expectedTool, ToolVersion expectedVersion)
    {
        JsonDocument document;

        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException exception)
        {
            return Invalid($"JSON이 아니다 — {exception.Message}");
        }

        using (document)
        {
            JsonElement root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object)
            {
                return Invalid("맨 위가 객체가 아니다");
            }

            string? format = Text(root, "format");

            if (format is null
                || !format.StartsWith(FormatFamily, StringComparison.Ordinal)
                || !int.TryParse(format.AsSpan(FormatFamily.Length), out int formatVersion)
                || formatVersion < 1)
            {
                return Invalid($"format이 {FormatFamily}<수>가 아니다");
            }

            if (formatVersion > FormatVersion)
            {
                return new ManifestRead(null, ManifestProblem.NewerFormat, $"{format} — 이 런처는 {FormatFamily}{FormatVersion}까지 읽는다");
            }

            if (Text(root, "tool") != expectedTool)
            {
                return Invalid($"tool이 {expectedTool}이 아니다");
            }

            if (!ToolVersion.TryParse(Text(root, "version"), out ToolVersion version) || version != expectedVersion)
            {
                return Invalid($"version이 {expectedVersion}이 아니다");
            }

            if (Text(root, "name") is not { Length: > 0 } name)
            {
                return Invalid("name이 없다");
            }

            if (!root.TryGetProperty("packages", out JsonElement packagesElement) || packagesElement.ValueKind != JsonValueKind.Object)
            {
                return Invalid("packages가 없다");
            }

            Dictionary<string, ReleasePackage> packages = new(StringComparer.Ordinal);

            foreach (JsonProperty property in packagesElement.EnumerateObject())
            {
                if (property.Value.ValueKind != JsonValueKind.Object)
                {
                    return Invalid($"packages.{property.Name}이 객체가 아니다");
                }

                string? asset = Text(property.Value, "asset");
                string? run = Text(property.Value, "run");
                string? sha256 = Text(property.Value, "sha256");

                if (asset is null || !IsPlainFileName(asset))
                {
                    return Invalid($"packages.{property.Name}.asset이 파일 이름이 아니다");
                }

                if (run is null || !IsPathInside(run))
                {
                    return Invalid($"packages.{property.Name}.run이 푼 폴더 안의 파일이 아니다");
                }

                if (sha256 is not null && !(sha256.Length == 64 && sha256.All(char.IsAsciiHexDigit)))
                {
                    return Invalid($"packages.{property.Name}.sha256이 64자의 16진수가 아니다");
                }

                packages[property.Name] = new ReleasePackage(asset, run, sha256?.ToLowerInvariant());
            }

            if (packages.Count == 0)
            {
                return Invalid("packages가 비어 있다");
            }

            List<ReleasePin> pins = [];

            if (root.TryGetProperty("pins", out JsonElement pinsElement))
            {
                if (pinsElement.ValueKind != JsonValueKind.Array)
                {
                    return Invalid("pins가 배열이 아니다");
                }

                foreach (JsonElement pin in pinsElement.EnumerateArray())
                {
                    string? repo = pin.ValueKind == JsonValueKind.Object ? Text(pin, "repo") : null;
                    string? part = pin.ValueKind == JsonValueKind.Object ? Text(pin, "part") : null;
                    string? commit = pin.ValueKind == JsonValueKind.Object ? Text(pin, "commit") : null;

                    if (repo is not { Length: > 0 } || part is not { Length: > 0 }
                        || commit is null || commit.Length is < 7 or > 40 || !commit.All(char.IsAsciiHexDigit))
                    {
                        return Invalid("pins의 항목은 repo · part · commit(7자 이상의 16진수)이다");
                    }

                    pins.Add(new ReleasePin(repo, part, commit.ToLowerInvariant()));
                }
            }

            IReadOnlyList<string> reads = [];
            IReadOnlyList<string> writes = [];

            if (root.TryGetProperty("formats", out JsonElement formats) && formats.ValueKind == JsonValueKind.Object)
            {
                reads = Strings(formats, "reads");
                writes = Strings(formats, "writes");
            }

            return new ManifestRead(
                new ReleaseManifest(expectedTool, name, Text(root, "summary"), version, packages, pins, reads, writes)
                {
                    CanCreateStory = Strings(root, "capabilities").Contains("create-story/1"),
                },
                ManifestProblem.None,
                null);
        }
    }

    private static ManifestRead Invalid(string reason) => new(null, ManifestProblem.Invalid, reason);

    private static string? Text(JsonElement element, string name)
        => element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static IReadOnlyList<string> Strings(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out JsonElement array) || array.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return array.EnumerateArray()
            .Where(e => e.ValueKind == JsonValueKind.String)
            .Select(e => e.GetString()!)
            .ToList();
    }

    private static bool IsPlainFileName(string name)
        => name.Length > 0 && name is not ("." or "..") && name.IndexOfAny(['/', '\\', ':']) < 0;

    /// <summary>푼 폴더 안을 가리키는 상대 경로인가 — 절대 경로 · 드라이브 · <c>..</c>는 아니다.</summary>
    internal static bool IsPathInside(string path)
    {
        if (path.Length == 0 || path[0] is '/' or '\\' || path.Contains(':'))
        {
            return false;
        }

        string[] segments = path.Split('/', '\\');
        return segments.All(s => s.Length > 0 && s is not ("." or ".."));
    }
}
