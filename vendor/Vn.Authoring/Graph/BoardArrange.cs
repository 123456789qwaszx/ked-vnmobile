using Vn.Authoring.Chapters;
using Vn.Authoring.Flow;
using Vn.Authoring.Model;

namespace Vn.Authoring.Graph;

/// <summary>
/// [대본] 판 자동 정렬이 다시 세울 범위 — 챕터째(그 챕터의 모든 카드)와 장면째(그 장면의 카드와 그 카드들이 부르는 분기 카드).
/// 둘 다 비었으면 프로젝트 전체다(<see cref="Whole"/>).
/// </summary>
public sealed record BoardArrangeScope(
    IReadOnlyCollection<string> ChapterIds,
    IReadOnlyCollection<(string ChapterId, string SceneId)> Scenes)
{
    public static BoardArrangeScope Whole { get; } = new([], []);

    public bool IsWhole => ChapterIds.Count == 0 && Scenes.Count == 0;
}

/// <summary>자동 정렬의 결과 — 카드마다 새 자리(왼위)와, 카드가 다 들어가게 넓힌 판 크기(줄이지는 않는다).</summary>
public sealed record BoardArrangePlan(IReadOnlyDictionary<string, (double X, double Y)> Positions, BoardSize Board);

/// <summary>
/// <b>[대본] 판 자동 정렬</b>(2026-12-04 소유자 — 「AI를 활용해서 대본을 작성하고 나면 모든 프로젝트와 장면이 하나로 겹쳐져있는데, 그것을 자동으로
/// 정렬하는 기능이 시급합니다」). AI가 쓴 프로젝트는 카드 자리가 한데 포개져 오므로 사람이 누르는 단추 하나로 다시 세운다.
///
/// <list type="bullet">
/// <item><b>챕터는 왼쪽에서 오른쪽으로</b> 한 열씩, <b>장면은 그 열 안에서 위에서 아래로</b> 이야기 차례(<see cref="ChapterSceneGrouping.Of"/>)대로
///   쌓인다(소유자가 고름 — 「챕터는 가로, 장면은 세로」).</item>
/// <item>장면 안은 새 카드가 서는 규칙(<see cref="NodePlacement"/>)과 같은 모양이다 — 선택지로 가는 다음 에피소드는 <b>아래 줄</b>, 분기로 다녀갈 카드는
///   부르는 카드의 <b>오른쪽</b>에 위에서 아래로 쌓인다. 줄은 장면 입구에서 그 에피소드까지의 가장 긴 길(되돌아가는 길은 빼고)이고, 한 줄 안의 차례는
///   부모가 앞선 것 · 부모의 선택지 칸 차례 · 이야기 차례다. 줄은 장면에서 가장 넓은 줄의 가운데에 맞춘다.</item>
/// <item>장면에도 분기 카드에도 들지 않는 카드(부르는 카드가 없는 분기 카드 등)는 챕터째 정렬할 때 그 챕터 열의 맨 아래 한 줄에 선다.</item>
/// </list>
///
/// 자리는 원래 사람이 끌어 정하는 것이다(<see cref="NodePlacement"/> — 툴이 저절로 옮기지 않는다). 이 정렬도 사람이 단추를 눌렀을 때만 돌고, 한 번의
/// 변경(되돌리기 한 칸 — <see cref="Editing.ProjectEditor.ArrangeBoard"/>)이다. 카드가 차지하는 크기는 화면이 잰 값(선택지 칸까지 — 그릴 때만 안다)을
/// 받고, 화면에 없는 카드(숨긴 챕터 · 접은 장면)는 저장된 크기로 어림한다(<see cref="DefaultFootprint"/>). 손으로 꺾은 선 모양은 자리에서 옮긴 양이라
/// 카드를 따라간다(<see cref="EdgeShape"/>) — 건드리지 않는다.
/// </summary>
public static class BoardArrange
{
    /// <summary>한 줄 안의 옆 카드(분기 열까지 친 덩어리) 사이.</summary>
    public const double SiblingGap = 90;

    /// <summary>아래 줄까지의 틈 — 선택지 선 위의 문구 상자와 도착 접점이 지나갈 자리.</summary>
    public const double RowGap = 130;

    /// <summary>부르는 카드와 그 오른쪽 분기 카드 열 사이.</summary>
    public const double BranchGap = 90;

    /// <summary>분기 카드 열에서 위아래 카드 사이.</summary>
    public const double BranchStackGap = 60;

    /// <summary>위아래 장면 사이 — 두 장면 테두리와 아래 장면의 이름표 자리를 넉넉히.</summary>
    public const double SceneGap = 130;

    /// <summary>옆 챕터 열 사이 — 두 챕터 테두리(<c>ChapterFramePad</c>)에 틈을 더한 값.</summary>
    public const double ChapterGap = 260;

    /// <summary>판을 넓힐 때 맨 오른쪽 · 맨 아래 카드 바깥에 남기는 자리.</summary>
    public const double BoardMargin = 240;

    /// <summary>화면이 재지 못한 카드의 크기 — 저장된 폭 · 글 칸 높이로 어림한다(높이는 선택지 칸까지 넉넉히 잡은 값).</summary>
    public static (double Width, double Height) DefaultFootprint(DialogueNode card)
    {
        ArgumentNullException.ThrowIfNull(card);

        return (BoardSize.CardWidthOf(card), BoardSize.CardHeightOf(card));
    }

    /// <summary>
    /// 그 범위의 카드가 설 자리를 정한다. 프로젝트 전체면 <paramref name="origin"/>(판의 왼위 — 챕터 이름표가 들어갈 자리를 뺀 곳)에서 시작하고, 일부면
    /// 그 일부의 카드가 지금 선 자리의 왼위에서 시작한다(옆의 다른 챕터 · 장면은 그대로 둔다).
    /// </summary>
    /// <param name="footprint">카드가 판에서 차지하는 폭 · 높이(선택지 칸까지). 없으면 <see cref="DefaultFootprint"/>.</param>
    public static BoardArrangePlan Plan(
        StoryProject project,
        BoardArrangeScope scope,
        (double X, double Y) origin,
        Func<DialogueNode, (double Width, double Height)>? footprint = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(scope);

        Func<DialogueNode, (double Width, double Height)> measure = footprint ?? DefaultFootprint;
        var positions = new Dictionary<string, (double X, double Y)>(StringComparer.Ordinal);

        // 챕터째 — 열 하나씩, 왼쪽에서 오른쪽으로.
        var wholeIds = new HashSet<string>(
            scope.IsWhole ? project.Chapters.Select(item => item.ChapterId) : scope.ChapterIds,
            StringComparer.Ordinal);
        var columns = new List<Block>();

        foreach (ChapterDocument chapter in project.Chapters.Where(item => wholeIds.Contains(item.ChapterId)))
        {
            if (EpisodeNaming.BoardOf(project, chapter.ChapterId) is not { } board)
            {
                continue;
            }

            IReadOnlyList<ChapterScene> scenes = ChapterSceneGrouping.Of(chapter.ToGraphModel(chapter.ChapterId));
            Block column = ChapterColumn(project, chapter, board, scenes, measure, includeStrays: true);

            if (column.Places.Count > 0)
            {
                columns.Add(column);
            }
        }

        if (columns.Count > 0)
        {
            (double X, double Y) anchor = scope.IsWhole
                ? origin
                : TopLeftOf(project, columns.SelectMany(column => column.Places.Keys)) ?? origin;
            double x = anchor.X;

            foreach (Block column in columns)
            {
                column.PlaceInto(positions, x, anchor.Y);
                x += column.Width + ChapterGap;
            }
        }

        // 장면째 — 챕터마다 고른 장면들을 그 장면들이 지금 선 자리의 왼위에서 위에서 아래로.
        foreach (IGrouping<string, (string ChapterId, string SceneId)> group in scope.Scenes
                     .Where(scene => !wholeIds.Contains(scene.ChapterId))
                     .GroupBy(scene => scene.ChapterId, StringComparer.Ordinal))
        {
            if (project.Chapters.FirstOrDefault(item => string.Equals(item.ChapterId, group.Key, StringComparison.Ordinal)) is not { } chapter ||
                EpisodeNaming.BoardOf(project, chapter.ChapterId) is not { } board)
            {
                continue;
            }

            var wanted = new HashSet<string>(group.Select(scene => scene.SceneId), StringComparer.Ordinal);
            List<ChapterScene> scenes = ChapterSceneGrouping.Of(chapter.ToGraphModel(chapter.ChapterId))
                .Where(scene => wanted.Contains(scene.SceneId))
                .ToList();
            Block column = ChapterColumn(project, chapter, board, scenes, measure, includeStrays: false);

            if (column.Places.Count == 0)
            {
                continue;
            }

            (double X, double Y) anchor = TopLeftOf(project, column.Places.Keys) ?? origin;
            column.PlaceInto(positions, anchor.X, anchor.Y);
        }

        return new BoardArrangePlan(positions, GrownBoard(project, positions, measure));
    }

    /// <summary>
    /// 그 카드가 든 장면 — 에피소드 카드면 그 에피소드의 장면, 분기 카드면 부르는 카드를 거슬러 올라간 에피소드의 장면. 부르는 카드가 없는 분기 카드면 null이다.
    /// </summary>
    public static (string ChapterId, string SceneId)? SceneOf(StoryProject project, DialogueNode card)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(card);

        ChapterDocument chapter = EpisodeNaming.ChapterOf(project, card);
        StoryFile? board = EpisodeNaming.BoardOf(project, chapter.ChapterId);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        DialogueNode current = card;

        while (current.IsBranchCard)
        {
            if (board is null || !seen.Add(current.Id))
            {
                return null;
            }

            string target = current.Id;
            DialogueNode? caller = board.Nodes.OfType<DialogueNode>().FirstOrDefault(node =>
                !string.Equals(node.Id, target, StringComparison.Ordinal) &&
                NodeConnections.PortsOf(node, project).Any(port => string.Equals(port.TargetNodeId, target, StringComparison.Ordinal)));

            if (caller is null)
            {
                return null;
            }

            current = caller;
        }

        return EpisodeNaming.EpisodeFor(chapter, current) is { } episode ? (chapter.ChapterId, episode.SceneId) : null;
    }

    // ── 열 · 장면 · 카드 덩어리 ──────────────────────────────────────────────

    /// <summary>한 챕터의 열 — 장면 덩어리를 위에서 아래로 쌓고, 챕터째면 남은 카드를 맨 아래 한 줄에.</summary>
    private static Block ChapterColumn(
        StoryProject project,
        ChapterDocument chapter,
        StoryFile board,
        IReadOnlyList<ChapterScene> scenes,
        Func<DialogueNode, (double Width, double Height)> measure,
        bool includeStrays)
    {
        IReadOnlyDictionary<string, List<DialogueNode>> callees = BranchCallees(project, board);
        var claimed = new HashSet<string>(StringComparer.Ordinal);
        var column = new Block();
        double y = 0;

        foreach (ChapterScene scene in scenes)
        {
            Block block = SceneBlock(project, chapter, scene, callees, claimed, measure);

            if (block.Places.Count == 0)
            {
                continue;
            }

            column.Put(block, 0, y);
            y = column.Height + SceneGap;
        }

        if (!includeStrays)
        {
            return column;
        }

        var strays = new Block();
        double x = 0;

        // 에피소드 카드가 먼저다 — 그 카드가 부르는 분기 카드가 그 오른쪽에 붙는다.
        foreach (DialogueNode card in board.Nodes.OfType<DialogueNode>().OrderBy(node => node.IsBranchCard ? 1 : 0))
        {
            if (claimed.Contains(card.Id))
            {
                continue;
            }

            Block block = CardBlock(card, callees, claimed, measure);
            strays.Put(block, x, 0);
            x = strays.Width + SiblingGap;
        }

        if (strays.Places.Count > 0)
        {
            column.Put(strays, 0, y);
        }

        return column;
    }

    /// <summary>장면 하나 — 줄마다 카드 덩어리를 왼쪽에서 오른쪽으로 놓고, 줄을 가장 넓은 줄의 가운데에 맞춘다.</summary>
    private static Block SceneBlock(
        StoryProject project,
        ChapterDocument chapter,
        ChapterScene scene,
        IReadOnlyDictionary<string, List<DialogueNode>> callees,
        HashSet<string> claimed,
        Func<DialogueNode, (double Width, double Height)> measure)
    {
        // 이야기 차례(장면 묶음이 정한 차례 — 깊이 · 적은 차례) — 한 줄 안의 마지막 기준이다.
        var story = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (ChapterEpisode episode in scene.Episodes)
        {
            story.TryAdd(episode.EpisodeId, story.Count);
        }

        List<ChapterEdge> inner = chapter.Edges
            .Where(edge => story.ContainsKey(edge.FromEpisodeId) && story.ContainsKey(edge.ToEpisodeId) &&
                           !string.Equals(edge.FromEpisodeId, edge.ToEpisodeId, StringComparison.Ordinal))
            .ToList();

        // 부모의 선택지 칸 차례 — 같은 부모에서 나간 길은 그 칸 차례대로 왼쪽부터 선다.
        var slots = new Dictionary<(string From, string To), int>();
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (ChapterEdge edge in chapter.Edges)
        {
            int slot = counts.TryGetValue(edge.FromEpisodeId, out int count) ? count : 0;
            counts[edge.FromEpisodeId] = slot + 1;
            slots.TryAdd((edge.FromEpisodeId, edge.ToEpisodeId), slot);
        }

        Dictionary<string, int> depths = Depths(scene.RootEpisodeId, story, inner);
        int deepest = depths.Count == 0 ? -1 : depths.Values.Max();

        // 입구에서 닿지 않는 에피소드 — 맨 아래 한 줄에 이야기 차례로(겹쳐 숨기지 않는다).
        foreach (string episodeId in story.Keys.Where(id => !depths.ContainsKey(id)).ToList())
        {
            depths[episodeId] = deepest + 1;
        }

        var placed = new Dictionary<string, int>(StringComparer.Ordinal);
        var rows = new List<List<Block>>();

        foreach (int depth in depths.Values.Distinct().Order())
        {
            List<string> ids = story.Keys
                .Where(id => depths[id] == depth)
                .OrderBy(id => ParentKey(id, inner, placed, slots))
                .ThenBy(id => story[id])
                .ToList();
            var row = new List<Block>();

            foreach (string episodeId in ids)
            {
                placed[episodeId] = placed.Count;

                if (EpisodeNaming.CardFor(project, chapter.ChapterId, episodeId) is not { } card || claimed.Contains(card.Id))
                {
                    continue;
                }

                row.Add(CardBlock(card, callees, claimed, measure));
            }

            if (row.Count > 0)
            {
                rows.Add(row);
            }
        }

        var block = new Block();

        if (rows.Count == 0)
        {
            return block;
        }

        double sceneWidth = rows.Max(item => RowWidth(item));
        double y = 0;

        foreach (List<Block> row in rows)
        {
            double x = (sceneWidth - RowWidth(row)) / 2;
            double height = 0;

            foreach (Block item in row)
            {
                block.Put(item, x, y);
                x += item.Width + SiblingGap;
                height = Math.Max(height, item.Height);
            }

            y += height + RowGap;
        }

        return block;
    }

    /// <summary>카드 하나와 그 카드가 부르는 분기 카드들 — 분기 카드는 오른쪽 한 열에 위에서 아래로(분기 카드가 또 부르면 그 오른쪽으로).</summary>
    private static Block CardBlock(
        DialogueNode card,
        IReadOnlyDictionary<string, List<DialogueNode>> callees,
        HashSet<string> claimed,
        Func<DialogueNode, (double Width, double Height)> measure)
    {
        claimed.Add(card.Id);

        (double width, double height) = measure(card);
        var block = new Block { Width = width, Height = height };
        block.Places[card.Id] = (0, 0);

        if (!callees.TryGetValue(card.Id, out List<DialogueNode>? called))
        {
            return block;
        }

        double x = width + BranchGap;
        double y = 0;

        foreach (DialogueNode callee in called)
        {
            if (claimed.Contains(callee.Id))
            {
                continue; // 앞서 다른 카드가 불러 이미 섰다 — 한 카드는 한 자리
            }

            Block inner = CardBlock(callee, callees, claimed, measure);
            block.Put(inner, x, y);
            y += inner.Height + BranchStackGap;
        }

        return block;
    }

    // ── 계산 ────────────────────────────────────────────────────────────────

    /// <summary>
    /// 장면 입구에서 각 에피소드까지의 가장 긴 길. 앞선 에피소드로 되돌아가는 길(고리)은 뺀다 — 넣으면 고리를 돌 때마다 깊이가 자라 줄이 끝없이 밀린다.
    /// 입구에서 닿지 않는 에피소드는 사전에 없다.
    /// </summary>
    private static Dictionary<string, int> Depths(string root, IReadOnlyDictionary<string, int> story, IReadOnlyList<ChapterEdge> inner)
    {
        var depths = new Dictionary<string, int>(StringComparer.Ordinal);

        if (!story.ContainsKey(root))
        {
            return depths;
        }

        var next = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        foreach (ChapterEdge edge in inner)
        {
            if (!next.TryGetValue(edge.FromEpisodeId, out List<string>? targets))
            {
                targets = [];
                next[edge.FromEpisodeId] = targets;
            }

            if (!targets.Contains(edge.ToEpisodeId, StringComparer.Ordinal))
            {
                targets.Add(edge.ToEpisodeId);
            }
        }

        // 깊이 우선으로 훑어 되돌아가는 길을 가려낸다(훑는 중인 에피소드로 가는 길).
        var forward = new List<(string From, string To)>();
        var onPath = new HashSet<string>(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);

        void Visit(string episodeId)
        {
            seen.Add(episodeId);
            onPath.Add(episodeId);

            if (next.TryGetValue(episodeId, out List<string>? targets))
            {
                foreach (string target in targets)
                {
                    if (onPath.Contains(target))
                    {
                        continue;
                    }

                    forward.Add((episodeId, target));

                    if (!seen.Contains(target))
                    {
                        Visit(target);
                    }
                }
            }

            onPath.Remove(episodeId);
        }

        Visit(root);

        depths[root] = 0;
        int cap = story.Count;
        bool changed = true;

        for (int pass = 0; changed && pass < cap; pass++)
        {
            changed = false;

            foreach ((string from, string to) in forward)
            {
                if (!depths.TryGetValue(from, out int fromDepth))
                {
                    continue;
                }

                int candidate = fromDepth + 1;

                if (candidate < cap && (!depths.TryGetValue(to, out int current) || candidate > current))
                {
                    depths[to] = candidate;
                    changed = true;
                }
            }
        }

        return depths;
    }

    /// <summary>한 줄 안의 차례 열쇠 — 먼저 선 부모(위 줄) 가운데 가장 앞선 것과, 그 부모에서 이 에피소드로 가는 선택지 칸의 차례.</summary>
    private static (int Parent, int Slot) ParentKey(
        string episodeId,
        IReadOnlyList<ChapterEdge> inner,
        IReadOnlyDictionary<string, int> placed,
        IReadOnlyDictionary<(string From, string To), int> slots)
    {
        (int Parent, int Slot) best = (int.MaxValue, int.MaxValue);

        foreach (ChapterEdge edge in inner)
        {
            if (!string.Equals(edge.ToEpisodeId, episodeId, StringComparison.Ordinal) ||
                !placed.TryGetValue(edge.FromEpisodeId, out int parent))
            {
                continue;
            }

            (int Parent, int Slot) key = (parent, slots.TryGetValue((edge.FromEpisodeId, edge.ToEpisodeId), out int slot) ? slot : int.MaxValue);

            if (key.CompareTo(best) < 0)
            {
                best = key;
            }
        }

        return best;
    }

    /// <summary>판의 카드 → 그 카드가 부르는 분기 카드들(분기점이 대본에 적힌 차례).</summary>
    private static IReadOnlyDictionary<string, List<DialogueNode>> BranchCallees(StoryProject project, StoryFile board)
    {
        var cards = new Dictionary<string, DialogueNode>(StringComparer.Ordinal);

        foreach (DialogueNode card in board.Nodes.OfType<DialogueNode>())
        {
            cards.TryAdd(card.Id, card);
        }

        var callees = new Dictionary<string, List<DialogueNode>>(StringComparer.Ordinal);

        foreach (DialogueNode card in cards.Values)
        {
            foreach (ExitPort port in NodeConnections.PortsOf(card, project))
            {
                if (port.TargetNodeId is not { } target ||
                    string.Equals(target, card.Id, StringComparison.Ordinal) ||
                    !cards.TryGetValue(target, out DialogueNode? callee) ||
                    !callee.IsBranchCard)
                {
                    continue;
                }

                if (!callees.TryGetValue(card.Id, out List<DialogueNode>? list))
                {
                    list = [];
                    callees[card.Id] = list;
                }

                if (!list.Contains(callee))
                {
                    list.Add(callee);
                }
            }
        }

        return callees;
    }

    /// <summary>그 카드들이 지금 선 자리의 왼위 — 카드가 하나도 없으면 null.</summary>
    private static (double X, double Y)? TopLeftOf(StoryProject project, IEnumerable<string> nodeIds)
    {
        double? left = null;
        double? top = null;

        foreach (string nodeId in nodeIds)
        {
            if (project.FindNode(nodeId) is not { } node)
            {
                continue;
            }

            left = left is { } x ? Math.Min(x, node.Layout.X) : node.Layout.X;
            top = top is { } y ? Math.Min(y, node.Layout.Y) : node.Layout.Y;
        }

        return left is { } foundX && top is { } foundY ? (foundX, foundY) : null;
    }

    /// <summary>정렬한 뒤 모든 카드가 들어가는 판 — 지금 판보다 작게는 줄이지 않는다(판의 가장 큰 값까지).</summary>
    private static BoardSize GrownBoard(
        StoryProject project,
        IReadOnlyDictionary<string, (double X, double Y)> positions,
        Func<DialogueNode, (double Width, double Height)> measure)
    {
        double right = 0;
        double bottom = 0;

        foreach (StoryNode node in project.EnumerateNodes())
        {
            (double x, double y) = positions.TryGetValue(node.Id, out (double X, double Y) moved) ? moved : (node.Layout.X, node.Layout.Y);
            (double width, double height) = node is DialogueNode card
                ? measure(card)
                : (BoardSize.CardWidthOf(node), BoardSize.CardHeightOf(node));

            right = Math.Max(right, x + width);
            bottom = Math.Max(bottom, y + height);
        }

        BoardSize board = project.Board;
        double wantedWidth = Math.Ceiling((right + BoardMargin) / 100) * 100;
        double wantedHeight = Math.Ceiling((bottom + BoardMargin) / 100) * 100;

        if (wantedWidth <= board.Width && wantedHeight <= board.Height)
        {
            return board;
        }

        return new BoardSize(Math.Max(board.Width, wantedWidth), Math.Max(board.Height, wantedHeight)).Clamped();
    }

    private static double RowWidth(List<Block> row) =>
        row.Sum(item => item.Width) + (Math.Max(0, row.Count - 1) * SiblingGap);

    /// <summary>
    /// 자리를 정한 카드 무리 — 무리의 왼위가 (0, 0)이다. 무리를 다른 무리 안에 놓으면(<see cref="Put"/>) 그만큼 옮겨 담고, 폭 · 높이가 그것까지 자란다.
    /// </summary>
    private sealed class Block
    {
        public Dictionary<string, (double X, double Y)> Places { get; } = new(StringComparer.Ordinal);

        public double Width { get; set; }

        public double Height { get; set; }

        public void Put(Block inner, double x, double y)
        {
            foreach (KeyValuePair<string, (double X, double Y)> place in inner.Places)
            {
                Places[place.Key] = (place.Value.X + x, place.Value.Y + y);
            }

            Width = Math.Max(Width, x + inner.Width);
            Height = Math.Max(Height, y + inner.Height);
        }

        public void PlaceInto(Dictionary<string, (double X, double Y)> target, double x, double y)
        {
            foreach (KeyValuePair<string, (double X, double Y)> place in Places)
            {
                target[place.Key] = (Math.Round(place.Value.X + x), Math.Round(place.Value.Y + y));
            }
        }
    }
}
