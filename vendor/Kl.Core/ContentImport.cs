namespace Kl.Core;

/// <summary>원본 파일과 작품에 들어갈 이름을 분리한다. 원본의 이름이나 위치는 바꾸지 않는다.</summary>
public sealed record ContentImport(string FilePath, string Kind, string Name)
{
    public static IReadOnlyList<string> Kinds(string path)
    {
        if (path.EndsWith(KedProject.ManuscriptSuffix, StringComparison.OrdinalIgnoreCase)) return ["원고"];
        return Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".png" => ["배경", "인물", "컷인", "팝업", "이모지"],
            ".wav" => ["소리"],
            _ => [],
        };
    }

    public static string SuggestName(string path)
    {
        var file = Path.GetFileName(path);
        var stem = file.EndsWith(KedProject.ManuscriptSuffix, StringComparison.OrdinalIgnoreCase)
            ? file[..^KedProject.ManuscriptSuffix.Length] : Path.GetFileNameWithoutExtension(file);
        var name = new string(stem.Select(c => Valid(c) ? c : '_').Take(80).ToArray()).Trim('.', '_');
        if (name.Length == 0) return "asset";
        try { ContentUnit.CheckPath(name); return name; }
        catch (InvalidDataException) { return "_" + name; }
    }

    private static bool Valid(char c) => char.IsLetterOrDigit(c) || c is '_' or '-' or '.';

    public string? Problem()
    {
        if (!Kinds(FilePath).Contains(Kind)) return "PNG 그림, WAV 소리 또는 Story Director 원고(.vnproject.json)를 선택하세요.";
        if (Name.Length is 0 or > 80 || !Name.All(Valid)) return "저장 이름은 1~80자의 문자, 숫자, 밑줄, 마침표, 붙임표로 입력하세요.";
        try { ContentUnit.CheckPath(Name); }
        catch (InvalidDataException) { return "파일에 사용할 수 없는 이름입니다. 저장 이름을 바꾸세요."; }
        return null;
    }

    internal void Pack(Stream output)
    {
        if (Problem() is { } problem) throw new InvalidDataException(problem);
        string file = Path.GetFullPath(FilePath);
        string root = Path.GetDirectoryName(file)!;
        ContentUnit.RejectLink(root);
        ContentUnit.RejectLink(file);
        ContentUnit unit = new(Kind switch
        {
            "원고" => $"stories/{Name}",
            "인물" => $"assets/portraits/{Name}",
            "배경" => $"assets/backgrounds/{Name}.png",
            "컷인" => $"assets/cutin-panels/{Name}.png",
            "팝업" => $"assets/popups/{Name}.png",
            "이모지" => $"assets/emojis/{Name}.png",
            "소리" => $"assets/audio/{Name}.wav",
            _ => throw new InvalidDataException("지원하지 않는 종류입니다."),
        });
        string main = unit.IsStory ? $"{unit.Target}/{Name}{KedProject.ManuscriptSuffix}"
            : unit.IsPortrait ? $"{unit.Target}/a/01.png" : unit.Target;
        List<string> paths = [main];
        using var input = File.OpenRead(file);
        if (unit.IsStory)
        {
            if (input.Length > 16 * 1024 * 1024) throw new InvalidDataException("원고 목차는 16 MiB까지 지원합니다.");
            foreach (string page in ContentUnit.StoryFiles(input))
                paths.Add($"{unit.Target}/{page}");
        }
        else
        {
            CastingMedia.CheckHeader(input, Kind == "소리", Path.GetFileName(file));
            if (input.Length < 33) throw new InvalidDataException("그림 파일이 잘렸습니다.");
        }
        input.Position = 0;
        // 선택한 목차와 그 안에 명시된 story/ 본문만 포함한다. 형제 파일이나 연출은 읽지 않는다.
        ContentPackage.PackFiles(unit, paths, path => path == main ? input
            : File.OpenRead(ContentUnit.Resolve(root, path[(unit.Target.Length + 1)..])), output);
    }
}

public sealed partial class LauncherSession
{
    public LibraryResult ImportContent(ContentImport content, Listing? listing = null)
        => Register(content.Pack, listing: listing);
}
