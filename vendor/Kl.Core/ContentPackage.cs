using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text;

namespace Kl.Core;

public sealed record LibraryItem(ContentUnit Unit, string Id, int Count, long Bytes)
{
    public PlayerTemplate? Player { get; init; }
    public string FileName => $"{string.Concat(Unit.Name.EnumerateRunes().Take(40))}-{Id}.kedpack";
}

/// <summary>ked-content/1. ZIP의 항목 이름을 설치 경로로 사용하지 않는다.</summary>
internal static class ContentPackage
{
    private const string Format = "ked-content/1";
    private const string Header = "manifest.json";
    private const int MaxFiles = 4096;
    private const int MaxHeader = 2 * 1024 * 1024;
    private const long MaxBytes = 1024L * 1024 * 1024;
    internal const long MaxArchive = MaxBytes + 16 * 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private sealed record Part(string Path, long Size, string Sha256);
    private sealed record Manifest(string Format, string Target, Part[] Files);

    // 한 번에 한 파일만 읽는다. ZIP에 적힌 길이와 실제로 풀리는 길이를 모두 제한한다.
    internal static string Copy(Stream input, Stream output, long size)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[65536];
        int read;
        while ((read = input.Read(buffer)) != 0)
        {
            size -= read;
            if (size < 0) throw new InvalidDataException("파일이 예상보다 큽니다.");
            hash.AppendData(buffer, 0, read);
            output.Write(buffer, 0, read);
        }
        if (size != 0) throw new InvalidDataException("파일의 길이가 달라졌습니다.");
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    internal static void PackPlayer(PlayerTemplate template, Stream output)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(template, PlayerTemplate.Json);
        string target = template.Unit.Target;
        using var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
        using (var entry = zip.CreateEntry(target).Open()) entry.Write(bytes);
        var part = new Part(target, bytes.Length, Convert.ToHexStringLower(SHA256.HashData(bytes)));
        using var header = zip.CreateEntry(Header).Open();
        JsonSerializer.Serialize(header, new Manifest(Format, target, [part]), Json);
    }

    internal static void Pack(string root, ContentUnit unit, Stream output)
    {
        if (unit.IsPlayer)
        {
            PackPlayer(PlayerTemplate.Read(root, unit), output);
            return;
        }
        PackFiles(unit, unit.SourceFiles(root), path => File.OpenRead(ContentUnit.Resolve(root, path)), output);
    }

    internal static void PackFiles(ContentUnit unit, IEnumerable<string> source, Func<string, FileStream> open, Stream output)
    {
        unit.Validate();
        string[] paths = source.Take(MaxFiles + 1).Order(StringComparer.Ordinal).ToArray();
        if (paths.Length > MaxFiles) throw new InvalidDataException("한 패키지에는 파일을 4,096개까지 담을 수 있습니다.");
        unit.CheckFiles(paths);
        using var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
        List<Part> files = [];
        long remaining = MaxBytes;
        foreach (string path in paths)
        {
            using var input = open(path);
            long size = input.Length;
            if (size > remaining) throw new InvalidDataException("한 패키지에는 1 GiB까지 담을 수 있습니다.");
            remaining -= size;
            using var entry = zip.CreateEntry(path, CompressionLevel.Fastest).Open();
            files.Add(new(path, size, Copy(input, entry, size)));
        }
        using var header = zip.CreateEntry(Header).Open();
        JsonSerializer.Serialize(header, new Manifest(Format, unit.Target, [.. files]), Json);
    }

    private static MemoryStream ReadSmall(ZipArchiveEntry entry, int limit)
    {
        if (entry.Length > limit) throw new InvalidDataException("목차가 너무 큽니다.");
        var memory = new MemoryStream((int)entry.Length);
        using var input = entry.Open();
        Copy(input, memory, entry.Length);
        memory.Position = 0;
        return memory;
    }

    // 목록에서는 목차만 확인한다. 등록과 설치는 모든 파일을 다시 읽어 지문을 맞춘다.
    internal static LibraryItem Read(Stream input, bool verify, string? stage = null, LibraryItem? expected = null, Dictionary<string, string>? paths = null)
    {
        if (input.Length > MaxArchive) throw new InvalidDataException("패키지가 너무 큽니다.");
        using var zip = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
        if (zip.Entries.Count > MaxFiles + 1 || zip.GetEntry(Header) is not { } header)
            throw new InvalidDataException("패키지 목차가 없거나 파일 수가 너무 많습니다.");
        using var data = ReadSmall(header, MaxHeader);
        if (JsonSerializer.Deserialize<Manifest>(data, Json) is not { Format: Format, Files: { Length: > 0 } files } manifest ||
            files.Length + 1 != zip.Entries.Count || files.Any(f => f is null || f.Size < 0 || f.Size > MaxBytes ||
                f.Sha256 is not { Length: 64 } || !f.Sha256.All(char.IsAsciiHexDigit)))
            throw new InvalidDataException("지원하지 않는 형식이거나 잘못된 패키지 목차입니다.");
        var unit = new ContentUnit(manifest.Target);
        unit.Validate();
        unit.CheckFiles(files.Select(f => f.Path));
        long total = files.Sum(f => f.Size);
        if (total > MaxBytes) throw new InvalidDataException("패키지 크기가 1 GiB를 넘습니다.");
        string id = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(manifest, Json)));
        var item = new LibraryItem(unit, id, files.Length, total);
        if (unit.IsPlayer)
        {
            var entry = zip.GetEntry(unit.Target) ?? throw new InvalidDataException("Player 명세가 없습니다.");
            using var spec = ReadSmall(entry, PlayerTemplate.Limit);
            if (Convert.ToHexStringLower(SHA256.HashData(spec.ToArray())) != files[0].Sha256)
                throw new InvalidDataException("Player 명세 지문이 다릅니다.");
            item = item with { Player = PlayerTemplate.Read(spec, unit) };
        }
        if (expected != null && item != expected)
            throw new InvalidDataException("선택한 패키지가 바뀌었습니다. 목록을 다시 읽어 주세요.");

        foreach (Part file in files)
        {
            if (zip.GetEntry(file.Path) is not { } entry || entry.Length != file.Size ||
                (entry.ExternalAttributes >> 16 & 0xf000) == 0xa000)
                throw new InvalidDataException($"목차와 파일이 다릅니다. {file.Path}");
            paths?.Add(file.Path, file.Sha256);
            if (!verify) continue;
            if (unit.IsStory && file.Path.EndsWith(".vnstory.json", StringComparison.OrdinalIgnoreCase))
            {
                using var page = entry.Open();
                CastingPages.ReadPage(page, file.Path);
            }
            if (unit.IsStory && file.Path.EndsWith(KedProject.ManuscriptSuffix, StringComparison.OrdinalIgnoreCase))
            {
                using var story = ReadSmall(entry, 16 * 1024 * 1024);
                string[] pages = ContentUnit.StoryFiles(story);
                var actual = files.Select(f => f.Path).Where(p => p != file.Path).ToHashSet(StringComparer.Ordinal);
                if (pages.Length != actual.Count || !actual.SetEquals(pages.Select(p => unit.Target + "/" + p)))
                    throw new InvalidDataException("원고의 판 목록이 패키지와 다릅니다.");
            }
            using var source = entry.Open();
            using var destination = stage == null ? Stream.Null : CreatePart(stage, unit, file.Path);
            if (Copy(source, destination, file.Size) != file.Sha256)
                throw new InvalidDataException($"파일 지문이 다릅니다. {file.Path}");
        }

        return item;
    }

    // 그림 한 장만 읽고 실제 바이트, 목차 지문, PNG 크기를 확인한다.
    internal static byte[]? Preview(Stream input, LibraryItem item)
    {
        Dictionary<string, string> paths = [];
        Read(input, false, expected: item, paths: paths);
        string? name = paths.Keys.Where(k => k.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal).FirstOrDefault();
        if (name == null) return null;
        input.Position = 0;
        using var archive = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
        var entry = archive.GetEntry(name)!;
        if (entry.Length is < 33 or > 8388608) return null;
        using var source = entry.Open();
        using var buffer = new MemoryStream((int)entry.Length);
        if (Copy(source, buffer, entry.Length) != paths[name]) return null;
        var bytes = buffer.GetBuffer().AsSpan(0, (int)entry.Length);
        if (!bytes[..8].SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) ||
            !bytes[12..16].SequenceEqual("IHDR"u8)) return null;
        int width = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes[16..20]);
        int height = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes[20..24]);
        return width is > 0 and <= 4096 && height is > 0 and <= 4096 && width * height <= 10000000
            ? buffer.GetBuffer() : null;
    }

    private static Stream CreatePart(string stage, ContentUnit unit, string path)
    {
        string file = unit.IsFolder ? Path.Combine(stage, path[(unit.Target.Length + 1)..]) : stage;
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        return File.Open(file, FileMode.CreateNew, FileAccess.Write, FileShare.None);
    }
}
