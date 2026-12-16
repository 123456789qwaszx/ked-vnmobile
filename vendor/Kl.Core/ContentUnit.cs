using System.Text.Json;

namespace Kl.Core;

/// <summary>한 번에 복사할 파일 또는 폴더. 이름과 종류는 프로젝트 안의 자리에서만 얻는다.</summary>
public sealed record ContentUnit(string Target)
{
    public bool IsPlayer => Target.StartsWith("players/", StringComparison.Ordinal);
    internal bool IsStory => Target.StartsWith("stories/", StringComparison.Ordinal);
    internal bool IsPortrait => Target.StartsWith("assets/portraits/", StringComparison.Ordinal);
    internal bool IsFolder => IsStory || IsPortrait;

    public string Name => IsFolder ? Path.GetFileName(Target)
        : Target.StartsWith("motions/", StringComparison.Ordinal) ? Path.GetFileName(Target)[..^KedProject.MotionAuthoringSuffix.Length]
        : Path.GetFileNameWithoutExtension(Target);

    public string Kind => Target.Split('/') switch
    {
        ["players", _] => "Player 템플릿",
        ["stories", _] => "원고",
        ["motions", _] => "모션",
        ["assets", "portraits", _] => "인물",
        ["assets", "backgrounds", _] => "배경",
        ["assets", "cutin-panels", _] => "컷인",
        ["assets", "popups", _] => "팝업",
        ["assets", "emojis", _] => "이모지",
        ["assets", "audio", _] => "소리",
        _ => throw new InvalidDataException("지원하지 않는 에셋입니다."),
    };

    private static bool HasSuffix(string name, string suffix)
        => name.Length > suffix.Length && name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase);

    private static bool Supported(string target) => target.Split('/') switch
    {
        ["players", var name] => PlayerTemplate.ValidKey(name),
        ["stories", _] or ["assets", "portraits", _] => true,
        ["motions", var file] => HasSuffix(file, KedProject.MotionAuthoringSuffix),
        ["assets", "backgrounds" or "cutin-panels" or "popups" or "emojis", var file] => HasSuffix(file, ".png"),
        ["assets", "audio", var file] => HasSuffix(file, ".wav"),
        _ => false,
    };

    internal void Validate()
    {
        CheckPath(Target);
        if (!Supported(Target))
            throw new InvalidDataException("지원하지 않는 종류 또는 확장자입니다.");
    }

    // Windows에서 같은 자리를 가리키는 이름, 장치명, 드라이브와 대체 데이터 스트림도 거른다.
    internal static void CheckPath(string path)
    {
        if (string.IsNullOrEmpty(path) || path.Length > 768)
            throw new InvalidDataException("패키지 경로의 길이가 잘못되었습니다.");
        foreach (string part in path.Split('/'))
        {
            if (part.Length is 0 or > 255 || part.StartsWith('.') || part.EndsWith('.') || part.Trim() != part ||
                part.Any(char.IsControl) || part.IndexOfAny(['\\', ':', '*', '?', '"', '<', '>', '|']) >= 0 ||
                part.Split('.')[0].TrimEnd().ToUpperInvariant() is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" or
                    ['C', 'O', 'M', >= '0' and <= '9' or '¹' or '²' or '³'] or ['L', 'P', 'T', >= '0' and <= '9' or '¹' or '²' or '³'])
                throw new InvalidDataException("사용할 수 없는 패키지 경로입니다.");
        }
    }

    internal void CheckFiles(IEnumerable<string> files)
    {
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        int manuscripts = 0, faces = 0;
        foreach (string file in files)
        {
            CheckPath(file);
            if (!seen.Add(file))
                throw new InvalidDataException("같은 파일이 두 번 들어 있습니다.");
            if (!IsFolder && file == Target)
                continue;
            if (!file.StartsWith(Target + "/", StringComparison.Ordinal))
                throw new InvalidDataException("패키지 대상과 파일의 위치가 다릅니다.");
            switch (file[(Target.Length + 1)..].Split('/'))
            {
                case [var name] when IsStory && HasSuffix(name, KedProject.ManuscriptSuffix):
                    manuscripts++;
                    break;
                case ["story", var name] when IsStory && HasSuffix(name, ".vnstory.json"):
                case ["character.json"] when IsPortrait:
                    break;
                case [_, var name] when IsPortrait && HasSuffix(name, ".png"):
                    faces++;
                    break;
                default:
                    throw new InvalidDataException("이 패키지에 넣을 수 없는 파일입니다.");
            }
        }
        if (seen.Count == 0 || IsStory && manuscripts != 1 || IsPortrait && faces == 0)
            throw new InvalidDataException("원고 목차 한 개 또는 인물의 표정 그림이 필요합니다.");
    }

    internal static string[] StoryFiles(Stream input)
    {
        using JsonDocument document = JsonDocument.Parse(input);
        if (document.RootElement.ValueKind != JsonValueKind.Object ||
            !document.RootElement.TryGetProperty("files", out var files) || files.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("원고에서 판 목록을 찾지 못했습니다.");
        return files.EnumerateArray().Select(file =>
        {
            if (file.ValueKind != JsonValueKind.Object || !file.TryGetProperty("path", out var path) ||
                path.ValueKind != JsonValueKind.String)
                throw new InvalidDataException("원고의 판 경로가 잘못되었습니다.");
            string relative = path.GetString()!.Replace('\\', '/');
            CheckPath(relative);
            if (relative.Split('/') is not ["story", var name] || !HasSuffix(name, ".vnstory.json"))
                throw new InvalidDataException("story 폴더 바로 아래의 판만 지원합니다.");
            return relative;
        }).ToArray();
    }

    // 각 단계에서 링크를 거부한다. 아직 존재하지 않는 설치 폴더는 허용한다.
    internal static string Resolve(string root, string relative)
    {
        CheckPath(relative);
        string current = root;
        foreach (string part in relative.Split('/'))
        {
            current = Path.Combine(current, part);
            RejectLink(current);
        }
        return current;
    }

    internal static void RejectLink(string path)
    {
        if (new FileInfo(path).LinkTarget is not null || Path.Exists(path) && File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException($"링크 경로는 지원하지 않습니다. {Path.GetFileName(path)}");
    }

    internal static IEnumerable<ContentUnit> Discover(ProjectView project)
    {
        foreach (var story in project.Stories.Where(s => s.Manuscript != null))
            yield return new($"stories/{story.Name}");
        foreach (string kind in KedProject.AssetKindFolderNames.Append("motions").Append("players"))
        {
            string folder = kind is "motions" or "players" ? kind : $"assets/{kind}";
            string path = Resolve(project.Folder, folder);
            if (!Directory.Exists(path)) continue;
            var entries = kind == "portraits" ? Directory.EnumerateDirectories(path) : Directory.EnumerateFiles(path);
            foreach (string entry in entries.Order(StringComparer.OrdinalIgnoreCase))
            {
                string target = $"{folder}/{Path.GetFileName(entry)}";
                if (!Path.GetFileName(entry).StartsWith('.') && Supported(target))
                    yield return new(target);
            }
        }
    }

    internal IEnumerable<string> SourceFiles(string root)
    {
        Validate();
        string folder = Resolve(root, Target);
        if (!IsFolder)
        {
            yield return Target;
            yield break;
        }
        if (IsStory)
        {
            string[] manuscripts = Directory.GetFiles(folder, "*" + KedProject.ManuscriptSuffix);
            if (manuscripts.Length != 1)
                throw new InvalidDataException("원고 목차는 한 개여야 합니다.");
            RejectLink(manuscripts[0]);
            yield return Target + "/" + Path.GetFileName(manuscripts[0]);
            using var input = File.OpenRead(manuscripts[0]);
            foreach (string path in StoryFiles(input))
                yield return Target + "/" + path;
            yield break;
        }
        if (File.Exists(Path.Combine(folder, "character.json")))
            yield return Target + "/character.json";
        foreach (string pose in Directory.EnumerateDirectories(folder))
        {
            if (Path.GetFileName(pose).StartsWith('.')) continue;
            RejectLink(pose);
            foreach (string face in Directory.EnumerateFiles(pose))
                if (HasSuffix(face, ".png") && !Path.GetFileName(face).StartsWith('.'))
                    yield return $"{Target}/{Path.GetFileName(pose)}/{Path.GetFileName(face)}";
        }
    }
}
