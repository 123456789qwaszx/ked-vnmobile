namespace Kl.Core;

/// <summary>
/// 작업대의 툴 줄의 단추 하나(docs/SPEC.md §8.4) — 지금 작업대의 프로젝트로 맡은 툴을 연다.
/// </summary>
/// <param name="Role">맡은 일(<c>tools.json</c>의 <c>roles</c>) — <c>writer</c> · <c>assets</c> · <c>stager</c> · <c>rigger</c>.</param>
/// <param name="Label">단추의 이름 — 시나리오 편집 · 에셋 관리 · 연출 편집 · 모션 편집.</param>
/// <param name="Tool">맡은 툴(저장소 이름).</param>
/// <param name="Title">툴의 이름 — 깔린 판 · 받을 판의 것, 모르면 저장소 이름.</param>
/// <param name="Version">깔린 판(고른 판) — 깔리지 않았으면 <c>null</c>.</param>
/// <param name="Path">툴에 넘길 열 것 — <c>null</c>이면 인자 없이 연다.</param>
/// <param name="What">알림 줄에 적을 연 것의 이름(이야기 · 프로젝트 · 저작본).</param>
/// <param name="Problem">열지 않는 까닭(예: 연출할 이야기가 없다) — 열 수 있으면 <c>null</c>.</param>
public sealed record WorkbenchTool(string Role, string Label, string Tool, string Title, ToolVersion? Version, string? Path, string What, string? Problem)
{
    public bool Installed => Version is not null;

    /// <summary>단추 아래의 작은 글 — <c>Story Director · 0.8.1</c>, 깔리지 않았으면 받으러 가라는 말.</summary>
    public string Sub => Version is { } version ? $"{Title} · {version}" : $"{Title} · 설치 필요";
}

/// <summary>
/// 작업 중인 이야기의 재생 데이터와 안내 문구.
/// </summary>
/// <param name="Story">틀 이야기 — 이야기가 없으면 <c>null</c>.</param>
/// <param name="CanPlay">틀 것이 있다(<c>game/story/&lt;이야기&gt;</c>).</param>
/// <param name="Sub">단추 아래의 작은 글 — <c>플레이어 0.5.0 · dune_bazaar</c>, 틀 수 없으면 그 까닭.</param>
public sealed record WorkbenchPlay(string? Story, bool CanPlay, string Sub);

/// <summary>작업대 하나 — 프로젝트와 툴 줄(시나리오 편집 · 에셋 관리 · 연출 편집 · 모션 편집)과 「미리보기」.</summary>
public sealed record WorkbenchView(ProjectView Project, IReadOnlyList<WorkbenchTool> Tools, ProjectStory? Current, WorkbenchPlay Play)
{
    public bool Missing => Current is null && Project.Stories.Count > 0;

    public IReadOnlyList<string> Choices(string role) => role switch
    {
        ToolsFile.WriterRole => Current?.Manuscripts ?? [],
        ToolsFile.RiggerRole => Project.MotionFiles,
        _ => [],
    };

    /// <summary>제작 도구의 표시 순서와 이름. 화면에서는 이야기와 프로젝트로 나누어 배치한다.</summary>
    public static readonly IReadOnlyList<(string Role, string Label)> Order =
    [
        (ToolsFile.WriterRole, "시나리오 편집"),
        (ToolsFile.AssetsRole, "에셋 관리"),
        (ToolsFile.StagerRole, "연출 편집"),
        (ToolsFile.RiggerRole, "모션 편집"),
    ];

    /// <summary>
    /// 선택 기록이 없을 때만 고르는 첫 이야기 — 하나면 그것, 여럿이면 마지막에 튼 이야기(아직 있으면), 아니면 틀 수 있는 첫 이야기, 그도 없으면 첫 이야기.
    /// 이야기가 없으면 <c>null</c>.
    /// </summary>
    public static ProjectStory? FocusStory(ProjectView project, string? played)
        => project.Stories.Count switch
        {
            0 => null,
            1 => project.Stories[0],
            _ => project.Stories.FirstOrDefault(story => story.Name == played)
                ?? project.Stories.FirstOrDefault(story => story.HasGame)
                ?? project.Stories[0],
        };

    /// <summary>여러 파일 중 하나를 임의로 열지 않는다. 사용자가 파일을 고른 뒤에만 그 경로를 넘긴다.</summary>
    public static (string? Path, string What, string? Problem) Target(string role, ProjectView project, ProjectStory? focus)
        => role switch
        {
            ToolsFile.WriterRole or ToolsFile.StagerRole when focus is null && project.Stories.Count > 0
                => (null, project.Name, "작업할 이야기를 다시 선택하세요"),
            ToolsFile.WriterRole when focus is null => (null, project.Name, null),
            ToolsFile.WriterRole when focus.Manuscripts.Count > 1 => (null, focus.Name, "편집할 원고를 선택하세요"),
            ToolsFile.WriterRole => (focus.Manuscript, focus.Name, null),
            ToolsFile.StagerRole when focus is null => (null, project.Name, "시나리오 편집에서 이야기를 먼저 만드세요."),
            ToolsFile.StagerRole when !focus.CanStage => (null, focus.Name, "시나리오 편집에서 대사를 먼저 내보내세요."),
            ToolsFile.StagerRole => (focus.Folder, focus.Name, null),
            ToolsFile.RiggerRole when project.MotionFiles.Count > 1 => (null, project.Name, "모션 파일을 선택하세요"),
            ToolsFile.RiggerRole when project.MotionFiles.Count == 1
                => (project.MotionFiles[0], System.IO.Path.GetFileName(project.MotionFiles[0]), null),
            ToolsFile.RiggerRole => (null, "새 모션 파일을 motions 폴더에 저장하세요", null),
            _ => (project.Folder, project.Name, null),
        };
}
