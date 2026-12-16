using Vn.Authoring.Chapters;
using Vn.Authoring.Model;

namespace Vn.Authoring.Graph;

/// <summary>
/// <b>새 카드가 연출 그래프에 설 자리</b> — 위에서 아래로 (D3 · 2026-10-29, <c>docs/design/two-graphs.md</c> §2.3).
///
/// 소유자: *"챕터 그래프처럼 위에서 아래로 진행시키도록 합니다 … 분기는 기존처럼 오른쪽으로 빠지도록."*
///
/// <list type="bullet">
/// <item><b>선택지로 가는 다음 에피소드</b>는 부모 카드의 <b>아래</b>에 선다. 그 자리가 차 있으면 오른쪽으로 비켜 선다.</item>
/// <item><b>분기로 다녀갈 카드</b>는 원본의 <b>오른쪽</b>에 선다(<see cref="BesideOf"/>). 그 자리가 차 있으면(이미 분기가
///   있으면) 같은 열의 <b>아래</b>로 비켜 선다 — 분기 카드들이 다녀오는 차례대로 위에서 아래로 쌓이고, 원본에서 나가는
///   선이 앞 분기 카드를 지나지 않는다(2026-10-29 · 한 줄에 분기 여럿).</item>
/// <item>부모가 없으면(시작 에피소드 · 들어오는 길이 없는 카드) 판의 맨 아래 카드 밑에, 판이 비었으면 원점에 선다.</item>
/// </list>
///
/// 2026-10-29까지는 왼→오였다 — 장면마다 한 줄을 받고 장면 안의 진행은 그 줄의 오른쪽으로 갔다(R7 P-4).
/// 그리고 에피소드를 만드는 길이 자리를 <b>에피소드를 넣기 전에</b> 물어서, 챕터 그래프에서 만든 새 카드는
/// 언제나 판 오른쪽 끝에 섰다(§6-1). 이제 부르는 쪽이 부모를 함께 준다.
///
/// <b>이미 선 카드는 안 옮긴다.</b> 자리는 사람이 끌어 정하는 것이다 — 여기서 정하는 것은 새로 서는
/// 카드의 첫 자리뿐이다. (판 전체를 다시 세우던 연출 그래프의 [자동 정렬]은 2026-10-29에 걷혔다 — 소유자:
/// *"자동 정렬과 필터가 있는데, 둘다 필요없으니 지워주십시오."*)
/// 2026-12-04에 사람이 누르는 단추로 되살렸다 — AI가 쓴 프로젝트는 카드가 한 자리에 포개져 온다(<see cref="BoardArrange"/>).
/// </summary>
public static class NodePlacement
{
    /// <summary>옆 카드까지의 거리 — 카드 너비(<see cref="CardWidth"/>)에, 칩 오른쪽으로 내려가는 레인의 자리를 더한 값.</summary>
    public const double Column = 320;

    /// <summary>[대본] 판 카드의 기본 폭. 사람이 넓힌 카드(<see cref="NodeLayout.Width"/>)는 그만큼 옆 자리를 더 차지한다.</summary>
    public const double CardWidth = 210;

    /// <summary>[대본] 판 카드 글 칸의 기본 높이. 사람이 늘린 카드(<see cref="NodeLayout.WritingHeight"/>)는 그만큼 아래 자리를 더 차지한다.</summary>
    public const double WritingHeight = 88;

    /// <summary>
    /// 아래 카드까지의 거리 — 카드(글 칸을 품어 대개 150~220, D4) + 그 아래 선택지 칩 셋(약 140) + 도착 접점과 여백.
    /// </summary>
    public const double Row = 400;

    /// <summary>
    /// 그 에피소드의 카드가 설 자리 — 부모(챕터의 간선에서 찾는다 — 들어오는 길의 출발 중 카드가 선 가장 아래 것)의 아래, 부모가 없으면
    /// 판의 맨 아래 카드 밑. ⛔ 에피소드와 간선을 한 변경으로 만들던 「다음 에피소드」(<c>AddNextEpisode</c>)가 부모를 직접 주던 인자는
    /// 2026-11-18에 그 명령과 함께 걷혔다(에피소드는 길 없이 선다).
    /// </summary>
    public static (double X, double Y) For(StoryProject project, string chapterId, string episodeId)
    {
        ArgumentNullException.ThrowIfNull(project);

        if (EpisodeNaming.BoardOf(project, chapterId) is not { } board)
        {
            return (0, 0);
        }

        if (ParentCard(project, chapterId, episodeId) is { } parent)
        {
            return FirstFree(board, parent.Layout.X, parent.Layout.Y + Row + ExtraHeight(parent));
        }

        List<DialogueNode> cards = board.Nodes.OfType<DialogueNode>().ToList();

        return cards.Count == 0
            ? (0, 0)
            : FirstFree(board, cards.Min(card => card.Layout.X), cards.Max(card => card.Layout.Y + ExtraHeight(card)) + Row);
    }

    /// <summary>
    /// 그 장면에 들어올 카드의 자리 — 그 장면 카드들 가운데 맨 아래 것의 밑(장면 틀 안). 장면에 카드가 없으면 판의 맨 아래 카드 밑, 판이 비었으면
    /// 원점. 다른 챕터에서 옮겨 오는 에피소드(길이 모두 끊겨 부모가 없다)가 쓴다(2026-11-26). 카드가 판에 들기 <b>전에</b> 묻는다.
    /// </summary>
    public static (double X, double Y) InScene(StoryProject project, string chapterId, string sceneId)
    {
        ArgumentNullException.ThrowIfNull(project);

        if (EpisodeNaming.BoardOf(project, chapterId) is not { } board)
        {
            return (0, 0);
        }

        List<DialogueNode> members = project.Chapters
            .FirstOrDefault(item => string.Equals(item.ChapterId, chapterId, StringComparison.Ordinal))?.Episodes
            .Where(episode => string.Equals(episode.SceneId, sceneId, StringComparison.Ordinal))
            .Select(episode => EpisodeNaming.CardFor(project, chapterId, episode.EpisodeId))
            .OfType<DialogueNode>()
            .ToList() ?? [];
        List<DialogueNode> cards = members.Count > 0 ? members : board.Nodes.OfType<DialogueNode>().ToList();

        return cards.Count == 0
            ? (0, 0)
            : FirstFree(board, cards.Min(card => card.Layout.X), cards.Max(card => card.Layout.Y + ExtraHeight(card)) + Row);
    }

    /// <summary>
    /// 원본의 오른쪽 — 분기로 다녀갈 카드의 자리. 차 있으면 같은 열의 아래로 비켜 선다.
    ///
    /// 2026-10-29까지는 더 오른쪽으로 비켰다 — 분기가 둘이면 둘째 카드가 첫째의 오른쪽에 서서, 원본에서 둘째로 가는
    /// 선이 첫째 카드를 가로질렀다.
    /// </summary>
    public static (double X, double Y) BesideOf(StoryFile board, StoryNode source)
    {
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(source);

        double x = source.Layout.X + Column + ExtraWidth(source);
        double y = source.Layout.Y;

        while (Occupied(board, x, y))
        {
            y += Row;
        }

        return (x, y);
    }

    /// <summary>
    /// 부모 카드 — 들어오는 간선의 출발 중 카드가 선 것 가운데 <b>가장 아래</b> 것이다.
    /// 합류하는 에피소드는 가장 깊은 부모의 밑에 서야 그 부모의 레인이 위로 거슬러 오르지 않는다
    /// (챕터 그래프의 깊이 규칙과 같다 — <see cref="ChapterBranchPlanner.Depths"/>).
    /// </summary>
    private static DialogueNode? ParentCard(StoryProject project, string chapterId, string episodeId)
    {
        ChapterDocument? chapter = project.Chapters.FirstOrDefault(item =>
            string.Equals(item.ChapterId, chapterId, StringComparison.Ordinal));

        return chapter?.Edges
            .Where(edge => string.Equals(edge.ToEpisodeId, episodeId, StringComparison.Ordinal) &&
                           !string.Equals(edge.FromEpisodeId, episodeId, StringComparison.Ordinal))
            .Select(edge => EpisodeNaming.CardFor(project, chapterId, edge.FromEpisodeId))
            .Where(card => card is not null)
            .MaxBy(card => card!.Layout.Y);
    }

    /// <summary>그 자리에 카드가 있으면 한 칸씩 오른쪽으로 — 겹치지만 않으면 된다.</summary>
    private static (double X, double Y) FirstFree(StoryFile board, double x, double y)
    {
        while (Occupied(board, x, y))
        {
            x += Column;
        }

        return (x, y);
    }

    /// <summary>그 자리(한 칸 반경)에 이미 카드가 섰는가 — 넓히거나 늘린 카드는 그만큼 오른쪽 · 아래 자리도 차지한다.</summary>
    private static bool Occupied(StoryFile board, double x, double y) =>
        board.Nodes.OfType<DialogueNode>().Any(card =>
            x > card.Layout.X - (Column / 2) &&
            x < card.Layout.X + ExtraWidth(card) + (Column / 2) &&
            y > card.Layout.Y - (Row / 2) &&
            y < card.Layout.Y + ExtraHeight(card) + (Row / 2));

    /// <summary>기본 폭보다 넓힌 만큼.</summary>
    private static double ExtraWidth(StoryNode card) =>
        card.Layout.Width is { } width ? Math.Max(0, width - CardWidth) : 0;

    /// <summary>글 칸을 기본 높이보다 늘린 만큼.</summary>
    private static double ExtraHeight(StoryNode card) =>
        card.Layout.WritingHeight is { } height ? Math.Max(0, height - WritingHeight) : 0;
}
