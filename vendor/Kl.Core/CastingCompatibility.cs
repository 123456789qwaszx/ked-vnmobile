using System.Security.Cryptography;
using System.Text.Json;

namespace Kl.Core;

// Director의 본문 파일과 내보낸 Yarn을 줄 ID로 대조한다. 아직 내보내지 않은 노드는 허용한다.
internal sealed class CastingPages
{
    private readonly Dictionary<string, string> _lines = new();
    private readonly Dictionary<string, List<string>> _nodes = new();
    internal string Revision { get; private set; } = "";
    internal string? Problem { get; private set; }

    internal static CastingPages Read(string folder, byte[] manifest)
    {
        var pages = new CastingPages();
        using var document = JsonDocument.Parse(manifest);
        if (!document.RootElement.TryGetProperty("files", out _)) return pages;
        foreach (var path in ContentUnit.StoryFiles(new MemoryStream(manifest)))
        {
            string file = ContentUnit.Resolve(folder, path);
            if (!File.Exists(file))
            {
                pages.Problem = $"원고 본문 누락 · {path} 파일을 복구한 뒤 다시 저장하세요.";
                break;
            }
            byte[] bytes = File.ReadAllBytes(file);
            pages.Revision += CastingFile.Hash(bytes);
            using var input = new MemoryStream(bytes);
            ReadPage(input, path, pages);
        }
        return pages;
    }

    internal static void ReadPage(Stream input, string path, CastingPages? pages = null)
    {
        try
        {
            using var page = JsonDocument.Parse(input);
            foreach (var node in page.RootElement.GetProperty("nodes").EnumerateArray())
            {
                if (!node.TryGetProperty("script", out var script)) continue;
                List<string> ids = [];
                if (pages != null && node.TryGetProperty("episodeMark", out var mark) && mark.ValueKind == JsonValueKind.String)
                    pages._nodes.TryAdd(mark.GetString()!, ids);
                string? primary = script.GetProperty("primaryLocale").GetString();
                var entries = script.GetProperty("locales").EnumerateArray()
                    .Single(l => l.GetProperty("locale").GetString() == primary).GetProperty("entries");
                foreach (var line in script.GetProperty("lines").EnumerateArray())
                {
                    if (line.TryGetProperty("retired", out var retired) && retired.GetBoolean()) continue;
                    string id = line.GetProperty("id").GetString() ?? "";
                    ids.Add(id);
                    var entry = entries.GetProperty(id);
                    string speaker = entry.TryGetProperty("speaker", out var s) ? s.GetString()?.Trim() ?? "" : "";
                    string text = entry.TryGetProperty("text", out var t) ? t.GetString()?.ReplaceLineEndings(" ").Trim() ?? "" : "";
                    if (id.Length == 0 || pages?._lines.TryAdd(id, speaker.Length == 0 ? text : $"{speaker}: {text}".TrimEnd()) == false)
                        throw new InvalidDataException($"원고 줄 ID가 비었거나 겹칩니다. {path} · {id}");
                }
            }
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new InvalidDataException($"원고 본문 형식을 확인하세요. {path}", e);
        }
    }

    internal string? Compare(string dialogue)
    {
        if (Problem != null || Revision.Length == 0 || !Directory.Exists(dialogue)) return Problem;
        foreach (string file in Directory.EnumerateFiles(dialogue, "*.yarn"))
        {
            ContentUnit.RejectLink(file);
            List<string>? expected = null;
            List<string> found = [];
            foreach (string row in File.ReadLines(file))
            {
                string line = row.TrimStart();
                if (line.StartsWith("title: ", StringComparison.Ordinal))
                {
                    _nodes.TryGetValue(line[7..].Trim(), out expected);
                    found.Clear();
                }
                if (line == "===" && expected != null && !expected.SequenceEqual(found))
                    return $"원고와 내보낸 줄 순서가 다릅니다 · {Path.GetFileName(file)} · 시나리오 편집에서 다시 저장하세요.";
                int tag = line.LastIndexOf(" #line:", StringComparison.Ordinal);
                if (tag < 0 || line.StartsWith("//", StringComparison.Ordinal)) continue;
                string id = line[(tag + 7)..].Trim();
                found.Add(id);
                // Director가 본문에 넣은 Yarn 이스케이프만 되돌린다.
                string content = line[..tag].Trim().Replace(@"\<\<", "<<").Replace(@"\>\>", ">>")
                    .Replace(@"\/\/", "//").Replace(@"\#", "#").Replace(@"\\", @"\");
                if (!_lines.TryGetValue(id, out var text) || content != text)
                    return $"원고와 내보낸 대사가 다릅니다 · {id} · 시나리오 편집에서 다시 저장하세요.";
            }
        }
        return null;
    }
}

// 같은 위치의 다른 패키지는 기존 경로를 건드리지 않고 독립된 프로젝트 키를 준다.
internal static class CastingLibrary
{
    internal static ContentUnit Alternate(LibraryItem item)
    {
        string path = item.Unit.Target;
        int end = item.Unit.IsFolder ? path.Length : path.LastIndexOf('.');
        return new(path.Insert(end, "_" + item.Id[..8]));
    }

    internal static bool Matches(string project, Dictionary<string, string> files, Dictionary<string, string> hashes)
    {
        foreach (var (path, expected) in files)
        {
            if (!hashes.TryGetValue(path, out string? hash))
            {
                string local = ContentUnit.Resolve(project, path);
                if (!File.Exists(local)) return false;
                using var input = File.OpenRead(local);
                hashes[path] = hash = Convert.ToHexStringLower(SHA256.HashData(input));
            }
            if (hash != expected) return false;
        }
        return true;
    }
}

internal static class CastingMedia
{
    // 확장자를 바꾼 파일과 잘린 헤더는 설치 전에 거절한다. 실제 디코딩은 Player가 맡는다.
    internal static void Check(string root, CastingOption option)
    {
        using var input = File.OpenRead(ContentUnit.Resolve(root, option.Path));
        CheckHeader(input, option.Kind == CastingKind.Music, option.Path);
    }

    internal static void CheckHeader(Stream input, bool audio, string name)
    {
        Span<byte> header = stackalloc byte[24];
        bool valid = input.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) == header.Length &&
            (audio
                ? header[..4].SequenceEqual("RIFF"u8) && header[8..12].SequenceEqual("WAVE"u8) && input.Length >= 44
                : header[..8].SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })
                    && header[12..16].SequenceEqual("IHDR"u8)
                    && System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(header[16..]) > 0
                    && System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(header[20..]) > 0);
        if (!valid) throw new InvalidDataException($"에셋의 파일 형식을 확인하세요 · {name}");
    }
}
