namespace Vn.Authoring.Chapters;

/// <summary>
/// 챕터 그래프의 배치 계산 — 깊이(depth) 기반. 챕터 그래프는 <b>위에서 아래로</b> 흐르는
/// 이야기이므로, 노드의 줄(높이)은 시작 에피소드에서 그 노드까지의 <b>가장 긴 경로</b>로
/// 정한다. 합류 노드(두 분기가 다시 만나는 곳)는 가장 깊은 부모보다 한 줄 아래에 서서
/// 간선이 위로 꺾이지 않는다.
///
/// 포트도 "선택지는 아래 · 들어오는 길은 위 가운데"이고, 연출 그래프도 위→아래로 흐르므로
/// 두 판의 방향이 같다.
///
/// <b>배치는 사람이 소유한다.</b> 챕터 그래프도 연출 그래프처럼 노드를 끌어 옮길 수 있다.
/// 자리의 주인은 <see cref="ChapterEpisode.X"/>·<see cref="ChapterEpisode.Y"/>이고
/// <c>ProjectEditor.MoveEpisode</c>가 고친다.
///
/// <b>그래서 이 계산은 「그리는 자리」가 아니라 「첫 자리」다.</b> [자동 정렬]이 쓴다 — 연출 그래프에 카드가 하나도 없을 때(있으면 그 모양을
/// 본뜬다 — <see cref="LayoutLikeBoard"/>). ⛔ 새로 세우는 카드 하나의 자리를 부모 아래로 제안하던 <c>SuggestPlacement</c>는 2026-11-18에
/// 「다음 에피소드」와 함께 걷혔다.
///
/// ⛔ 엑셀에서 들여온 챕터(X·Y가 전부 0이라 한 자리에 포개진다)에 한 번 심어 주던 <c>NeedsSeeding</c>은 2026-11-18에 걷혔다(old-shapes O9).
///
/// 자동으로 <b>다시</b> 계산하지 않는다. 사람이 옮긴 자리를 그리기가 덮으면, 옮긴 일이
/// 아무 일도 아니게 된다.
/// </summary>
public static class ChapterBranchPlanner
{
    /// <summary>같은 깊이의 옆 카드 간격. 카드 폭(190)보다 넉넉해 간선이 보인다.</summary>
    public const double SiblingSpacing = 220;

    /// <summary>깊이 한 칸의 높이. 카드 높이(74) 아래로 선택지 포트와 간선 라벨이 지나갈 틈을 둔다.</summary>
    public const double DepthSpacing = 170;

    /// <summary>
    /// 시작 에피소드에서 각 에피소드까지의 깊이(가장 긴 경로). 도달할 수 없는 노드는
    /// 사전에 없다. 순환이 있어도 멈춘다 — 깊이는 노드 수를 넘을 수 없기 때문이다.
    /// </summary>
    public static IReadOnlyDictionary<string, int> Depths(ChapterGraphModel model)
    {
        ArgumentNullException.ThrowIfNull(model);

        var depths = new Dictionary<string, int>(StringComparer.Ordinal);

        if (model.StartEpisode is not { } start)
        {
            return depths;
        }

        depths[start.EpisodeId] = 0;

        // 벨만-포드식 이완. 깊이 상한 = 노드 수 - 1 이므로 순환이 있어도 그 이상 자라지 않는다.
        int cap = model.Episodes.Count;
        bool changed = true;

        for (int pass = 0; changed && pass < cap; pass++)
        {
            changed = false;

            foreach (ChapterEdge edge in model.Edges)
            {
                if (!depths.TryGetValue(edge.FromEpisodeId, out int fromDepth))
                {
                    continue;
                }

                int candidate = fromDepth + 1;

                if (candidate >= cap)
                {
                    continue; // 순환 가드
                }

                if (!depths.TryGetValue(edge.ToEpisodeId, out int current) || candidate > current)
                {
                    depths[edge.ToEpisodeId] = candidate;
                    changed = true;
                }
            }
        }

        return depths;
    }

    /// <summary>
    /// 화면 배치 전체 — 원점 (0,0) 기준. 줄 = 깊이, 줄 안 순서 = 에피소드를 적은 순서(사람이 정한
    /// 유일한 순서). 간선이 없어 깊이가 없는 노드는 맨 아래 줄에 따로 세운다 — 이미 로
    /// 보고되는 것을 겹쳐 숨기지 않는다.
    /// </summary>
    public static IReadOnlyDictionary<string, (double X, double Y)> Layout(ChapterGraphModel model)
    {
        ArgumentNullException.ThrowIfNull(model);

        IReadOnlyDictionary<string, int> depths = Depths(model);
        var positions = new Dictionary<string, (double X, double Y)>(StringComparer.Ordinal);

        int deepest = 0;

        foreach (IGrouping<int, ChapterEpisode> row in model.Episodes
                     .Where(episode => depths.ContainsKey(episode.EpisodeId))
                     .GroupBy(episode => depths[episode.EpisodeId]))
        {
            int slot = 0;

            foreach (ChapterEpisode episode in row) // Episodes는 적은 순서다
            {
                positions[episode.EpisodeId] = (slot * SiblingSpacing, row.Key * DepthSpacing);
                deepest = Math.Max(deepest, row.Key);
                slot++;
            }
        }

        // 고아(간선 없음 = 도달 불가) — 그래프 아래에 한 줄로.
        int orphanSlot = 0;
        double orphanY = (deepest + 2) * DepthSpacing;

        foreach (ChapterEpisode episode in model.Episodes
                     .Where(episode => !depths.ContainsKey(episode.EpisodeId)))
        {
            positions[episode.EpisodeId] = (orphanSlot * SiblingSpacing, orphanY);
            orphanSlot++;
        }

        return positions;
    }

    /// <summary>
    /// <b>연출 그래프의 모양을 본뜬 배치</b> — 챕터 그래프의 [자동 정렬].
    ///
    /// 에피소드마다 그 카드가 연출 그래프(챕터의 판)에 선 자리를 챕터 그래프의 간격으로 줄인다 — 가로는 열 간격(연출
    /// <see cref="Graph.NodePlacement.Column"/> → 챕터 <see cref="SiblingSpacing"/>), 세로는 줄 간격(<see cref="Graph.NodePlacement.Row"/>
    /// → <see cref="DepthSpacing"/>). 왼위가 (0,0)이다. 줄인 자리에서 앞서 앉은 카드와 부딪치면(연출 그래프에서 카드를 바짝
    /// 붙여 놓았을 때) 오른쪽으로 비킨다 — 왼쪽에서 오른쪽 차례로 앉히므로 비켜도 좌우 순서는 연출 그래프 그대로다.
    ///
    /// <b>세로로 쌓은 카드는 세로로 선다</b>(2026-12-14 소유자 — 「대본탭 기준으로 수직이 되도록 에피소드들을 맞춰뒀는데, 이상하게 우측으로 쏠려서 정렬」).
    /// 연출 그래프에서 카드를 한 줄(400)보다 촘촘히 쌓으면 줄인 세로 거리가 부딪침 띠(<see cref="CollisionBand"/>)보다 짧아져, ⛔ 전에는 아래 카드가
    /// 위 카드와 「같은 줄」로 읽혀 오른쪽으로 비켰다 — 쌓은 카드마다 한 칸씩 밀려 사선이 됐다(카드 X가 조금씩 다르면 X 차례로 앉혀 지그재그까지).
    /// 이제 판의 왼쪽 끝이 <see cref="ColumnSnap"/> 안인 카드들은 한 <b>열</b>이다 — 열의 X는 열의 맨 왼쪽 카드의 것으로 맞추고, 열 안에서 위 카드보다
    /// 분명히 아래(<see cref="StackStep"/>)인 카드는 오른쪽이 아니라 <b>아래로</b> 비킨다. 열 차례로, 열 안은 위에서 아래로 앉힌다.
    ///
    /// 연출 그래프에 카드가 없는 에피소드는 맨 아래 줄에 따로 선다(<see cref="Layout"/>의 고아 줄과 같은 모양). 카드가 하나도
    /// 없으면 흐름 순서 배치(<see cref="Layout"/>)다.
    /// </summary>
    /// <param name="model">챕터.</param>
    /// <param name="boardPositions">에피소드 Id마다 그 카드가 연출 그래프에 선 자리(왼위).</param>
    public static IReadOnlyDictionary<string, (double X, double Y)> LayoutLikeBoard(
        ChapterGraphModel model, IReadOnlyDictionary<string, (double X, double Y)> boardPositions)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(boardPositions);

        List<ChapterEpisode> onBoard = model.Episodes
            .Where(episode => boardPositions.ContainsKey(episode.EpisodeId))
            .ToList();

        if (onBoard.Count == 0)
        {
            return Layout(model);
        }

        double left = onBoard.Min(episode => boardPositions[episode.EpisodeId].X);
        double top = onBoard.Min(episode => boardPositions[episode.EpisodeId].Y);
        var positions = new Dictionary<string, (double X, double Y)>(StringComparer.Ordinal);

        // 열 나누기 — 왼쪽부터, 열의 맨 왼쪽 카드에서 ColumnSnap 안이면 같은 열이다.
        var columns = new List<List<ChapterEpisode>>();
        double columnLeft = double.NegativeInfinity;

        foreach (ChapterEpisode episode in onBoard
                     .OrderBy(item => boardPositions[item.EpisodeId].X)
                     .ThenBy(item => boardPositions[item.EpisodeId].Y))
        {
            double boardX = boardPositions[episode.EpisodeId].X;

            if (columns.Count == 0 || boardX - columnLeft > ColumnSnap)
            {
                columns.Add([]);
                columnLeft = boardX;
            }

            columns[^1].Add(episode);
        }

        foreach (List<ChapterEpisode> column in columns)
        {
            double columnX = (boardPositions[column[0].EpisodeId].X - left) * BoardScaleX;
            (double BoardY, double Y)? above = null;

            foreach (ChapterEpisode episode in column.OrderBy(item => boardPositions[item.EpisodeId].Y))
            {
                double boardY = boardPositions[episode.EpisodeId].Y;
                double x = columnX;
                double y = (boardY - top) * BoardScaleY;

                // 판에서 위 카드보다 분명히 아래다 — 줄인 거리가 모자라면 아래로 비킨다(세로 순서와 열을 지킨다).
                if (above is { } over && boardY - over.BoardY >= StackStep && y < over.Y + CollisionBand)
                {
                    y = over.Y + CollisionBand;
                }

                while (CollisionAt(positions.Values, x, y) is { } hit)
                {
                    x = hit + SiblingSpacing;
                }

                positions[episode.EpisodeId] = (x, y);
                above = (boardY, y);
            }
        }

        // 연출 그래프에 카드가 없는 에피소드 — 그래프 아래에 한 줄로.
        double strayY = positions.Values.Max(place => place.Y) + (2 * DepthSpacing);
        int straySlot = 0;

        foreach (ChapterEpisode episode in model.Episodes.Where(item => !positions.ContainsKey(item.EpisodeId)))
        {
            positions[episode.EpisodeId] = (straySlot * SiblingSpacing, strayY);
            straySlot++;
        }

        return positions;
    }

    /// <summary>
    /// [대본] 판에 새로 선 카드의 챕터 그래프 자리. 같은 챕터에서 판 위로 가장 가까운 카드를 기준으로 삼아, 그 카드와의 거리를
    /// <see cref="LayoutLikeBoard"/>와 같은 배율로 줄여 그 카드의 에피소드 곁에 놓는다(부딪치면 오른쪽으로 비킨다). 기준 카드가
    /// 없으면(챕터의 첫 카드) 원점이다 — 판 좌표를 그대로 쓰면 챕터 그래프가 원점부터 그 자리까지를 다 잡고, 이미 정리한 챕터에
    /// 더한 카드는 혼자 멀리 떨어진다.
    /// </summary>
    /// <param name="card">새 카드의 판 자리.</param>
    /// <param name="neighbors">같은 챕터의 다른 카드들 — 판 자리와 그 에피소드의 챕터 그래프 자리.</param>
    public static (double X, double Y) PlaceLikeBoard(
        (double X, double Y) card,
        IReadOnlyCollection<((double X, double Y) Card, (double X, double Y) Episode)> neighbors)
    {
        ArgumentNullException.ThrowIfNull(neighbors);

        if (neighbors.Count == 0)
        {
            return (0, 0);
        }

        ((double X, double Y) anchorCard, (double X, double Y) anchorEpisode) = neighbors.MinBy(neighbor =>
            Math.Pow(neighbor.Card.X - card.X, 2) + Math.Pow(neighbor.Card.Y - card.Y, 2));

        double x = anchorEpisode.X + ((card.X - anchorCard.X) * BoardScaleX);
        double y = anchorEpisode.Y + ((card.Y - anchorCard.Y) * BoardScaleY);
        List<(double X, double Y)> taken = neighbors.Select(neighbor => neighbor.Episode).ToList();

        // 판에서 기준 카드의 바로 아래 · 위에 쌓았다 — 같은 열에 세우고 모자란 세로 거리는 위아래로 비킨다(자동 정렬과 같은 열 규칙 · 2026-12-14).
        // ⛔ 전에는 촘촘히 쌓은 카드가 기준 에피소드와 「같은 줄」로 읽혀 오른쪽으로 비켰다.
        if (Math.Abs(card.X - anchorCard.X) <= ColumnSnap && Math.Abs(card.Y - anchorCard.Y) >= StackStep)
        {
            x = anchorEpisode.X;
            y = card.Y > anchorCard.Y
                ? Math.Max(y, anchorEpisode.Y + CollisionBand)
                : Math.Min(y, anchorEpisode.Y - CollisionBand);
        }

        while (CollisionAt(taken, x, y) is { } hit)
        {
            x = hit + SiblingSpacing;
        }

        return (Math.Round(x, 2), Math.Round(y, 2));
    }

    /// <summary>연출 그래프의 열 간격을 챕터 그래프의 옆 카드 간격으로.</summary>
    private const double BoardScaleX = SiblingSpacing / Graph.NodePlacement.Column;

    /// <summary>연출 그래프의 줄 간격을 챕터 그래프의 깊이 한 칸으로.</summary>
    private const double BoardScaleY = DepthSpacing / Graph.NodePlacement.Row;

    /// <summary>세로로 이만큼 안이면 같은 줄로 보고 가로로 비킨다 — 카드 높이(74)에 틈을 둔 값. 한 열에 쌓은 카드의 세로 간격도 이만큼이다.</summary>
    private const double CollisionBand = 120;

    /// <summary>
    /// 연출 그래프에서 카드 왼쪽 끝이 이만큼 안이면 한 열이다 — 판 카드의 가장 작은 폭(<see cref="Graph.NodePlacement.CardWidth"/>). 세로로 쌓으며 조금씩
    /// 어긋난 카드도 한 열로 곧게 선다.
    /// </summary>
    private const double ColumnSnap = Graph.NodePlacement.CardWidth;

    /// <summary>한 열 안에서 위 카드보다 이만큼 아래면 「쌓은」 카드다 — 그보다 가까우면 나란히 놓은 것으로 보고 예전처럼 오른쪽으로 비킨다.</summary>
    private const double StackStep = 100;

    /// <summary>
    /// 간격이 이만큼 모자란 것까지는 부딪친 것으로 치지 않는다. 비킨 자리(이웃 X + 간격)를 다시 재면 소수점 오차로 간격이 아주 조금
    /// 모자라게 나오는데, 그것을 부딪침으로 치면 같은 이웃에 다시 부딪쳐 같은 자리로 비키기를 끝없이 되풀이한다. 이만큼을 남기면
    /// 비킬 때마다 X가 적어도 이만큼 커지므로 반드시 끝난다.
    /// </summary>
    private const double CollisionSlack = 0.01;

    /// <summary>(x, y)에 앉으면 부딪치는 카드가 있으면 그 카드의 X(가장 오른쪽 것), 없으면 null.</summary>
    private static double? CollisionAt(IEnumerable<(double X, double Y)> placed, double x, double y)
    {
        double? hit = null;

        foreach ((double otherX, double otherY) in placed)
        {
            if (Math.Abs(otherX - x) < SiblingSpacing - CollisionSlack && Math.Abs(otherY - y) < CollisionBand &&
                (hit is null || otherX > hit))
            {
                hit = otherX;
            }
        }

        return hit;
    }
}
