using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Kl.Core;

/// <summary>프로젝트 안의 이야기 하나 — <c>stories/&lt;이야기&gt;</c>. 이름은 폴더 이름이다.
/// 원고와 대사, 연출, 재생 데이터의 존재만 확인한다. 각 파일의 내용은 해당 툴이 검사한다.</summary>
public sealed record ProjectStory(string Name, string Folder, IReadOnlyList<string> Manuscripts, bool HasStaging, bool HasGame, bool HasDialogue = false)
{
    public string? Manuscript => Manuscripts.Count == 1 ? Manuscripts[0] : null;
    public bool CanStage => HasStaging || HasDialogue;
}

/// <summary>프로젝트 폴더를 읽은 모습(docs/SPEC.md §8.4) — 화면은 이것을 그린다.</summary>
/// <param name="Name">프로젝트 파일의 <c>name</c> — 없으면 폴더 이름.</param>
/// <param name="Player">프로젝트가 맞춘 플레이어의 판(<c>player</c> 칸 — "0.1") — 적지 않았으면 <c>null</c>.</param>
/// <param name="Stories">이야기 — 이름 순.</param>
/// <param name="MotionFiles">어휘 몸짓 · 이모지의 저작본(<c>motions/*.motion-authoring.json</c>) — 이름 순.</param>
public sealed record ProjectView(string Folder, string Name, string? Player, IReadOnlyList<ProjectStory> Stories, IReadOnlyList<string> MotionFiles);

/// <summary>읽은 결과 — 읽었으면 <paramref name="Project"/>, 못 읽었으면 <paramref name="Problem"/>에 까닭.</summary>
public sealed record ProjectRead(ProjectView? Project, string? Problem)
{
    /// <summary>「견본 새로 받기」가 옛 견본을 옮겨 남긴 자리 — 그 밖에는 <c>null</c>.</summary>
    public string? Kept { get; init; }
}

/// <summary>
/// <b>프로젝트 폴더</b>(런타임 docs/PLAN_player.md §4) — 뿌리에 <c>ked-project.json</c>이 있는 폴더. 이야기는 <c>stories/&lt;이야기&gt;/</c>에,
/// 플레이어가 읽는 것은 <c>game/</c>에 있다. 이야기의 목록은 어디에도 적지 않는다 — <c>stories/</c> 아래의 폴더가 곧 목록이다.
/// 이 클래스는 틀과 견본을 만든다. 창고에서 꺼내는 일은 LauncherSession이 맡는다.
/// </summary>
public static class KedProject
{
    public const string FileName = "ked-project.json";

    public const string FormatPrefix = "ked-project/";

    /// <summary>이 런처가 아는 프로젝트 파일의 판.</summary>
    public const int KnownFormat = 1;

    public const string StoriesFolderName = "stories";

    public const string GameFolderName = "game";

    public const string GameStoryFolderName = "story";

    public const string MotionsFolderName = "motions";

    public const string StagingFolderName = "staging";

    /// <summary>사람이 넣는 그림이 든 곳 — 플레이어 0.2부터 읽는다(런타임 docs/PLAN_player.md §5.2).</summary>
    public const string AssetsFolderName = "assets";

    /// <summary><c>assets/</c> 아래의 종류 폴더 — 새 프로젝트에 빈 채로 세운다(배경 · 초상 · 이모지 · 컷인 판 · 팝업 · 소리 — 소리는 플레이어 0.3부터).</summary>
    public static readonly IReadOnlyList<string> AssetKindFolderNames = ["backgrounds", "portraits", "emojis", "cutin-panels", "popups", "audio"];

    public const string ManuscriptSuffix = ".vnproject.json";

    public const string MotionAuthoringSuffix = ".motion-authoring.json";

    internal const string ProgressionSuffix = ".progression.json";

    // 프로젝트를 복사할 때 두고 가는 것 — 플레이어와 툴이 주고받는 PC마다의 파일(런타임 docs/PLAN_player.md §5).
    private static readonly string[] PerMachineFiles = ["player.log", "player-request.json", "player.lock"];
    private const string TempSuffix = ".tmp";

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>그 폴더가 든 프로젝트 — 그 폴더에서 위로 올라가며 프로젝트 파일을 찾는다. 프로젝트 밖이면 <c>null</c>.</summary>
    public static string? Find(string folder)
    {
        try
        {
            for (string? current = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)); current is not null; current = Path.GetDirectoryName(current))
            {
                if (File.Exists(Path.Combine(current, FileName)))
                {
                    return current;
                }
            }
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            // 경로로 읽을 수 없는 글이다 — 프로젝트가 아니다.
        }

        return null;
    }

    /// <summary>프로젝트 폴더(뿌리)를 읽는다. 던지지 않는다 — 못 읽으면 까닭을 돌려준다.</summary>
    public static ProjectRead Read(string project)
    {
        string file = Path.Combine(project, FileName);
        string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(project));
        string? player = null;

        try
        {
            if (!File.Exists(file))
            {
                return new ProjectRead(null, $"프로젝트가 아니다 — {FileName}이 없다: {project}");
            }

            if (JsonNode.Parse(File.ReadAllText(file)) is not JsonObject root)
            {
                return new ProjectRead(null, $"{FileName}이 JSON 객체가 아니다");
            }

            if (root["format"]?.GetValueKind() != JsonValueKind.String
                || root["format"]!.GetValue<string>() is not { } format
                || !format.StartsWith(FormatPrefix, StringComparison.Ordinal)
                || !int.TryParse(format.AsSpan(FormatPrefix.Length), out int number))
            {
                return new ProjectRead(null, $"{FileName}의 format이 {FormatPrefix}{KnownFormat}이 아니다");
            }

            if (number > KnownFormat)
            {
                return new ProjectRead(null, $"이 프로젝트를 읽으려면 런처를 새 판으로 바꾼다({format})");
            }

            if (root["name"]?.GetValueKind() == JsonValueKind.String && root["name"]!.GetValue<string>() is { Length: > 0 } written)
            {
                name = written;
            }

            if (root["player"]?.GetValueKind() == JsonValueKind.String && root["player"]!.GetValue<string>() is { Length: > 0 } wanted)
            {
                player = wanted;
            }

            return new ProjectRead(new ProjectView(project, name, player, ReadStories(project), ReadMotionFiles(project)), null);
        }
        catch (JsonException exception)
        {
            return new ProjectRead(null, $"{FileName}이 JSON이 아니다 — {exception.Message}");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new ProjectRead(null, $"프로젝트 폴더를 읽지 못했다 — {exception.Message}");
        }
    }

    public static string? StoryProblem(ProjectView project, string name, bool existingFolder = false)
    {
        if (name.Length == 0 || !name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') ||
            name.ToUpperInvariant() is "CON" or "PRN" or "AUX" or "NUL" or
                ['C', 'O', 'M', >= '1' and <= '9'] or ['L', 'P', 'T', >= '1' and <= '9'])
        {
            return "영문, 숫자, 밑줄(_)로 사용 가능한 이야기 이름을 입력하세요.";
        }
        if (existingFolder)
        {
            if (project.Stories.FirstOrDefault(story => story.Name == name) is not { } story ||
                Path.Exists(Path.Combine(project.Folder, GameFolderName, GameStoryFolderName, name)))
            {
                return "이야기가 사라졌거나 이미 재생 데이터가 있습니다. 다른 이름으로 새 이야기를 만드세요.";
            }
            try
            {
                return Directory.EnumerateFileSystemEntries(story.Folder).Any()
                    ? "기존 파일을 보호하기 위해 비어 있는 이야기 폴더에만 원고를 만듭니다. 다른 이름으로 새 이야기를 만드세요." : null;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return error.Message;
            }
        }
        return project.Stories.Any(story => string.Equals(story.Name, name, StringComparison.OrdinalIgnoreCase))
            || Path.Exists(Path.Combine(project.Folder, StoriesFolderName, name))
            || Path.Exists(Path.Combine(project.Folder, GameFolderName, GameStoryFolderName, name))
            ? "이미 사용 중인 이름입니다. 다른 이름을 입력하세요." : null;
    }

    private static List<ProjectStory> ReadStories(string project)
    {
        string stories = Path.Combine(project, StoriesFolderName);
        List<ProjectStory> found = [];

        if (!Directory.Exists(stories))
        {
            return found;
        }

        foreach (string folder in Directory.GetDirectories(stories).Order(StringComparer.OrdinalIgnoreCase))
        {
            string name = Path.GetFileName(folder);

            if (name.StartsWith('.'))
            {
                continue;
            }

            string[] manuscripts = Directory.GetFiles(folder, "*" + ManuscriptSuffix)
                .Where(path => path.EndsWith(ManuscriptSuffix, StringComparison.OrdinalIgnoreCase))
                .Order(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            string dialogue = Path.Combine(folder, "exported", "yarn");
            string game = Path.Combine(project, GameFolderName, GameStoryFolderName, name);

            found.Add(new ProjectStory(
                name,
                folder,
                manuscripts,
                Directory.Exists(Path.Combine(folder, StagingFolderName)),
                Directory.Exists(game) && Directory.EnumerateFiles(game, "*" + ProgressionSuffix).Any(),
                Directory.Exists(dialogue) && Directory.EnumerateFiles(dialogue, "*.yarn").Any()));
        }

        return found;
    }

    private static List<string> ReadMotionFiles(string project)
    {
        string motions = Path.Combine(project, MotionsFolderName);

        return Directory.Exists(motions)
            ? [.. Directory.GetFiles(motions, "*" + MotionAuthoringSuffix)
                .Where(path => path.EndsWith(MotionAuthoringSuffix, StringComparison.OrdinalIgnoreCase))
                .Order(StringComparer.OrdinalIgnoreCase)]
            : [];
    }

    /// <summary>
    /// 빈 프로젝트의 틀을 세운다(docs/SPEC.md §8.5) — <c>ked-project.json</c> · <c>.gitignore</c> · <c>.gitattributes</c> · <c>stories/</c> · <c>game/</c> ·
    /// <c>assets/</c>와 그 아래의 종류 폴더 여섯(비어 있다).
    /// 이미 프로젝트이거나 그 이름의 것이 있으면 손대지 않고 까닭을 돌려준다. 이름은 폴더 이름이다.
    /// </summary>
    /// <param name="player">맞출 플레이어의 판("0.1") — 모르면 <c>null</c>(칸을 적지 않는다).</param>
    public static string? Create(string folder, string? player)
    {
        try
        {
            string project = Path.GetFullPath(folder);

            if (Find(project) is { } outer)
            {
                return outer == Path.TrimEndingDirectorySeparator(project)
                    ? "이미 프로젝트다 — 이 폴더에 ked-project.json이 있다"
                    : $"프로젝트 안에는 프로젝트를 만들지 않는다 — 바깥 폴더가 프로젝트다: {outer}";
            }

            foreach (string taken in new[] { StoriesFolderName, GameFolderName, AssetsFolderName, ".gitignore", ".gitattributes" })
            {
                if (Directory.Exists(Path.Combine(project, taken)) || File.Exists(Path.Combine(project, taken)))
                {
                    return $"이 폴더에 이미 {taken}이(가) 있다 — 빈 폴더를 고른다";
                }
            }

            Directory.CreateDirectory(Path.Combine(project, StoriesFolderName));
            Directory.CreateDirectory(Path.Combine(project, GameFolderName));

            foreach (string kind in AssetKindFolderNames)
            {
                Directory.CreateDirectory(Path.Combine(project, AssetsFolderName, kind));
            }

            JsonObject root = new()
            {
                ["format"] = FormatPrefix + KnownFormat,
                ["name"] = Path.GetFileName(Path.TrimEndingDirectorySeparator(project)),
            };

            if (player is not null)
            {
                root["player"] = player;
            }

            JsonSerializerOptions options = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

            File.WriteAllText(Path.Combine(project, FileName), root.ToJsonString(options).ReplaceLineEndings("\n") + "\n", Utf8);
            File.WriteAllText(Path.Combine(project, ".gitignore"), GitIgnore, Utf8);
            File.WriteAllText(Path.Combine(project, ".gitattributes"), GitAttributes, Utf8);
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return exception.Message;
        }
    }

    /// <summary>
    /// 견본 프로젝트를 복사한다(docs/SPEC.md §8.5) — <paramref name="source"/>(깐 플레이어 곁의 견본)를 <paramref name="destination"/>에.
    /// 받는 폴더가 이미 있으면 손대지 않는다. PC마다의 파일(기록 · 요청 · 잠금 · 임시 파일)은 두고 간다. 못 하면 까닭을 돌려준다.
    /// </summary>
    public static string? CopySample(string source, string destination)
    {
        try
        {
            if (!File.Exists(Path.Combine(source, FileName)))
            {
                return $"견본이 없다 — {source}";
            }

            if (Directory.Exists(destination) || File.Exists(destination))
            {
                return $"이미 있다 — {destination}";
            }

            if (Find(Path.GetDirectoryName(Path.GetFullPath(destination)) ?? destination) is { } outer)
            {
                return $"프로젝트 안에는 받지 않는다 — {outer}";
            }

            // 빈 폴더도 옮긴다 — 폴더가 있다는 것이 뜻인 자리가 있다(연출 층 staging · 빈 stories).
            Directory.CreateDirectory(destination);

            foreach (string folder in Directory.GetDirectories(source, "*", SearchOption.AllDirectories))
            {
                Directory.CreateDirectory(Path.Combine(destination, Path.GetRelativePath(source, folder)));
            }

            foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(source, file);

                if (relative.EndsWith(TempSuffix, StringComparison.OrdinalIgnoreCase)
                    || PerMachineFiles.Contains(relative, StringComparer.OrdinalIgnoreCase))
                {
                    continue;
                }

                string target = Path.Combine(destination, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target);
            }

            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return exception.Message;
        }
    }

    // 견본 프로젝트(런타임 sample-project)의 것과 같다 — 툴이 쓰는 글은 LF이고, PC마다의 파일은 올리지 않는다.
    private const string GitIgnore =
        "# 플레이어와 툴이 주고받는 파일 — Git에 올리지 않는다.\n" +
        "# 기록(켤 때마다 새로 쓴다)\n" +
        "player.log\n" +
        "# 툴이 플레이어에게 보내는 요청\n" +
        "player-request.json\n" +
        "# 켜져 있음의 표시 — 플레이어가 도는 동안 쥔다\n" +
        "player.lock\n" +
        "# 툴이 한 번에 바꿔 쓰려고 잠깐 두는 파일\n" +
        "*.tmp\n";

    private const string GitAttributes =
        "# 툴이 쓰고 읽는 글은 줄 끝이 LF다 — 툴은 마지막으로 쓴 파일의 지문(바이트)을 적어 둔다.\n" +
        "*.yarn text eol=lf\n" +
        "*.json text eol=lf\n";
}
