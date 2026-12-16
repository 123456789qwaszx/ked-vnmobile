using System.Text.Json;

namespace Kl.Core;

public sealed record ProjectSource(string Id, string Target, Listing? Source)
{
    public bool Includes(string path) => path == Target || path.StartsWith(Target + "/", StringComparison.Ordinal);
}

public sealed partial class LauncherSession
{
    private sealed record Sources(string Format, ProjectSource[] Credits);
    private const string SourcesVersion = "ked-sources/1";
    private const int MaxSourcesBytes = 8 * 1024 * 1024;

    private static ProjectSource[] ReadSources(string root, out string? hash)
    {
        hash = null;
        ContentUnit.RejectLink(root);
        string file = ContentUnit.Resolve(root, "ked-sources.json");
        if (!File.Exists(file)) return [];
        using var input = File.OpenRead(file);
        if (input.Length > MaxSourcesBytes) throw new InvalidDataException("ked-sources.json이 너무 큽니다.");
        byte[] bytes = new byte[input.Length];
        input.ReadExactly(bytes);
        if (JsonSerializer.Deserialize<Sources>(bytes, MarketJson) is not { Format: SourcesVersion } list)
            throw new InvalidDataException("ked-sources.json 형식을 확인하세요.");
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        foreach (var part in list.Credits)
        {
            if (part == null || part.Id.Length != 64 || !part.Id.All(char.IsAsciiHexDigit) || !seen.Add(part.Target))
                throw new InvalidDataException("ked-sources.json의 패키지 번호와 중복 경로를 확인하세요.");
            new ContentUnit(part.Target).Validate();
            if (part.Source is { } info) ValidateListing(info);
        }
        hash = CastingFile.Hash(bytes);
        return list.Credits;
    }

    private static byte[] SourceBytes(IEnumerable<ProjectSource> credits)
    {
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new Sources(SourcesVersion, [.. credits]), MarketJson);
        if (bytes.Length > MaxSourcesBytes) throw new InvalidDataException("작품의 출처 목록이 너무 큽니다.");
        return bytes;
    }

    // 실제 복사한 경로로 기록한다. 별도 사본은 같은 이름의 다른 버전과 구별한다.
    private void TrackImports(string root, CastingBatch batch, IReadOnlyDictionary<string, LibraryItem> packages)
    {
        if (packages.Count == 0) return;
        var sources = ReadSources(root, out string? hash).ToDictionary(c => c.Target, StringComparer.OrdinalIgnoreCase);
        foreach (var (target, item) in packages)
        {
            string receipt = Receipt(item.Id);
            var info = File.Exists(receipt) ? ReadCredit(receipt, item.Id) : null;
            sources[target] = new(item.Id, target, info);
        }
        string pending = Path.Combine(batch.Root, "ked-sources.json");
        File.WriteAllBytes(pending, SourceBytes(sources.Values));
        batch.Add(pending, ContentUnit.Resolve(root, "ked-sources.json"), hash);
    }
}
