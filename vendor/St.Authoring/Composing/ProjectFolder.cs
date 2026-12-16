namespace St.Authoring.Composing;

/// <summary>프로젝트 안의 이야기 하나 — <c>&lt;프로젝트&gt;/stories/&lt;이야기&gt;</c>.</summary>
/// <param name="Project">프로젝트 폴더(<c>ked-project.json</c>이 든 곳).</param>
/// <param name="Story">이야기의 이름 — <c>stories/</c> 아래의 폴더 이름. 게임 쪽 폴더의 이름도 이것이다.</param>
public sealed record ProjectStory(string Project, string Story)
{
    /// <summary>이 이야기의 게임 폴더 — 플레이어가 읽는 <c>&lt;프로젝트&gt;/game/story/&lt;이야기&gt;</c>.</summary>
    public string GameFolder => Path.Combine(ProjectFolder.GameFolder(Project), ProjectFolder.GameStoryFolderName, Story);

    /// <summary>게임 폴더를 프로젝트에서 본 이름 — 화면에 보인다(<c>game/story/&lt;이야기&gt;</c>).</summary>
    public string GameLabel => $"{ProjectFolder.GameFolderName}/{ProjectFolder.GameStoryFolderName}/{Story}";
}

/// <summary>
/// <b>프로젝트 폴더</b>(런타임 docs/PLAN_player.md §4 · §6) — 뿌리에 <c>ked-project.json</c>이 있는 폴더. 이야기의 원고 · 층은
/// <c>stories/&lt;이야기&gt;/</c>에, 플레이어가 읽는 것은 <c>game/</c>에 있다. 그 안에서 연 연출 층은 게임 폴더와 모션 파일의 자리를
/// 적지 않아도 된다 — 자리가 정해져 있다(<see cref="ComposeSettings"/>).
///
/// 프로젝트 파일은 있는지만 본다 — 내용은 읽지 않고, 쓰지도 않는다.
/// </summary>
public static class ProjectFolder
{
    /// <summary>프로젝트 파일 — 이것이 있는 폴더가 프로젝트다.</summary>
    public const string FileName = "ked-project.json";

    /// <summary>이야기 폴더들이 든 곳.</summary>
    public const string StoriesFolderName = "stories";

    /// <summary>플레이어가 읽는 곳.</summary>
    public const string GameFolderName = "game";

    /// <summary><c>game/</c> 안의 이야기 폴더들이 든 곳.</summary>
    public const string GameStoryFolderName = "story";

    /// <summary>어휘 몸짓 — <c>game/</c> 바로 아래의 하나.</summary>
    public const string MotionsFileName = "motions.json";

    /// <summary>더 읽는 모션(이야기마다의 샷 모션) — <c>game/</c> 아래 어디든.</summary>
    public const string MoreMotionsSuffix = ".motions.json";

    /// <summary>그 폴더가 든 프로젝트 — 그 폴더에서 위로 올라가며 프로젝트 파일을 찾는다. 프로젝트 밖이면 null.</summary>
    public static string? Find(string folder)
    {
        ArgumentNullException.ThrowIfNull(folder);

        for (string? current = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)); current is not null; current = Path.GetDirectoryName(current))
        {
            if (File.Exists(Path.Combine(current, FileName)))
            {
                return current;
            }
        }

        return null;
    }

    /// <summary>
    /// 그 연출 층 폴더가 프로젝트 안의 이야기의 것(<c>&lt;프로젝트&gt;/stories/&lt;이야기&gt;/staging</c>)이면 그 이야기 — 아니면 null.
    /// 프로젝트 안이라도 이 꼴이 아닌 폴더는 지금까지와 같다(짝을 적어야 한다).
    /// </summary>
    public static ProjectStory? StoryOf(string stagingFolder)
    {
        ArgumentNullException.ThrowIfNull(stagingFolder);

        if (Find(stagingFolder) is not { } project)
        {
            return null;
        }

        string[] parts = Path.GetRelativePath(project, Path.GetFullPath(stagingFolder))
            .Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);

        return parts.Length == 3
            && string.Equals(parts[0], StoriesFolderName, StringComparison.OrdinalIgnoreCase)
            && string.Equals(parts[2], StoryLink.StagingFolderName, StringComparison.OrdinalIgnoreCase)
                ? new ProjectStory(project, parts[1])
                : null;
    }

    /// <summary>그 프로젝트의 <c>game/</c>.</summary>
    public static string GameFolder(string project) => Path.Combine(project, GameFolderName);

    /// <summary>
    /// 그 프로젝트의 모션 파일 — 플레이어가 읽는 것을 읽는 차례로: <c>game/motions.json</c>(있으면)이 맨 앞, 이어서 <c>game/</c> 아래의
    /// <c>*.motions.json</c>(경로 순). 없으면 빈 목록.
    /// </summary>
    public static IReadOnlyList<string> MotionFiles(string project)
    {
        ArgumentNullException.ThrowIfNull(project);
        string game = GameFolder(project);

        if (!Directory.Exists(game))
        {
            return [];
        }

        List<string> files = [];
        string first = Path.Combine(game, MotionsFileName);

        if (File.Exists(first))
        {
            files.Add(first);
        }

        // 운영체제의 패턴은 느슨하게 잡을 때가 있다 — 끝을 한 번 더 본다(플레이어와 같다).
        files.AddRange(Directory.GetFiles(game, "*" + MoreMotionsSuffix, SearchOption.AllDirectories)
            .Where(path => path.EndsWith(MoreMotionsSuffix, StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal));
        return files;
    }
}
