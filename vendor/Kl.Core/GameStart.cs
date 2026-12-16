using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;

namespace Kl.Core;

// 런처와 배포용 시작 프로그램이 함께 쓰는 실행 규약. 로컬 설치 기록이나 셸을 사용하지 않는다.
internal static class GameStart
{
    public const string FileName = "start.json";
    public const string Format = "ked-start/1";

    public static ProcessStartInfo Prepare(string root)
    {
        static string Child(string parent, string name)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Length > 255 || name.StartsWith('.') || name.EndsWith('.') ||
                name.Trim() != name || name.Any(char.IsControl) || name.IndexOfAny(['/', '\\', ':', '*', '?', '"', '<', '>', '|']) >= 0)
                throw new InvalidDataException("배포 파일 이름을 확인하세요.");
            string path = Path.Combine(parent, name);
            if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidDataException("배포 폴더 안에 링크가 있습니다.");
            return path;
        }

        root = Path.GetFullPath(root);
        using var input = File.OpenRead(Child(root, FileName));
        if (input.Length > 8192) throw new InvalidDataException("시작 정보가 너무 큽니다.");
        using var document = JsonDocument.Parse(input);
        string Get(string key) => document.RootElement.GetProperty(key).GetString() ?? "";
        string id = Get("edition"), run = Get("player"), story = Get("story");
        if (Get("format") != Format || !Guid.TryParseExact(id, "N", out _) || !run.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("작품의 시작 정보가 잘못되었습니다.");
        string player = Child(root, "Player");
        string exe = Child(player, run);
        using var binary = File.OpenRead(exe);
        if (Convert.ToHexStringLower(SHA256.HashData(binary)) != Get("sha256"))
            throw new InvalidDataException("Player가 변경되었습니다. 배포본 전체를 다시 풀어 주세요.");
        string project = Child(Child(root, "Content"), id);
        _ = Child(project, "ked-project.json");
        string chapters = Child(Child(Child(project, "game"), "story"), story);
        if (!Directory.EnumerateFiles(chapters, "*.progression.json", SearchOption.AllDirectories).Any() ||
            !Directory.EnumerateFiles(chapters, "*.yarn", SearchOption.AllDirectories).Any())
            throw new InvalidDataException("재생할 이야기 파일이 없습니다.");
        return new ProcessStartInfo(exe)
        {
            WorkingDirectory = player,
            UseShellExecute = false,
            ArgumentList = { "--project", project, "--story", story }
        };
    }
}
