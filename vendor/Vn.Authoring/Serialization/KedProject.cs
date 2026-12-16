namespace Vn.Authoring.Serialization;

/// <summary>ked 프로젝트 안의 이야기 하나 — <c>&lt;ked 프로젝트&gt;/stories/&lt;이야기&gt;</c>(이 툴의 프로젝트 폴더가 곧 그 이야기 폴더다).</summary>
/// <param name="Project">ked 프로젝트(<c>ked-project.json</c>이 든 곳).</param>
/// <param name="Story">이야기의 이름 — <c>stories/</c> 아래의 폴더 이름. 게임 쪽 폴더의 이름도 이것이다.</param>
public sealed record KedStory(string Project, string Story)
{
    /// <summary>이 이야기의 게임 폴더 — 플레이어가 읽는 <c>&lt;ked 프로젝트&gt;/game/story/&lt;이야기&gt;</c>.</summary>
    public string GameFolder => Path.Combine(Project, KedProject.GameFolderName, KedProject.GameStoryFolderName, Story);

    /// <summary>게임 폴더를 ked 프로젝트에서 본 이름 — 화면에 보인다(<c>game/story/&lt;이야기&gt;</c>).</summary>
    public string GameLabel => $"{KedProject.GameFolderName}/{KedProject.GameStoryFolderName}/{Story}";

    /// <summary>이 이야기의 연출 층 — <c>&lt;ked 프로젝트&gt;/stories/&lt;이야기&gt;/staging</c>(ked-story-tools가 세우고 쓴다).</summary>
    public string StagingFolder => Path.Combine(Project, KedProject.StoriesFolderName, Story, KedProject.StagingFolderName);

    /// <summary>
    /// 연출 층이 있는가 — 그 폴더가 있으면 있다(<c>compose.json</c>은 없어도 된다 — ked-story-tools와 같은 눈). 있으면 게임 Yarn의 주인은
    /// 합치기다: 이 툴은 대사 Yarn을 게임 폴더로 보내지 않는다.
    /// </summary>
    public bool HasStaging => Directory.Exists(StagingFolder);
}

/// <summary>
/// <b>ked 프로젝트</b>(런타임 docs/PLAN_player.md §4 · §6의 「프로젝트 폴더」) — 뿌리에 <c>ked-project.json</c>이 있는 폴더. 이야기의 원고 · 층은
/// <c>stories/&lt;이야기&gt;/</c>에, 플레이어가 읽는 것은 <c>game/</c>에 있다. 그 안의 이야기는 보낼 곳을 적지 않아도 된다 — 자리가 정해져
/// 있다(<see cref="ExportDestinations.PlaceOf"/>).
///
/// 이 툴에서 「프로젝트」는 이야기 하나(<c>*.vnproject.json</c>이 든 폴더 — <see cref="ProjectFolder"/>)라, 그 위의 것은 「ked 프로젝트」라 부른다.
/// ked 프로젝트 파일은 있는지만 본다 — 내용은 읽지 않고, 쓰지도 않는다. 짝: ked-story-tools의 <c>ProjectFolder</c>.
/// </summary>
public static class KedProject
{
    /// <summary>ked 프로젝트 파일 — 이것이 있는 폴더가 ked 프로젝트다.</summary>
    public const string FileName = "ked-project.json";

    /// <summary>이야기 폴더들이 든 곳.</summary>
    public const string StoriesFolderName = "stories";

    /// <summary>플레이어가 읽는 곳.</summary>
    public const string GameFolderName = "game";

    /// <summary><c>game/</c> 안의 이야기 폴더들이 든 곳.</summary>
    public const string GameStoryFolderName = "story";

    /// <summary>이야기 폴더 안의 연출 층.</summary>
    public const string StagingFolderName = "staging";

    /// <summary>그 폴더가 든 ked 프로젝트 — 그 폴더에서 위로 올라가며 ked 프로젝트 파일을 찾는다. ked 프로젝트 밖이면 null.</summary>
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
    /// 그 프로젝트(manifest)가 ked 프로젝트 안의 이야기(<c>&lt;ked 프로젝트&gt;/stories/&lt;이야기&gt;/*.vnproject.json</c>)면 그 이야기 — 아니면 null.
    /// ked 프로젝트 안이라도 이 꼴이 아닌 자리의 프로젝트는 지금까지와 같다(보낼 곳을 적어야 한다).
    /// </summary>
    public static KedStory? StoryOf(string manifestPath)
    {
        ArgumentNullException.ThrowIfNull(manifestPath);

        string storyFolder = Path.GetDirectoryName(Path.GetFullPath(manifestPath))!;

        if (Find(storyFolder) is not { } work)
        {
            return null;
        }

        string[] parts = Path.GetRelativePath(work, storyFolder)
            .Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);

        return parts.Length == 2 && string.Equals(parts[0], StoriesFolderName, StringComparison.OrdinalIgnoreCase)
            ? new KedStory(work, parts[1])
            : null;
    }
}
