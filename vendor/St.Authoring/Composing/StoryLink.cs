namespace St.Authoring.Composing;

/// <summary>
/// <b>이야기 잇기</b>(2026-12-09 — 런처로 받은 툴에는 명령줄이 없다 · ked-launcher 계획 §6.5 G3) — 이야기 폴더(Story Director의 프로젝트가 든 곳)와
/// 유니티의 게임 폴더로 연출 층 폴더 <c>&lt;이야기&gt;/staging</c>과 그 짝(<see cref="ComposeSettings"/>)을 짓는다. 명령줄의
/// <c>st compose &lt;연출 층&gt; --out &lt;게임 폴더&gt;</c>가 짓는 짝과 같다 — 연출 층 폴더에서 본 상대 경로로 적는다. 합치기는 짝을 지은 뒤 그 폴더를 열 때 돈다.
///
/// <b>프로젝트 안의 이야기(<see cref="ProjectFolder"/>)는 이을 것이 없다</b> — 게임 폴더와 모션 파일을 비워 두면 연출 층 폴더만 세우고 짝은 적지 않는다
/// (프로젝트의 <c>game/</c>에서 스스로 찾는다 — <see cref="ComposeSettings"/>). 적으면 지금처럼 적고 따른다.
/// </summary>
public static class StoryLink
{
    /// <summary>이야기 폴더 안의 연출 층 폴더 이름.</summary>
    public const string StagingFolderName = "staging";

    /// <summary>그 이야기의 연출 층 폴더.</summary>
    public static string StagingOf(string storyFolder) => Path.Combine(Path.GetFullPath(storyFolder), StagingFolderName);

    /// <summary>열린 폴더가 이야기의 연출 층(<c>staging</c>)이면 그 이야기 폴더 — 아니면 null.</summary>
    public static string? StoryOf(string openFolder)
    {
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(openFolder));
        return string.Equals(Path.GetFileName(full), StagingFolderName, StringComparison.OrdinalIgnoreCase) ? Path.GetDirectoryName(full) : null;
    }

    /// <summary>
    /// 잇기 전에 본다 — 막는 까닭, 없으면 null. 대사 층(<c>exported/yarn</c> — 짝이 이미 다른 자리를 적었으면 그 자리)이 있어야 하고, 게임 폴더는 있는
    /// 폴더이며 이야기 폴더 밖이어야 한다(대사 층 · 연출 층 곁에 게임 yarn을 쓰면 층이 섞인다). 모션 파일은 있는 파일이어야 한다.
    /// 프로젝트 안의 이야기는 게임 폴더를 비워도 된다.
    /// </summary>
    public static string? Problem(string storyFolder, string gameFolder, IReadOnlyList<string> motionFiles)
    {
        ArgumentNullException.ThrowIfNull(motionFiles);

        if (string.IsNullOrWhiteSpace(storyFolder) || !Directory.Exists(storyFolder))
        {
            return "이야기 폴더를 고른다 — Story Director의 프로젝트가 든 폴더";
        }

        string story = Path.GetFullPath(storyFolder);
        string staging = StagingOf(story);
        string dialogue = Path.GetFullPath(Path.Combine(staging, DialogueOf(staging)));

        if (!Directory.Exists(dialogue))
        {
            return $"대사 층이 없다({dialogue}) — Story Director에서 이 이야기를 한 번 저장하면 생긴다";
        }

        // 프로젝트 안의 이야기는 게임 폴더를 적지 않아도 된다 — 프로젝트의 game/story/<이야기>다.
        bool decided = string.IsNullOrWhiteSpace(gameFolder) && ProjectStoryOf(story) is not null;

        if (!decided && (string.IsNullOrWhiteSpace(gameFolder) || !Directory.Exists(gameFolder)))
        {
            return "게임 폴더를 고른다 — 유니티 프로젝트의 Assets/Dialogue/Story 아래 이 이야기의 폴더";
        }

        if (!decided && IsInside(Path.GetFullPath(gameFolder), story))
        {
            return "게임 폴더가 이야기 폴더 안에 있다 — 유니티 프로젝트의 폴더를 고른다";
        }

        return motionFiles.FirstOrDefault(file => string.IsNullOrWhiteSpace(file) || !File.Exists(file)) is { } missing
            ? $"모션 파일이 없다 — {missing}"
            : null;
    }

    /// <summary>
    /// 짓는다 — 연출 층 폴더를 만들고 짝을 적는다(먼저 <see cref="Problem"/>을 본다). 짝이 이미 있으면 게임 폴더 · 모션 파일을 바꾸고 대사 층의 자리는 그대로 둔다.
    /// 게임 폴더를 비웠으면(프로젝트 안의 이야기) 적지 않는다 — 적을 것이 하나도 없으면 파일을 만들지 않는다.
    /// </summary>
    public static ComposeSettings Link(string storyFolder, string gameFolder, IReadOnlyList<string> motionFiles)
    {
        ArgumentNullException.ThrowIfNull(motionFiles);

        string staging = StagingOf(storyFolder);
        Directory.CreateDirectory(staging);

        ComposeSettings settings = new(
            DialogueOf(staging),
            string.IsNullOrWhiteSpace(gameFolder) ? null : ComposeSettings.Relative(staging, gameFolder),
            motionFiles.Count == 0 ? null : [.. motionFiles.Select(file => ComposeSettings.Relative(staging, file))]);
        settings.Save(staging);
        return settings;
    }

    /// <summary>
    /// 그 이야기 폴더가 프로젝트 안의 이야기(<c>&lt;프로젝트&gt;/stories/&lt;이야기&gt;</c>)면 그 이야기 — 게임 폴더와 모션 파일을 적지 않아도 된다.
    /// 프로젝트 밖이거나 경로로 읽지 못하는 글이면 null.
    /// </summary>
    public static ProjectStory? ProjectStoryOf(string? storyFolder)
    {
        if (string.IsNullOrWhiteSpace(storyFolder))
        {
            return null;
        }

        try
        {
            return ProjectFolder.StoryOf(StagingOf(storyFolder));
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or IOException)
        {
            return null;
        }
    }

    // 짝이 적은 대사 층 — 없거나 읽지 못하면(다시 잇는 중이다) 이야기 폴더의 exported/yarn.
    private static string DialogueOf(string staging)
    {
        try
        {
            return ComposeSettings.Load(staging)?.Dialogue ?? ComposeSettings.DefaultDialogue;
        }
        catch (InvalidDataException)
        {
            return ComposeSettings.DefaultDialogue;
        }
    }

    private static bool IsInside(string folder, string root)
    {
        string relative = Path.GetRelativePath(root, folder);
        return relative == "." || (!Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            && !relative.StartsWith("../", StringComparison.Ordinal));
    }
}
