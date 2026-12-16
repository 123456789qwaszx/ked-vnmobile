using Vn.Authoring.Chapters;
using Vn.Authoring.Flow;
using Vn.Authoring.Model;
using Vn.Authoring.Script;
using Vn.Authoring.Serialization;
using Vn.Authoring.Text;
using Vn.Authoring.Strings;

namespace Vn.Authoring.Editing;

/// <summary>
/// 프로젝트를 바꾸는 유일한 통로.
///
/// 대사 화면과 그래프 화면은 서로 이야기하지 않는다. 둘 다 이 객체에 의도를 전달하고,
/// <see cref="Changed"/>를 듣고 다시 그린다. 화면끼리 직접 연결하면 화면 수가 늘어날 때마다
/// 연결 수가 제곱으로 늘고, 어느 화면이 최신인지 알 수 없게 된다.
///
/// 되돌리기는 <see cref="ProjectSnapshotCodec"/>의 aggregate 스냅샷 방식이다.
/// 디스크의 manifest/StoryFile 배치와 무관하므로 물리 저장 구조가 바뀌어도 편집 기록은
/// 하나의 문자열로 안정적으로 왕복한다.
/// </summary>
public sealed partial class ProjectEditor
{
    private const int MaxHistory = 100;

    private readonly List<HistoryEntry> _undo = new();
    private readonly List<HistoryEntry> _redo = new();

    /// <summary>
    /// 되돌리기 기록 한 칸 — 그 편집 앞의 스냅샷, 그 편집의 변경 종류와 바뀐 노드(되돌리기 · 다시 실행이 그 종류 · 그 노드로 알린다 — 노드는
    /// usability UX21).
    /// </summary>
    private readonly record struct HistoryEntry(string Snapshot, ProjectChangeKind Kind, string? NodeId = null);
    private readonly Func<string> _newLineId;

    /// <param name="newLineId">
    /// 새 LineId 발급기. 동기화 계획을 테스트에서 읽으려면 Id가 예측 가능해야 한다.
    /// </param>
    public ProjectEditor(
        StoryProject project,
        Func<string>? newLineId = null)
    {
        Project = project ?? throw new ArgumentNullException(nameof(project));
        _newLineId = newLineId ?? Identifier.Line;
    }

    public StoryProject Project { get; private set; }

    /// <summary>
    /// 무엇이든 바뀌었을 때. 듣는 쪽은 현재 상태를 다시 읽는다.
    ///
    /// 바뀐 것이 구조인지 내용인지 함께 알린다. 화자·대사를 한 글자 칠 때마다 카드 목록을
    /// 통째로 다시 만들면 편집 중인 칸이 사라져 글을 쓸 수 없다. 종류를 알려 주면
    /// 화면이 "다시 그릴 것인가"를 스스로 판단할 수 있고, 그 판단이 화면마다 다를 수 있다.
    /// </summary>
    public event EventHandler<ProjectChangedEventArgs>? Changed;

    /// <summary>
    /// 새 카드 글 칸의 처음 글꼴 · 크기를 대는 곳(<see cref="DialogueNode.WriterBase"/> · writer-formatting WF-D13) — 앱이 그 PC의 설정 「대본 글 칸」을
    /// 댄다. 없으면 적지 않는다(그 카드는 다음에 열 때 적힌다).
    /// </summary>
    public Func<WriterBase?>? NewCardWriterBase { get; set; }

    /// <summary>
    /// 새 카드의 처음 크기(카드 폭 · 글 칸 높이)를 대는 곳(2026-11-25 소유자 — 「새 에피소드를 처음 만들었을 때, 줄일 수있는 최소 한도크기와는 별개로,
    /// 생성 시에 세팅해주는 기본크기는 별개여야」) — 앱이 그 PC의 설정 「[대본] 새 카드」를 댄다. 카드를 만들 때 그 크기가 카드에 적힌다
    /// (<see cref="NodeLayout.Width"/> · <see cref="NodeLayout.WritingHeight"/>). 판의 가장 작은 크기와 같은 쪽은 적지 않는다. 없으면 가장 작은 크기로 선다.
    /// </summary>
    public Func<(double Width, double WritingHeight)>? NewCardSize { get; set; }

    /// <summary>
    /// 새 카드를 기본 크기로 고정한 채 세울 쪽(가로 · 세로)을 대는 곳(2026-12-14 소유자) — 앱이 그 PC의 설정 「[대본] 카드 기본 크기」의 가로 고정 · 세로 고정을 댄다.
    /// 둘 다 거짓이거나 없으면 고정하지 않고 선다(그 전과 같다).
    /// </summary>
    public Func<(bool Width, bool Height)>? NewCardPin { get; set; }

    /// <summary>
    /// 새로 잇는 선의 꼴을 대는 곳 — 앱이 그 PC의 설정 「선택지 선」(직각 · 곡선 · 직선)을 댄다(2026-11-23 소유자 — 「대본탭의 간선의 형태도, 설정에서 직선,
    /// 곡선, 직각 중에 기본 생성을 선택할 수 있게」). 선택지 길(<see cref="AddEdge"/>)과 분기 선(분기 추가 · 분기점 잇기)이 <b>생길 때</b> 그 꼴을 적는다 —
    /// 이미 있는 선은 그대로다. 직각(기본 · <see cref="EdgeShape.IsDefault"/>)이면 적지 않는다. 없으면 직각이다.
    /// </summary>
    public Func<EdgeShapeKind>? NewLineShape { get; set; }

    /// <summary>새로 잇는 선에 적을 모양 — 직각이면 null(적지 않는다).</summary>
    private EdgeShape? NewLineShapeOrNull() =>
        NewLineShape?.Invoke() is { } kind && kind != EdgeShapeKind.Elbow ? new EdgeShape(kind) : null;

    /// <summary>새로 이은 분기 선(그 줄 · 그 카드)에 처음 모양을 적는다 — 이미 모양이 있으면(옮겨 온 굽이) 그대로. 변경(Mutate) 안에서 부른다.</summary>
    private void ShapeNewDetour(DialogueNode dialogue, string lineId, string target)
    {
        if (NewLineShapeOrNull() is { } shape)
        {
            dialogue.EdgeShapes.TryAdd(EdgeShape.KeyOf(ExitPortKind.Detour, ExitPort.DetourKey(lineId, target)), shape);
        }
    }

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    // ── 파일과 노드 ────────────────────────────────────────────────────────

    /// <summary>
    /// 챕터의 판을 하나 세운다 — 판은 챕터가 세운다(챕터 = 판 1:1, 이름이 챕터 Id). 부르는 곳은 <see cref="EnsureChapterBoard"/> 하나다.
    /// ⛔ 2026-11-17까지는 아무 판(낙서판)이나 세우는 공개 명령이었다 — 낙서판을 걷으며 들였다.
    /// </summary>
    private StoryFile AddChapterBoardFile(string chapterId)
    {
        var file = new StoryFile(name: chapterId);

        Mutate(() => Project.Files.Add(file));
        return file;
    }

    /// <summary>
    /// 판 하나를 걷는 <b>알맹이</b> — <see cref="Mutate"/> 밖이다.
    ///
    /// 챕터를 지울 때 판과 챕터가 <b>한 번의 변경</b>이어야 해서 갈라 뒀다
    /// (<see cref="RemoveChapterWithBoard"/>). 되돌리기 한 번에 둘 중 하나만 돌아오면
    /// 챕터는 있는데 판이 없는(또는 그 반대) 상태가 남는다.
    /// </summary>
    private void RemoveFileCore(StoryFile file)
    {
        Project.Files.Remove(file);

        foreach (StoryNode node in file.Nodes)
        {
            RemoveReferencesToNode(node.Id);
        }

        if (file.Nodes.Any(node =>
            string.Equals(Project.StartNodeId, node.Id, StringComparison.Ordinal)))
        {
            Project.StartNodeId = Project.EnumerateNodes().FirstOrDefault()?.Id;
        }
    }

    /// <summary>
    /// 새 노드를 지정한 파일의 가장 아래에 붙인다.
    /// 노드 Id는 프로젝트 전체에서 유일해야 한다.
    /// </summary>
    public TNode AddNode<TNode>(string fileId, TNode node) where TNode : StoryNode
    {
        StoryFile file = RequireFile(fileId);

        if (Project.FindNode(node.Id) is not null)
        {
            throw new InvalidOperationException(string.Format(Msg.Edit_NodeIdIsDuplicatedIn, node.Id));
        }

        Mutate(() =>
        {
            file.Nodes.Add(node);
            Project.StartNodeId ??= node.Id;
        });

        return node;
    }

    /// <summary>
    /// 대사 노드를 만든다 — <b>제 대본과 첫 빈 줄까지</b> 함께 선다. 노드는 생성 즉시 편집 대상이라
    /// 바로 타이핑할 수 있다. 노드 · 대본 · 첫 줄이 한 번의 편집이라 되돌리기 한 번에 함께 사라진다.
    /// 대본은 카드 안에 있으므로 이미 있는 대본을 주어 잇지 않는다. 판의 카드는 에피소드라 <paramref name="sceneId"/>(그 에피소드의
    /// 장면)를 꼭 받는다(old-shapes O7).
    /// </summary>
    public DialogueNode AddDialogueNode(
        string fileId,
        string sceneId,
        double x = 0,
        double y = 0,
        string? name = null,
        string? title = null)
    {
        (DialogueNode created, _, Action attach) = NewDialogueNodeCore(fileId, x, y, name, sceneId, title: title);
        Mutate(attach);

        return created;
    }

    /// <summary>
    /// 대사 노드와 그 전용 대본을 <b>짓기만</b> 한다 — <see cref="Mutate"/> 밖이다.
    ///
    /// 다른 변경과 <b>한 번에</b> 묶어야 할 때 쓴다(「분기 추가」는 노드·대본·표식이 한
    /// 동작이라 되돌리기 한 번에 셋이 함께 돌아와야 한다). <c>Mutate</c> 안에서 다른 명령을
    /// 부르면 변경이 겹쳐 쌓여 되돌리기가 반쪽이 된다 — 그래서 <b>짓는 것</b>과 <b>붙이는
    /// 것</b>을 갈라 둔다.
    ///
    /// <b>챕터 판에 세우면 에피소드도 함께 선다</b>.
    /// 자유 씬이라는 종류가 없으므로 <b>판의 대사 노드는 에피소드이거나 분기 카드</b>다 — 에피소드 카드를
    /// 세우는 것이 곧 에피소드를 만드는 일이고, 그래서 어긋난 이름이 애초에 안 생긴다.
    /// </summary>
    private (DialogueNode Created, ChapterEpisode? Episode, Action Attach) NewDialogueNodeCore(
        string fileId,
        double x,
        double y,
        string? name,
        string? sceneId = null,
        string? title = null,
        (double X, double Y)? episodePosition = null,
        bool branchCard = false)
    {
        StoryFile file = RequireFile(fileId);

        ChapterDocument board = ChapterOfBoard(file);

        // <b>이름을 고르는 규칙은 NewNames 하나다</b>. 이 이름이 곧 EpisodeId · Yarn 노드 이름이 되므로 챕터와 장면이 든 자리표시로
        //    프로젝트에서 겹치지 않게 짓는다(`ch01_scene01_new01` · 분기 카드 `ch01_scene01_branch01`).
        var created = new DialogueNode(name: name ?? (branchCard
            ? NewNames.NextBranchName(Project, board, sceneId)
            : NewNames.NextEpisodeId(Project, board, sceneId)))
        {
            Layout = NewLayout(x, y),
            IsBranchCard = branchCard,

            // 카드 글 칸의 처음 글꼴 · 크기 — 지금 그 PC의 설정(writer-formatting WF-D13). 뒤에 설정을 바꿔도 이 카드는 그대로다.
            WriterBase = NewCardWriterBase?.Invoke(),

            // 분기 카드는 제목을 따로 든다(에피소드의 제목은 챕터가 든다) — 작가는 제목을, 개발자는 [구성]에서 ID(이름)를 본다.
            Title = branchCard ? title ?? NewNames.Branch : null
        };

        if (Project.FindNode(created.Id) is not null)
        {
            throw new InvalidOperationException(string.Format(Msg.Edit_NodeIdIsDuplicatedIn, created.Id));
        }

        ScriptDocument script = created.Script;
        var firstLine = new ScriptLine(_newLineId());

        // 분기 카드는 에피소드가 아니다 — 챕터에 에피소드를 짓지 않는다(장면도 부르는 에피소드를 따라 읽는다).
        (ChapterDocument? chapter, ChapterEpisode? episode) = branchCard
            ? (null, null)
            : NewEpisodeFor(file, board, created, sceneId, title, episodePosition);

        return (created, episode, () =>
        {
            script.Lines.Add(firstLine);
            script.RequireLocale(script.PrimaryLocale).Entries[firstLine.Id] = LocalizedLine.Empty;
            file.Nodes.Add(created);
            Project.StartNodeId ??= created.Id;

            if (chapter is not null && episode is not null)
            {
                chapter.Episodes.Add(episode);
            }
        });
    }

    /// <summary>이 판이 곧 챕터라면 그 챕터 — 규칙은 <see cref="EpisodeNaming"/>이 갖는다.</summary>
    private ChapterDocument ChapterOfBoard(StoryFile file) =>
        EpisodeNaming.ChapterOfBoard(Project, file);

    /// <summary>
    /// 이 노드가 질 <b>에피소드</b>를 짓는다 — 에피소드와 카드는 한 칸에 선다. 그 이름의 에피소드가 이미 있으면 거절한다(에피소드 하나에 카드가
    /// 둘 설 수 없다). ⛔ 그 전에는 이미 있는 에피소드에 표식만 붙였다 — 열 때 카드 없는 에피소드에 빈 카드를 세우던 판 맞추기의 뒷길이었다
    /// (2026-11-18 · old-shapes O4).
    /// </summary>
    /// <param name="episodePosition">
    /// 챕터 그래프에서의 자리. <b>카드의 자리와 다른 판이다</b> — 연출 판의 좌표를 그대로
    /// 챕터 그래프에 넣으면 사람이 맞춰 둔 배치가 흐트러진다. 안 주면(연출 그래프에서 카드부터 세우는 길) 같은 챕터의
    /// 가장 가까운 카드를 기준으로 그 에피소드 곁에 놓는다(<see cref="ChapterBranchPlanner.PlaceLikeBoard"/>).
    /// </param>
    private (ChapterDocument? Chapter, ChapterEpisode? Episode) NewEpisodeFor(
        StoryFile file, ChapterDocument chapter, DialogueNode created, string? sceneId,
        string? title = null, (double X, double Y)? episodePosition = null)
    {
        // 에피소드는 늘 장면에 속한다 — 장면 없이 세우지 않는다(old-shapes O7).
        if (string.IsNullOrWhiteSpace(sceneId))
        {
            throw new InvalidOperationException(Msg.Edit_EpisodeBelongsToSceneGive);
        }

        if (FindEpisode(chapter, created.Name) is not null)
        {
            throw new InvalidOperationException(string.Format(Msg.Edit_EpisodeIdAlreadyExists, created.Name));
        }

        created.MarkedEpisodeId = created.Name;

        (double X, double Y) position = episodePosition ?? ChapterBranchPlanner.PlaceLikeBoard(
            (created.Layout.X, created.Layout.Y), BoardNeighbors(file, chapter));

        return (chapter, new ChapterEpisode(
            created.Name,
            title ?? created.Name,
            Index: string.Empty,
            Math.Round(position.X, 2),
            Math.Round(position.Y, 2),
            Memo: null)
        {
            SceneId = sceneId.Trim()
        });
    }

    /// <summary>그 판에 이미 선 카드들 — 판 자리와 그 에피소드의 챕터 그래프 자리(에피소드가 있는 카드만).</summary>
    private static List<((double X, double Y) Card, (double X, double Y) Episode)> BoardNeighbors(
        StoryFile file, ChapterDocument chapter) =>
        [.. file.Nodes.OfType<DialogueNode>()
            .Select(node => (Node: node, Episode: EpisodeNaming.EpisodeFor(chapter, node)))
            .Where(pair => pair.Episode is not null)
            .Select(pair => ((pair.Node.Layout.X, pair.Node.Layout.Y), (pair.Episode!.X, pair.Episode.Y)))];

    /// <summary>
    /// <b>「분기 추가」</b> — 그 줄 <b>앞</b>에 분기 표식을 두고,
    /// 다녀올 <b>카드</b>를 함께 세워 잇는다.
    ///
    /// <b>조건을 걸지 않는다.</b> 연출 그래프는 "어디서 갈라지는가"만 짚는다 — 성립하든
    /// 말든 다녀오고, 다녀온 씬이 제 첫머리에서 보고 아니면 곧바로 돌아온다.
    ///
    /// <b>조건을 채우는 창구는 챕터 그래프다</b>. 판의 점선을 누르면 오른쪽에 조건 한 칸이 열리고,
    /// 그 값은 <b>다녀갈 에피소드의 첫머리</b>에 적힌다
    /// (<see cref="Chapters.BranchEntryCondition"/>). 부르는 쪽 대본은 그대로다.
    ///
    /// 다녀올 카드는 <b>분기 카드</b>다(<see cref="DialogueNode.IsBranchCard"/> — 2026-11-17). 에피소드가 아니라 진행에 실리지 않고 선택지 칸이
    /// 없다 — 들렀다 돌아오는 카드라 게임의 「지금 에피소드」가 되지 않는다. 장면은 저장하지 않고 부르는 에피소드를 따라 읽는다.
    /// ⛔ 2026-09-17(R7 ⑤)부터 이날까지는 「그냥 에피소드」였다(선택지 3칸, 진행에 실림).
    ///
    /// 노드·대본·표식이 <b>한 번의 변경</b>이다. 갈라 두면 되돌리기 한 번에 표식만 사라져
    /// <b>아무도 안 부르는 씬</b>이 판에 남는다.
    /// </summary>
    /// <param name="beforeLineId">이 줄 앞에서 갈라진다. 그 줄에 이미 분기가 있으면 그 뒤에 하나 더 선다.
    /// 차례로 다녀온다.</param>
    public DialogueNode AddBranchMarker(string nodeId, string beforeLineId, string? name = null)
    {
        if (Project.FindNode(nodeId) is not DialogueNode source)
        {
            throw new InvalidOperationException(Msg.Edit_BranchesCanOnlyBePlaced);
        }

        if (!CanBranchFrom(nodeId))
        {
            throw new InvalidOperationException(BranchCardBranchesRefusal);
        }

        if (Project.FindFileContainingNode(nodeId) is not { } file)
        {
            throw new InvalidOperationException(Msg.Edit_ThisNodeIsnTOn);
        }

        if (source.Script.ActiveLines.All(line =>
                !string.Equals(line.Id, beforeLineId, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException(Msg.Edit_ThatLineIsnTIn);
        }

        // 분기로 다녀갈 카드는 원본의 <b>오른쪽</b>에 선다. 아래는 선택지로 가는 다음 에피소드의 자리다.
        (double x, double y) = Graph.NodePlacement.BesideOf(file, source);

        // 분기 카드 — 에피소드를 짓지 않는다. ⛔ 전에는 에피소드로 세우고 `도달불가 허용` 깃발을 달아 「경로 없음」을 낮췄다 —
        //    만들 때 붙는 깃발이라 실제 연결과 따로 놀았다(2026-11-17 소유자 보고).
        (DialogueNode created, _, Action attach) = NewDialogueNodeCore(
            file.Id,
            x,
            y,
            name,
            SceneOfCard(source),
            branchCard: true);

        Mutate(() =>
        {
            attach();
            source.RequireExtension(beforeLineId).DetourTargetNodeIds.Add(created.Id);
            ShapeNewDetour(source, beforeLineId, created.Id);   // 새로 잇는 선의 꼴(설정)
        });

        return created;
    }

    /// <summary>
    /// <paramref name="fromNodeId"/>의 분기점을 그 카드에 이을 수 있는가 — <b>같은 판의 분기 카드에만</b>(2026-11-17 · 판은 2026-11-18
    /// old-shapes O8 — ⛔ 그 전에는 판을 안 봐 [대본]에서 다른 챕터의 분기 카드에도 이어졌고, [구성]은 그 분기를 그릴 카드가 없어 뺐다).
    /// 화면은 이것으로 받을지 정하고 못 받으면 까닭을 말한다(<see cref="IsBranchCardElsewhere"/>).
    /// </summary>
    public bool CanBranchTo(string fromNodeId, string nodeId) =>
        CanBranchFrom(fromNodeId) &&
        Project.FindNode(nodeId) is DialogueNode { IsBranchCard: true } &&
        Project.FindFileContainingNode(nodeId) is { } board &&
        ReferenceEquals(board, Project.FindFileContainingNode(fromNodeId));

    /// <summary>
    /// 그 카드에서 <b>분기(분기점 — <c>&lt;&lt;detour&gt;&gt;</c>로 들르는 곳)를 낼 수 있는가</b>. <b>분기 카드는 못 낸다</b>
    /// (2026-11-19 소유자 · usability UX27): 분기 카드는 에피소드에서 들렀다 돌아오는 곳이라 그 안에서 다시 갈라지지 않는다 — 들르기가
    /// 한 단계일 때 판을 읽을 수 있고, [구성]과 도달성 증명은 분기 카드를 보지 않는다. ⛔ 전에는 분기 카드의 분기도 사슬로 따랐다. 이미 그런
    /// 파일은 읽되 챕터 검증이 오류로 짚는다(<see cref="Chapters.ChapterBranchCards"/>). (분기 카드의 갈래 출구도 막았던 것은 UX28에서 갈래
    /// 출구째 걷혔다.)
    /// </summary>
    public bool CanBranchFrom(string nodeId) => Project.FindNode(nodeId) is DialogueNode { IsBranchCard: false };

    /// <summary>분기 카드에서 분기를 내려 할 때 하는 말 — 편집기의 거절 · 화면의 상태줄이 같은 글을 쓴다.</summary>
    public static string BranchCardBranchesRefusal =>
        Msg.Edit_BranchCardsDonTBranch;

    /// <summary>그 카드가 다른 판의 분기 카드인가 — 놓기를 거절할 때 까닭을 고른다.</summary>
    public bool IsBranchCardElsewhere(string fromNodeId, string nodeId) =>
        Project.FindNode(nodeId) is DialogueNode { IsBranchCard: true } && !CanBranchTo(fromNodeId, nodeId);

    /// <summary>
    /// <b>이어지지 않은 분기점을 판의 빈 곳에 놓았다</b> — 그 자리에 새 분기 카드를 세우고 잇는다(2026-11-17 소유자). 카드와 연결이 되돌리기 한
    /// 칸이다. 분기 카드를 지운 뒤 다시 이을 때 「분기 추가」로 분기점을 하나 더 만들지 않아도 된다.
    /// </summary>
    /// <returns>세운 카드. 그 포트가 이어지지 않은 분기점이 아니면 <c>null</c>.</returns>
    public DialogueNode? AddBranchCardAt(ExitPort openPoint, double x, double y)
    {
        ArgumentNullException.ThrowIfNull(openPoint);

        if (!openPoint.IsOpenDetour ||
            !CanBranchFrom(openPoint.NodeId) ||
            openPoint.BranchOpenLineId is not { } lineId ||
            Project.FindFileContainingNode(openPoint.NodeId) is not { } file)
        {
            return null;
        }

        DialogueNode? created = null;

        Batch(() =>
        {
            (DialogueNode card, _, Action attach) = NewDialogueNodeCore(
                file.Id, x, y, name: null, SceneOfCard(Project.FindDialogue(openPoint.NodeId)), branchCard: true);
            Mutate(attach);
            ConnectOpenDetour(openPoint.NodeId, lineId, openPoint.OpenOrdinal!.Value, card.Id);
            created = card;
        });

        return created;
    }

    /// <summary>
    /// <b>「분기 지우기」</b> — 그 줄 앞의 분기 하나(줄과 다녀갈 카드 — 한 줄에 여럿일 수 있다)의 <b>분기점과 선만</b> 걷는다.
    /// <b>다녀가던 카드는 어떤 경우에도 남긴다</b> (2026-11-17 소유자).
    ///
    /// 전에는(2026-10-29) 「분기 추가」가 함께 세운 카드를 다른 곳이 쓰지 않으면 함께 걷었다. 같은 단추가 카드의 출신(함께 선
    /// 것인가 · 사람이 이은 것인가 — 화면에 안 보인다)에 따라 카드를 지우기도 남기기도 해서 결과를 미리 알 수 없었다. 이제 규칙은
    /// 하나다: 분기 지우기는 분기만 지운다. 카드를 없애려면 그 카드를 고르고 [분기 카드 삭제]를 누른다. 방금 더한 분기를 물리려면
    /// 되돌리기(Ctrl+Z)가 분기와 카드를 함께 걷는다.
    /// </summary>
    /// <param name="targetNodeId">그 분기가 다녀가는 카드 — 한 줄의 분기들 가운데 어느 것인지 가린다.</param>
    /// <returns>지운 것. 그 자리에 그 분기가 없었으면 <c>null</c>이다.</returns>
    public BranchMarkerRemoval? RemoveBranchMarker(string nodeId, string beforeLineId, string targetNodeId)
    {
        if (Project.FindNode(nodeId) is not DialogueNode source ||
            source.FindExtension(beforeLineId)?.DetourTargetNodeIds.Contains(targetNodeId) != true)
        {
            return null;
        }

        string? kept = Project.FindNode(targetNodeId) is { } target
            ? Chapters.EpisodeNaming.ShownNameOf(Project, target)
            : null;

        SetDetourTarget(nodeId, beforeLineId, from: targetNodeId, to: null, keepPoint: false);

        return new BranchMarkerRemoval(kept);
    }

    // ⛔ `AddSetNode`(판의 챕터 조건 공급 노드)는 2026-11-25에 공급 노드와 함께 걷혔다(condition-supply C1).

    public void RemoveNode(string nodeId)
    {
        StoryFile? owner = Project.FindFileContainingNode(nodeId);
        StoryNode? node = Project.FindNode(nodeId);

        if (owner is null || node is null)
        {
            return;
        }

        // 에피소드 카드는 에피소드와 함께만 지운다(EpisodeDeleter — 행을 먼저 걷고 카드를 걷는다). 카드만 걷으면 카드 없는 에피소드가 남는다
        //    — 저장 검증이 받지 않는 모양이다(old-shapes O4).
        if (node is DialogueNode { MarkedEpisodeId: { } episodeId } &&
            Chapters.EpisodeNaming.ChapterOfBoard(Project, owner).Episodes.Any(episode =>
                string.Equals(episode.EpisodeId, episodeId, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException(string.Format(Msg.Edit_IsEpisodeCardItS, episodeId, Josa.은는(episodeId)));
        }

        Mutate(() => RemoveNodeCore(owner, node));
    }

    /// <summary>노드 하나를 걷는 <b>알맹이</b> — <see cref="Mutate"/> 밖이다(에피소드 지우기가 행과 카드를 한 칸에 걷는다).</summary>
    private void RemoveNodeCore(StoryFile owner, StoryNode node)
    {
        DetachMember(owner, node.Id);
        owner.NotePins.RemoveAll(pin => pin.Target == new NoteTarget(NoteScope.Episode, node.Id));
        owner.Nodes.Remove(node);
        RemoveReferencesToNode(node.Id);   // 카드의 대본은 카드 안이라 함께 간다

        if (string.Equals(Project.StartNodeId, node.Id, StringComparison.Ordinal))
        {
            Project.StartNodeId = Project.EnumerateNodes().FirstOrDefault()?.Id;
        }
    }

    /// <summary>
    /// 분기 카드의 보이는 제목을 고친다(<see cref="DialogueNode.Title"/>) — [대본] 탭. 앞뒤 빈칸은 걷고, 비우면 이름(ID)이 보인다.
    /// 되돌리기 한 칸, 같은 값이면 칸을 쓰지 않는다. 분기 카드가 아니면 아무것도 하지 않는다.
    /// </summary>
    public void SetBranchCardTitle(string nodeId, string? title)
    {
        string? wanted = string.IsNullOrWhiteSpace(title) ? null : title.Trim();

        if (Project.FindDialogue(nodeId) is { IsBranchCard: true } card && !string.Equals(card.Title, wanted, StringComparison.Ordinal))
        {
            Mutate(ProjectChangeKind.CardTitle, () => card.Title = wanted, card.Id);   // 그 카드의 제목 글만(usability UX15 · ⛔ NodeMetadata)
        }
    }

    /// <summary>
    /// 노드 이름을 바꾼다 — 분기 카드(이름 = 분기 카드 ID · Yarn 노드 이름). 에피소드 카드의 이름은 늘 EpisodeId라 여기서 바꾸지 않는다
    /// (<see cref="RenameEpisode"/>가 함께 옮긴다 · old-shapes O5).
    /// </summary>
    public void RenameNode(string nodeId, string name)
    {
        if (Project.FindNode(nodeId) is DialogueNode { MarkedEpisodeId: { } episodeId })
        {
            throw new InvalidOperationException(string.Format(Msg.Edit_IsEpisodeCardRenamingEpisode, episodeId, Josa.은는(episodeId)));
        }

        if (Project.FindNode(nodeId) is { } node && !string.Equals(node.Name, name, StringComparison.Ordinal))
        {
            Mutate(ProjectChangeKind.NodeMetadata, () => node.Name = name);
        }
    }

    /// <summary>노드 하나의 자리를 옮긴다 — <see cref="MoveNodes"/>의 한 칸짜리다.</summary>
    public void MoveNode(string nodeId, double x, double y) =>
        MoveNodes(new Dictionary<string, (double X, double Y)>(StringComparer.Ordinal) { [nodeId] = (x, y) });

    /// <summary>
    /// 여러 노드의 자리를 <b>한 번의 변경으로</b> 옮긴다 — 끌기를 놓을 때 쓴다
    /// (<c>docs/design/two-graphs.md</c> §2.3).
    ///
    /// <b>되돌리기 한 칸이다.</b> 포인터가 움직일 때마다 기록 없이 적으면 끈 자리는 되돌릴 수 없고,
    /// 앞선 편집을 되돌리면 끈 자리까지 조용히 돌아간다. 그래서 그래프는
    /// 끄는 동안 화면만 옮기고 놓을 때 여기를 한 번 부른다(챕터 그래프의 <c>MoveEpisodes</c>와 같다).
    ///
    /// 없는 노드는 건너뛰고, 실제로 달라진 자리가 없으면 아무것도 적지 않는다(§5-8).
    /// </summary>
    public void MoveNodes(IReadOnlyDictionary<string, (double X, double Y)> positions) =>
        MoveArea(positions, null, [], 0, 0);

    // 이름표를 끌 때 이미 함께 옮긴 에피소드는 다시 옮기지 않는다.
    public void MoveArea(IReadOnlyDictionary<string, (double X, double Y)> positions,
        string? fileId, IReadOnlyCollection<string> following, double dx, double dy)
    {
        ArgumentNullException.ThrowIfNull(positions);
        var board = fileId is null ? null : RequireFile(fileId);
        BoardItem[]? next = null;
        if (board is not null && following.Count > 0 && (dx != 0 || dy != 0))
        {
            var ids = following.ToHashSet(StringComparer.Ordinal);
            next = board.BoardItems.Select(item => ids.Contains(item.Id)
                ? item with { X = item.X + dx, Y = item.Y + dy }
                : item).ToArray();
            BoardItem.Validate(board, next);
        }

        List<(StoryNode Node, double X, double Y)> moves = positions
            .Select(pair => (Node: Project.FindNode(pair.Key), pair.Value.X, pair.Value.Y))
            .Where(move => move.Node is not null && (move.Node.Layout.X != move.X || move.Node.Layout.Y != move.Y))
            .Select(move => (move.Node!, move.X, move.Y))
            .ToList();

        if (moves.Count == 0 && next is null)
        {
            return;
        }

        Mutate(moves.Count == 0 ? ProjectChangeKind.BoardItems : ProjectChangeKind.Layout, () =>
        {
            if (board is not null && next is not null)
            {
                board.BoardItems.Clear();
                board.BoardItems.AddRange(next);
            }

            foreach ((StoryNode node, double x, double y) in moves)
            {
                node.Layout.X = x;
                node.Layout.Y = y;
            }
        });
    }

    /// <summary>
    /// <b>[대본] 판 자동 정렬</b>을 적는다(2026-12-04 · <see cref="Graph.BoardArrange"/>) — 카드 자리와, 카드가 다 들어가게 넓힌 판 크기가 <b>되돌리기 한 칸</b>이다
    /// (Ctrl+Z 한 번에 정렬하기 전으로 돌아온다). 없는 노드는 건너뛰고, 달라진 것이 없으면 아무것도 적지 않는다.
    /// </summary>
    public void ArrangeBoard(Graph.BoardArrangePlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);

        List<(StoryNode Node, double X, double Y)> moves = plan.Positions
            .Select(pair => (Node: Project.FindNode(pair.Key), pair.Value.X, pair.Value.Y))
            .Where(move => move.Node is not null && (move.Node.Layout.X != move.X || move.Node.Layout.Y != move.Y))
            .Select(move => (move.Node!, move.X, move.Y))
            .ToList();
        BoardSize board = plan.Board.Clamped();
        bool grows = board != Project.Board;

        if (moves.Count == 0 && !grows)
        {
            return;
        }

        Mutate(ProjectChangeKind.Layout, () =>
        {
            foreach ((StoryNode node, double x, double y) in moves)
            {
                node.Layout.X = x;
                node.Layout.Y = y;
            }

            Project.Board = board;
        });
    }

    /// <summary>
    /// 카드 크기를 바꾼다 — 폭과 글 칸 높이(<see cref="NodeLayout.WritingHeight"/>)를 함께 받고, <c>null</c>이면 판의 기본값으로
    /// 돌아간다. 끌기를 놓을 때 한 번 부르므로 되돌리기 한 칸이다. 없는 노드거나 크기가 그대로면 아무것도 적지 않는다.
    /// <paramref name="fitWidth"/> · <paramref name="fitHeight"/>를 주면 글 맞춤도 그 값으로(같은 칸) — 손으로 끈 쪽의 맞춤은 꺼진다(2026-11-25).
    /// </summary>
    public void ResizeNode(string nodeId, double? width, double? writingHeight, bool? fitWidth = null, bool? fitHeight = null)
    {
        if (Project.FindNode(nodeId) is not { } node)
        {
            return;
        }

        // 한쪽만 고정한 카드의 고정하지 않은 쪽만 바꿨다 — 고정한 쪽은 그대로라 고정도 그대로다(가로만 2026-11-26 · 세로만 2026-12-14).
        bool keepsPin = node.Layout.PinnedToBase && (node.Layout.PinnedWidthOnly || node.Layout.PinnedHeightOnly) &&
                        (!node.Layout.PinsWidth || node.Layout.Width == width) &&
                        (!node.Layout.PinsHeight || node.Layout.WritingHeight == writingHeight);

        if (node.Layout.Width == width && node.Layout.WritingHeight == writingHeight &&
            (fitWidth ?? node.Layout.FitWidth) == node.Layout.FitWidth &&
            (fitHeight ?? node.Layout.FitHeight) == node.Layout.FitHeight &&
            (!node.Layout.PinnedToBase || keepsPin))
        {
            return;
        }

        // 손으로 정한 크기다 — 기본 크기 고정도 풀린다(풀면 돌아갈 크기는 버린다 · 2026-11-25).
        Mutate(ProjectChangeKind.Layout, () =>
        {
            node.Layout.Width = width;
            node.Layout.WritingHeight = writingHeight;
            node.Layout.FitWidth = fitWidth ?? node.Layout.FitWidth;
            node.Layout.FitHeight = fitHeight ?? node.Layout.FitHeight;

            if (!keepsPin)
            {
                ClearBasePin(node.Layout);
            }
        });
    }

    /// <summary>
    /// <b>카드를 기본 크기로 고정한다</b>(<see cref="NodeLayout.PinnedToBase"/> · 2026-11-25 소유자) — 지금 크기를 풀면 돌아갈 크기로 적어 두고 카드를
    /// <paramref name="width"/> · <paramref name="writingHeight"/>(앱이 대는 그 PC의 기본 크기 · <c>null</c>이면 가장 작은 크기)로 둔다. 글 맞춤은 켜진 채 쉰다.
    /// <paramref name="widthOnly"/>면 폭만 고정한다(<see cref="NodeLayout.PinnedWidthOnly"/> · 2026-11-26) — 높이는 그대로 두고(<paramref name="writingHeight"/>는
    /// 읽지 않는다) 세로 글 맞춤은 쉬지 않는다. <paramref name="heightOnly"/>면 그 반대로 높이만 고정한다(<see cref="NodeLayout.PinnedHeightOnly"/> · 2026-12-14 —
    /// <paramref name="width"/>는 읽지 않고 가로 글 맞춤은 쉬지 않는다). 둘을 함께 줄 수는 없다.
    /// 되돌리기 한 칸. 없는 노드거나 이미 기본 크기로 고정했으면 아무것도 적지 않는다.
    /// </summary>
    public void PinToBaseSize(string nodeId, double? width, double? writingHeight, bool widthOnly = false, bool heightOnly = false)
    {
        if (widthOnly && heightOnly)
        {
            throw new ArgumentException(Msg.Edit_PinWidthOnlyAndHeightOnly, nameof(heightOnly));
        }

        if (Project.FindNode(nodeId) is not { } node || node.Layout.PinnedToBase)
        {
            return;
        }

        Mutate(ProjectChangeKind.Layout, () =>
        {
            if (!heightOnly)
            {
                node.Layout.UnpinnedWidth = node.Layout.Width;
                node.Layout.Width = width;
            }

            if (!widthOnly)
            {
                node.Layout.UnpinnedWritingHeight = node.Layout.WritingHeight;
                node.Layout.WritingHeight = writingHeight;
            }

            node.Layout.PinnedToBase = true;
            node.Layout.PinnedWidthOnly = widthOnly;
            node.Layout.PinnedHeightOnly = heightOnly;
        }, nodeId);
    }

    /// <summary>
    /// <b>기본 크기 고정을 푼다</b> — 고정할 때 적어 둔 크기로 돌아간다. 켜진 글 맞춤은 앱이 곧바로 다시 맞춰 <see cref="FitNodeSize"/>로 적는다(이 칸에 든다).
    /// 되돌리기 한 칸. 없는 노드거나 기본 크기로 고정하지 않았으면 아무것도 적지 않는다.
    /// </summary>
    public void UnpinBaseSize(string nodeId)
    {
        if (Project.FindNode(nodeId) is not { } node || !node.Layout.PinnedToBase)
        {
            return;
        }

        Mutate(ProjectChangeKind.Layout, () =>
        {
            if (!node.Layout.PinnedHeightOnly)
            {
                node.Layout.Width = node.Layout.UnpinnedWidth;   // 세로만 고정했으면 폭은 고정한 적이 없다 — 그대로
            }

            if (!node.Layout.PinnedWidthOnly)
            {
                node.Layout.WritingHeight = node.Layout.UnpinnedWritingHeight;   // 가로만 고정했으면 높이는 고정한 적이 없다 — 그대로
            }

            ClearBasePin(node.Layout);
        }, nodeId);
    }

    private static void ClearBasePin(NodeLayout layout)
    {
        layout.PinnedToBase = false;
        layout.PinnedWidthOnly = false;
        layout.PinnedHeightOnly = false;
        layout.UnpinnedWidth = null;
        layout.UnpinnedWritingHeight = null;
    }

    /// <summary>
    /// 새 카드의 자리와 크기 — 세로 글 맞춤만 켜고, 크기는 <see cref="NewCardSize"/>(판의 기본과 같은 쪽은 적지 않는다). <see cref="NewCardPin"/>이 고르는 쪽은
    /// 기본 크기로 고정한 채로 선다(2026-12-14) — 풀면 돌아갈 크기도 그 크기다(풀면 그 자리에서 켜 둔 맞춤이 맞춘다).
    /// </summary>
    private NodeLayout NewLayout(double x, double y)
    {
        // 세로 글 맞춤만 켜고 선다(2026-11-25 소유자 — 새 카드는 「세로만 켜짐」) — 쓰는 대로 아래로 늘고, 폭은 처음 폭이다.
        var layout = new NodeLayout { X = x, Y = y, FitHeight = true };

        if (NewCardSize?.Invoke() is { } size)
        {
            layout.Width = size.Width > BoardSize.CardWidth ? size.Width : null;
            // 기본 높이(88)와 다르면 적는다 — 그보다 낮은 기본 크기도 있다(가장 작은 높이 28 · 2026-12-14).
            layout.WritingHeight = Math.Abs(size.WritingHeight - BoardSize.CardWritingHeight) >= 0.5 ? size.WritingHeight : null;
        }

        // 설정 「[대본] 카드 기본 크기」에서 가로 · 세로 고정을 고른 쪽은 기본 크기로 고정한 채로 선다(2026-12-14 소유자 — 「체크하면 새로운 카드를 만들 때 …
        // 자동으로 세팅되어 있도록」). 고정한 쪽의 글 맞춤은 켜진 채 쉰다.
        if (NewCardPin?.Invoke() is { } pin && (pin.Width || pin.Height))
        {
            layout.PinnedToBase = true;
            layout.PinnedWidthOnly = pin.Width && !pin.Height;
            layout.PinnedHeightOnly = pin.Height && !pin.Width;
            layout.UnpinnedWidth = pin.Width ? layout.Width : null;
            layout.UnpinnedWritingHeight = pin.Height ? layout.WritingHeight : null;
        }

        return layout;
    }

    /// <summary>
    /// 카드의 가로 · 세로 글 맞춤을 켜고 끈다(<see cref="NodeLayout.FitWidth"/> · <see cref="NodeLayout.FitHeight"/> · 2026-11-25 소유자) — 되돌리기 한 칸.
    /// 크기는 그대로다 — 켠 쪽은 판이 곧바로 맞춰 <see cref="FitNodeSize"/>로 적는다(이 칸에 든다). 그대로면 아무것도 적지 않는다.
    /// </summary>
    public void SetNodeFit(string nodeId, bool fitWidth, bool fitHeight)
    {
        if (Project.FindNode(nodeId) is not { } node ||
            (node.Layout.FitWidth == fitWidth && node.Layout.FitHeight == fitHeight))
        {
            return;
        }

        Mutate(ProjectChangeKind.Layout, () =>
        {
            node.Layout.FitWidth = fitWidth;
            node.Layout.FitHeight = fitHeight;
        }, nodeId);
    }

    /// <summary>
    /// <b>글에 맞춘 카드 크기를 적는다</b>(2026-11-25 — 가로 · 세로 글 맞춤) — [대본] 판이 글을 넣거나 맞춤을 켤 때 그 글을 재서 부른다. 맞춘 크기는 글을
    /// 따르는 값이라 <b>제 되돌리기 칸이 없다</b> — 바로 앞의 넣기(또는 맞춤 켜기)의 칸에 든다. 그 칸을 되돌리면 크기도 그때의 것으로 돌아온다(스냅숏 —
    /// 그때의 크기는 그때의 글에 맞춘 것이다). 다시 실행 목록도 건드리지 않는다. 그대로면 아무것도 적지 않는다.
    /// </summary>
    public void FitNodeSize(string nodeId, double? width, double? writingHeight)
    {
        // 기본 크기로 고정한 카드의 맞춤은 쉰다 — 크기는 고정할 때의 기본 크기 그대로다(2026-11-25). 가로만 고정했으면 폭만 그대로 두고 높이는 맞추고(2026-11-26),
        // 세로만 고정했으면 높이만 그대로 두고 폭은 맞춘다(2026-12-14).
        if (Project.FindNode(nodeId) is not { } node ||
            (node.Layout.PinsWidth && node.Layout.PinsHeight))
        {
            return;
        }

        if (node.Layout.PinsWidth)
        {
            width = node.Layout.Width;
        }

        if (node.Layout.PinsHeight)
        {
            writingHeight = node.Layout.WritingHeight;
        }

        if (node.Layout.Width == width && node.Layout.WritingHeight == writingHeight)
        {
            return;
        }

        if (_batchDepth > 0)
        {
            Mutate(ProjectChangeKind.Layout, () => SetSize(node, width, writingHeight), nodeId);
            return;
        }

        SetSize(node, width, writingHeight);
        Raise(ProjectChangeKind.Layout, nodeId: nodeId);

        static void SetSize(StoryNode node, double? width, double? writingHeight)
        {
            node.Layout.Width = width;
            node.Layout.WritingHeight = writingHeight;
        }
    }

    // ── 줄에 얹는 대사 논리 ────────────────────────────────────────────────
    //
    // 줄 자체를 만들고 지우고 옮기는 명령은 여기 없다. 그것은 대본의 일이고
    // ProjectEditor.Scripts.cs에 있다. 여기서는 이미 있는 LineId에 논리를 붙인다.

    /// <summary>
    /// <b>[대본] 판 크기를 바꾼다</b>(2026-11-17 · <see cref="Graph.BoardResize"/>) — 늘리면 크기만, 줄여서 판 밖으로 나가는 카드가 있으면
    /// 카드 전체의 자리와 선 꺾임을 같은 비율로 다시 적는다. 크기 · 자리 · 꺾임이 <b>되돌리기 한 칸</b>이다(Ctrl+Z 한 번에 그대로 돌아온다).
    /// 결과가 지금과 같으면 적지 않는다. 값은 범위(<see cref="BoardSize.Minimum"/> ~ <see cref="BoardSize.Maximum"/>) 안으로 들인다.
    /// </summary>
    public void SetBoardSize(double width, double height)
    {
        Graph.BoardResizePlan plan = Graph.BoardResize.Plan(Project, width, height);

        if (plan.Size == Project.Board && plan.Positions.Count == 0)
        {
            return;
        }

        Mutate(ProjectChangeKind.Layout, () => Graph.BoardResize.Apply(Project, plan));
    }

    /// <summary>
    /// 이 줄에서 조건 흐름을 어떻게 바꿀지 정한다.
    ///
    /// 대본에 없는 LineId를 주면 아무것도 하지 않는다. 조건은 존재하는 줄에만 붙는다.
    /// </summary>
    public void SetLineTransition(string nodeId, string lineId, LineConditionTransition? transition) =>
        SetLineTransitions(nodeId, lineId, transition is null ? [] : [transition]);

    /// <summary>
    /// 이 줄 앞의 전환들을 통째로 바꾼다 — 목록 순서가 곧 일어나는 순서다.
    /// 빈 목록이면 전환이 없는 줄이다. 대본에 없는 LineId를 주면 아무것도 하지 않는다.
    /// </summary>
    public void SetLineTransitions(
        string nodeId, string lineId, IReadOnlyList<LineConditionTransition> transitions)
    {
        ArgumentNullException.ThrowIfNull(transitions);

        DialogueNode node = RequireDialogue(nodeId);

        if (node.Script.FindLine(lineId) is not { IsRetired: false })
        {
            return;
        }

        DialogueLineExtension? existing = node.FindExtension(lineId);

        if ((existing?.Transitions.Count ?? 0) == 0 && transitions.Count == 0)
        {
            return;
        }

        Mutate(() => WriteLineTransitions(node, lineId, existing, transitions));
    }

    /// <summary>전환을 그 줄에 앉힌다. <b>스냅샷을 쌓지 않는다</b> — 부르는 쪽이 <c>Mutate</c> 안이다.</summary>
    private void WriteLineTransitions(
        DialogueNode node,
        string lineId,
        DialogueLineExtension? existing,
        IReadOnlyList<LineConditionTransition> resolved)
    {
        DialogueLineExtension extension = existing ?? new DialogueLineExtension(lineId);

        if (existing is null)
        {
            node.LineExtensions.Add(extension);
        }

        extension.Transitions.Clear();
        extension.Transitions.AddRange(resolved);

        PruneLineExtensions(node);
    }

    /// <summary>
    /// <b>이 노드가 통째로 도는 조건</b>을 건다 — 첫 줄에 <c>BeginIf</c>, 마지막 줄 뒤에
    /// <c>EndIf</c>. <c>null</c>이면 걷는다.
    ///
    /// <b>분기 에피소드의 첫머리 조건</b>이 사는 자리다. 부르는 쪽 대본에는 <c>&lt;&lt;detour&gt;&gt;</c>
    /// 한 줄뿐이고 <b>조건과 내용이 다녀올 곳에 함께</b> 있다 — 짝 맞출 <c>If</c>/<c>EndIf</c>가
    /// 남의 대본에 흩어지지 않는다.
    ///
    /// <b>성립하면 돈다</b>(허가). 조건이 거짓이면 본문이 통째로 건너뛰이고, 노드 끝이
    /// 곧 <c>&lt;&lt;return&gt;&gt;</c>이라 곧바로 돌아간다. 모델에 부정(<c>not</c>)이 없으므로
    /// 이 극성이 곧 저장 형태다.
    ///
    /// <b>한 번의 변경이다.</b> 줄과 꼬리를 따로 쓰면 되돌리기가 둘로 쪼개져, 한 번 물렀을 때
    /// <c>BeginIf</c>만 남은 <b>짝 없는 상태</b>가 판에 선다.
    ///
    /// 첫 줄의 기존 전환은 <b>덮는다</b>. 덮어도 되는 모양인지는 부르는 쪽
    /// (<see cref="Chapters.BranchEntryCondition"/>)이 먼저 재고 온다.
    /// </summary>
    public void SetEntryCondition(string nodeId, string? conditionId)
    {
        DialogueNode node = RequireDialogue(nodeId);

        if (node.Script.ActiveLines.FirstOrDefault() is not { } first)
        {
            throw new InvalidOperationException(
                Msg.Edit_ScriptIsEmptySoThere);
        }

        DialogueLineExtension? existing = node.FindExtension(first.Id);

        Mutate(() =>
        {
            WriteLineTransitions(
                node,
                first.Id,
                existing,
                conditionId is null ? [] : [LineConditionTransition.BeginIf(conditionId)]);

            node.TrailingTransitions.Clear();

            if (conditionId is not null)
            {
                node.TrailingTransitions.Add(LineConditionTransition.EndIf());
            }
        });
    }

    // ── 출구 ────────────────────────────────────────────────────────────────

    /// <summary>
    /// 포트 하나의 대상 노드를 정한다. null이면 연결을 끊는다.
    /// 그래프에서 간선을 끌든 노드 화면에서 드롭다운을 고르든 결국 이 하나를 부른다.
    ///
    /// 분기 포트를 끊으면 <b>연결만</b> 끊긴다 — 분기점은 이어지지 않은 채 그 자리에 남는다
    /// (<see cref="DialogueLineExtension.OpenDetourPositions"/>). 이어지지 않은 분기점을 카드에 이으면 그 자리에서 분기가 된다.
    /// 분기점째 걷는 것은 <see cref="RemoveBranchMarker"/> · <see cref="RemoveOpenDetour"/>다.
    /// </summary>
    public void SetExitTarget(ExitPort port, string? targetNodeId)
    {
        ArgumentNullException.ThrowIfNull(port);

        // 분기는 줄 하나에 여럿이라 <b>그 분기</b>(지금 가는 곳)를 바꾼다 — 줄만 주면 어느 것인지 모른다.
        if (port.Kind == ExitPortKind.Detour && port.BranchOpenLineId is { } lineId)
        {
            // 분기점은 분기 카드에만 잇는다(2026-11-17) — 에피소드에 이으면 들렀다 돌아오는 동안 그 에피소드의 선택지가 게임에 안 나온다.
            if (targetNodeId is not null && !CanBranchTo(port.NodeId, targetNodeId))
            {
                return;
            }

            if (port.IsOpenDetour)
            {
                ConnectOpenDetour(port.NodeId, lineId, port.OpenOrdinal!.Value, targetNodeId);
                return;
            }

            SetDetourTarget(port.NodeId, lineId, port.TargetNodeId, targetNodeId, keepPoint: true);
            return;
        }

        SetExitTarget(port.NodeId, port.Kind, port.ExitKey, targetNodeId);
    }

    public void SetExitTarget(
        string nodeId,
        ExitPortKind kind,
        string? branchOpenLineId,
        string? targetNodeId)
    {
        StoryNode? node = Project.FindNode(nodeId);

        if (node is null)
        {
            return;
        }

        if (node is not DialogueNode)
        {
            // 실행 출구는 DialogueNode만 가진다.
            return;
        }

        if (targetNodeId is not null && Project.FindNode(targetNodeId) is null)
        {
            return;
        }

        if (branchOpenLineId is null)
        {
            return;
        }

        // 출구는 분기점뿐이다 — 그 목표는 <b>그 줄</b>이 진다(⛔ 갈래 출구 장부 `BranchExits`는 2026-11-19에 걷혔다 · usability UX28).
        //
        // 한 줄에 분기가 여럿일 수 있다. 줄만 주면 대상이 있으면 그 줄의 분기 끝에 하나를 <b>더하고</b>(이미 있으면
        // 그대로), 대상이 없으면 그 줄의 분기를 이어지지 않은 분기점까지 <b>모두</b> 걷는다. 분기 하나만 바꾸려면
        // 포트(<see cref="ExitPort"/>)로 부른다.
        if (kind == ExitPortKind.Detour && (targetNodeId is null || CanBranchTo(nodeId, targetNodeId)))
        {
            SetDetourTarget(nodeId, branchOpenLineId, from: null, targetNodeId, keepPoint: false);
        }
    }

    /// <summary>
    /// 그 줄의 분기 하나를 바꾼다(한 줄에 분기가 여럿일 수 있다). <paramref name="from"/>은 지금 가는 곳이다.
    /// <list type="bullet">
    /// <item><c>from</c> 없음 · <c>to</c> 있음 — 그 줄 분기 끝에 더한다(이미 있으면 그대로).</item>
    /// <item><c>from</c> 없음 · <c>to</c> 없음 — 그 줄의 분기를 이어지지 않은 분기점까지 모두 걷는다.</item>
    /// <item><c>from</c> 있음 · <c>to</c> 없음 — 그 분기 하나를 끊는다. <paramref name="keepPoint"/>면 분기점은 이어지지 않은
    ///   채 제자리에 남고(<see cref="DialogueLineExtension.OpenDetourPositions"/>), 아니면 분기점째 걷힌다.</item>
    /// <item><c>from</c> 있음 · <c>to</c> 있음 — 그 분기를 제자리에서 다른 곳으로 잇는다(선 모양도 따라간다). <c>to</c>가
    ///   그 줄에 이미 있으면 둘이 같은 곳이 되므로 <c>from</c>을 걷는다.</item>
    /// </list>
    /// 끊긴 분기의 선 모양은 걷는다 — 선이 없는데 모양만 파일에 남으면, 같은 자리를 다시 이을 때 옛 굽이가 되살아난다.
    /// </summary>
    private void SetDetourTarget(string nodeId, string lineId, string? from, string? to, bool keepPoint)
    {
        if (Project.FindNode(nodeId) is not DialogueNode dialogue ||
            (to is not null && Project.FindNode(to) is null))
        {
            return;
        }

        // 분기점 전부(이어지지 않은 것은 null)를 차례대로 다룬다 — 끊은 분기점이 제자리에 남아야 다른 분기의 자리와 색이
        // 그대로다.
        List<string?> current = dialogue.FindExtension(lineId)?.DetourSlots() ?? [];
        List<string?> next = [.. current];
        int at = from is null ? -1 : next.IndexOf(from);
        string? movedTo = null;

        if (from is not null && at < 0)
        {
            return;   // 그 분기가 없다 — 이미 바뀌었다
        }

        if (to is null)
        {
            if (from is null)
            {
                next.Clear();                // 줄째 걷기 — 이어지지 않은 분기점도 함께
            }
            else if (keepPoint)
            {
                next[at] = null;             // 연결만 끊는다 — 분기점은 제자리에
            }
            else
            {
                next.RemoveAt(at);
            }
        }
        else if (next.Contains(to))
        {
            if (from is not null && !string.Equals(from, to, StringComparison.Ordinal))
            {
                next.RemoveAt(at);
            }
        }
        else if (from is null)
        {
            next.Add(to);
        }
        else
        {
            next[at] = to;
            movedTo = to;
        }

        if (next.SequenceEqual(current, StringComparer.Ordinal))
        {
            return;
        }

        Mutate(() =>
        {
            foreach (string gone in current.OfType<string>().Where(target => !next.Contains(target)))
            {
                string goneKey = EdgeShape.KeyOf(ExitPortKind.Detour, ExitPort.DetourKey(lineId, gone));

                if (movedTo is not null && dialogue.EdgeShapes.Remove(goneKey, out EdgeShape? kept))
                {
                    dialogue.EdgeShapes[EdgeShape.KeyOf(ExitPortKind.Detour, ExitPort.DetourKey(lineId, movedTo))] = kept;
                }
                else
                {
                    dialogue.EdgeShapes.Remove(goneKey);
                }
            }

            dialogue.RequireExtension(lineId).SetDetourSlots(next);

            // 새로 이은 분기 선 — 설정의 꼴로(옮겨 온 굽이는 위에서 이미 옮겼다).
            foreach (string added in next.OfType<string>().Where(target => !current.Contains(target)))
            {
                ShapeNewDetour(dialogue, lineId, added);
            }
        });
    }

    /// <summary>
    /// 이어지지 않은 분기점 하나를 카드에 잇는다 — 그 점이 <b>그 자리에서</b> 분기가 된다. 그 줄이 이미 그 카드로 가면
    /// (같은 줄에 같은 곳은 두 번 들지 않는다) 아무것도 바꾸지 않는다. 대상이 없으면 이미 끊긴 점이라 할 일이 없다.
    /// </summary>
    /// <param name="position">그 분기점의 자리 — 그 줄 분기점 전체에서 몇째인가(<see cref="ExitPort.OpenOrdinal"/>).</param>
    private void ConnectOpenDetour(string nodeId, string lineId, int position, string? to)
    {
        if (to is null ||
            Project.FindNode(to) is null ||
            Project.FindNode(nodeId) is not DialogueNode dialogue ||
            dialogue.FindExtension(lineId) is not { } extension)
        {
            return;
        }

        List<string?> slots = extension.DetourSlots();

        if (position < 0 || position >= slots.Count || slots[position] is not null || slots.Contains(to))
        {
            return;
        }

        slots[position] = to;
        Mutate(() =>
        {
            extension.SetDetourSlots(slots);
            ShapeNewDetour(dialogue, lineId, to);   // 새로 잇는 선의 꼴(설정)
        });
    }

    /// <summary>
    /// 이어지지 않은 분기점 하나를 걷는다 — 분기점째 지운다. 자리를 안 주면 그 줄의 마지막 것이다. 이어진 분기를 지우는 것은
    /// <see cref="RemoveBranchMarker"/>다. 그 자리에 이어지지 않은 분기점이 없으면 아무것도 하지 않는다.
    /// </summary>
    /// <param name="position">그 분기점의 자리 — 그 줄 분기점 전체에서 몇째인가(<see cref="ExitPort.OpenOrdinal"/>).</param>
    public void RemoveOpenDetour(string nodeId, string lineId, int? position = null)
    {
        if (Project.FindNode(nodeId) is not DialogueNode dialogue ||
            dialogue.FindExtension(lineId) is not { OpenDetours: > 0 } extension)
        {
            return;
        }

        List<string?> slots = extension.DetourSlots();
        int at = position ?? slots.FindLastIndex(slot => slot is null);

        if (at < 0 || at >= slots.Count || slots[at] is not null)
        {
            return;
        }

        slots.RemoveAt(at);
        Mutate(() => extension.SetDetourSlots(slots));
    }

    /// <summary>
    /// <b>실행 선의 모양을 정한다</b>.
    /// 꼴을 바꾸거나 손잡이를 끌어 놓을 때 한 번 — 되돌리기 한 칸이다. null이나 기본 모양이면 자동으로 돌아간다.
    /// 이어지지 않은 출구는 그을 선이 없어 아무것도 적지 않고, 바뀌는 것이 없어도 적지 않는다.
    /// </summary>
    public void SetExitShape(ExitPort exit, EdgeShape? shape)
    {
        ArgumentNullException.ThrowIfNull(exit);

        if (!exit.IsConnected || Project.FindNode(exit.NodeId) is not { } node)
        {
            return;
        }

        string key = EdgeShape.KeyOf(exit);
        EdgeShape? wanted = shape is null || shape.IsDefault ? null : shape;

        if (Equals(node.EdgeShapes.GetValueOrDefault(key), wanted))
        {
            return;
        }

        Mutate(ProjectChangeKind.Layout, () =>
        {
            if (wanted is null)
            {
                node.EdgeShapes.Remove(key);
            }
            else
            {
                node.EdgeShapes[key] = wanted;
            }
        });
    }

    // ⛔ `AddCondition` · `UpdateCondition`(공급 노드의 조건 사본)은 2026-11-25에 공급 노드와 함께 걷혔다(condition-supply C1). 조건은 챕터의 것
    //    하나뿐이다 — `AddChapterCondition` · `UpdateChapterCondition` · `RenameChapterCondition`.

    /// <summary>
    /// 그 챕터의 <b>판</b>을 보장한다 — 없으면 만들어 돌려준다 (챕터 = 판 1:1, G-1 v2).
    ///
    /// <b>왜 여기 있나</b> — 이 함수는 <b>세션 상태를 하나도 안 본다.</b> 열려 있는 파일도,
    /// 선택도, 저장 여부도 안 묻고 <see cref="Project"/>와 자기 자신만 쓰는 순수한 편집 작업이다.
    /// 세션에 두면 도메인이 셸의 메서드를 불러야 한다.
    ///
    /// 챕터를 고르는 곳(하이어아키 · 콤보 · 챕터 만들기)이 모두 <b>같은 규칙 하나</b>를 쓴다.
    /// </summary>
    /// <returns>그 챕터 판의 파일 Id. 이미 있으면 그대로다.</returns>
    public string EnsureChapterBoard(string chapterId)
    {
        // 판은 챕터가 세운다 — 챕터가 없는 판(낙서판)은 세우지 않는다(2026-11-17).
        RequireChapter(chapterId);
        StoryFile? standing = Chapters.EpisodeNaming.BoardOf(Project, chapterId);
        StoryFile board = standing ?? AddChapterBoardFile(chapterId);

        return board.Id;
    }

    // ── 되돌리기 ────────────────────────────────────────────────────────────

    public void Undo()
    {
        if (_undo.Count == 0)
        {
            return;
        }

        HistoryEntry entry = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        _redo.Add(entry with { Snapshot = ProjectSnapshotCodec.Encode(Project) });
        Restore(entry.Snapshot, entry.Kind, fromHistory: true, entry.NodeId);
    }

    public void Redo()
    {
        if (_redo.Count == 0)
        {
            return;
        }

        HistoryEntry entry = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        _undo.Add(entry with { Snapshot = ProjectSnapshotCodec.Encode(Project) });
        Restore(entry.Snapshot, entry.Kind, fromHistory: true, entry.NodeId);
    }

    /// <summary>파일에서 새로 읽었을 때처럼, 기록을 버리고 통째로 갈아 끼운다.</summary>
    public void Replace(StoryProject project)
    {
        Project = project ?? throw new ArgumentNullException(nameof(project));
        _undo.Clear();
        _redo.Clear();
        Raise(ProjectChangeKind.Structure);
    }

    /// <summary>
    /// 스냅샷으로 되돌린다 — 되돌리기 · 다시 실행은 <b>되돌린 그 편집의 종류</b>로 알린다(2026-11-18 · board-speed PF1). 글 한 줄을 되돌렸는데
    /// 구조가 바뀌었다고 알리면 화면이 판을 통째로 다시 지었다(에피소드 300개에서 한 번에 4초). ⛔ 그 전에는 늘 구조로 알렸다.
    /// 바뀐 노드도 싣는다 — 노드 Id는 스냅샷을 건너도 그대로라, 이은 선 하나를 되돌리면 판이 그 출발의 선만 다시 그을 수 있다(usability UX21).
    /// </summary>
    private void Restore(string snapshot, ProjectChangeKind kind, bool fromHistory, string? nodeId = null)
    {
        Project = ProjectSnapshotCodec.Decode(snapshot);
        Raise(kind, fromHistory, nodeId);
    }

    private void Mutate(Action change) => Mutate(ProjectChangeKind.Structure, change);

    /// <param name="nodeId">바뀐 노드가 하나로 정해지면 그 노드 — 알림에 싣는다(<see cref="ProjectChangedEventArgs.NodeId"/>).</param>
    private void Mutate(ProjectChangeKind kind, Action change, string? nodeId = null)
    {
        // 묶음 안이면 스냅샷은 묶음이 처음에 한 번 떠 두었다 — 여기서 또 뜨면 되돌리기가
        // 명령 수만큼 쪼개진다.
        if (_batchDepth == 0)
        {
            PushUndo(new HistoryEntry(ProjectSnapshotCodec.Encode(Project), kind, nodeId));
        }

        change();
        Raise(kind, nodeId: nodeId);
    }

    private void PushUndo(HistoryEntry entry)
    {
        _undo.Add(entry);

        if (_undo.Count > MaxHistory)
        {
            _undo.RemoveAt(0);
        }

        _redo.Clear();
    }

    /// <summary>지금 열려 있는 묶음의 깊이. 0이면 묶음 밖이다.</summary>
    private int _batchDepth;

    /// <summary>묶음 안에서 일어난 변경의 종류. 아무것도 안 바뀌었으면 null이다.</summary>
    private ProjectChangeKind? _batchKind;

    /// <summary>묶음 안의 알림이 모두 같은 노드였으면 그 노드 — 다른 노드가 섞이면 null로 모른다.</summary>
    private string? _batchNodeId;

    /// <summary>묶음 안에서 알림이 한 번이라도 왔는가 — 첫 알림의 노드를 받는다.</summary>
    private bool _batchRaised;

    /// <summary>
    /// 여러 명령을 <b>되돌리기 한 칸 · 알림 한 번</b>으로 묶는다.
    ///
    /// <b>왜 필요한가</b> — 한 손짓이 여러 명령을 부를 때(예: 챕터 개명이 판 이름과 자동 모양 그대로인 에피소드ID를 함께 고친다 · <see cref="Chapters.ChapterRenamer"/>) 되돌리기가 여러 번이어야
    /// 하면 사람은 첫 번째에서 "안 돌아갔다"고 본다. 남의 명령을 부르므로, 짓기와 붙이기를 가르는 방식(<c>NewDialogueNodeCore</c>)으로는 감당이
    /// 안 된다.
    ///
    /// 안에서 예외가 나면 <b>묶음 전 상태로 되돌리고</b> 다시 던진다 — 반쯤 된 묶음이 남으면
    /// 되돌리기 한 칸이 무엇을 되돌리는지 아무도 모른다.
    ///
    /// 묶음 안에서 아무것도 안 바뀌었으면 되돌리기 칸도 알림도 없다.
    /// </summary>
    public void Batch(Action change) => Batch(null, change);

    /// <summary>
    /// 묶음 — 안에서 무엇이 바뀌었든 <paramref name="kind"/>로 알린다(null이면 안의 알림들로 정한다 · 섞이면 구조). 묶음을 부르는 명령이 그 결과를
    /// 알 때만 종류를 준다. 바깥 묶음 안에서 불리면 바깥 묶음이 정한다.
    /// </summary>
    private void Batch(ProjectChangeKind? kind, Action change)
    {
        ArgumentNullException.ThrowIfNull(change);

        if (_batchDepth > 0)
        {
            change();
            return;
        }

        string before = ProjectSnapshotCodec.Encode(Project);
        _batchDepth++;
        _batchKind = null;
        _batchNodeId = null;
        _batchRaised = false;
        bool completed = false;

        try
        {
            change();
            completed = true;
        }
        finally
        {
            _batchDepth--;
            ProjectChangeKind? raised = _batchKind is null ? null : kind ?? _batchKind;
            string? batchNodeId = kind is null ? _batchNodeId : null;
            _batchKind = null;
            _batchNodeId = null;
            _batchRaised = false;

            if (raised is { } changed)
            {
                if (completed)
                {
                    PushUndo(new HistoryEntry(before, changed, batchNodeId));
                    Raise(changed, nodeId: batchNodeId);
                }
                else
                {
                    Restore(before, ProjectChangeKind.Structure, fromHistory: false);
                }
            }
        }
    }

    /// <summary>
    /// 프로젝트가 <b>실제로 바뀐 횟수</b> (성능). 두 시점의 값이 같으면 그
    /// 사이에 아무 일도 없었다 — 무슨 일이 있었는지는 몰라도 <em>없었다</em>는 것은 안다.
    ///
    /// <b>왜 필요한가</b> — "반영을 돌렸다"는 <b>"뭔가 달라졌다"</b>는 뜻이 아니다. 그것을
    /// 근거로 다시 그리기를 방송하면 아무것도 안 바뀐 동기화가 매번 전체 다시 그리기를 일으키고,
    /// 그 순간 사람이 <b>타이핑하던 칸이 파괴된다.</b>
    ///
    /// 각 변경을 일일이 세는 대신 여기 하나를 둔다: 새 편집 명령이 생겨도 <c>Mutate</c>를
    /// 지나는 한 저절로 세어진다. 빠뜨릴 수 있는 목록을 만들지 않는다.
    /// </summary>
    public long Revision { get; private set; }

    private void Raise(ProjectChangeKind kind, bool fromHistory = false, string? nodeId = null)
    {
        // 묶음 안이면 알림은 묶음이 끝날 때 한 번이다. 종류가 섞이면 구조로 올린다 —
        // 덜 그려서 낡은 화면이 남는 것보다 한 번 더 그리는 편이 낫다. 노드가 섞여도 모른다(null) — 한 카드만 다시 지으면 다른 카드가 낡는다.
        if (_batchDepth > 0)
        {
            // 카드와 메모를 함께 옮긴 묶음은 기존 좌표 갱신으로 둘 다 처리한다.
            _batchKind = (_batchKind, kind) switch
            {
                (null, _) => kind,
                (ProjectChangeKind.BoardItems, ProjectChangeKind.Layout) or
                (ProjectChangeKind.Layout, ProjectChangeKind.BoardItems) => ProjectChangeKind.Layout,
                _ => _batchKind == kind ? kind : ProjectChangeKind.Structure
            };
            _batchNodeId = !_batchRaised ? nodeId : string.Equals(_batchNodeId, nodeId, StringComparison.Ordinal) ? nodeId : null;
            _batchRaised = true;

            if (_batchKind == ProjectChangeKind.DialogueLines && _batchNodeId is null)
            {
                _batchKind = ProjectChangeKind.Structure;   // 어느 카드인지 모르는 줄 변경은 구조다
            }

            return;
        }

        Revision++;
        Changed?.Invoke(this, new ProjectChangedEventArgs(kind, fromHistory, nodeId));
    }

    /// <summary>아무것도 담지 않게 된 확장 항목을 버린다. 빈 항목은 파일만 시끄럽게 한다.</summary>
    private static void PruneLineExtensions(DialogueNode node)
    {
        node.LineExtensions.RemoveAll(extension => extension.IsEmpty);
    }

    private void RemoveReferencesToNode(string nodeId)
    {
        // 사라진 노드를 가리키던 출구를 남겨 두면 그래프에 끊어진 간선이 생긴다.
        foreach (StoryNode other in Project.EnumerateNodes())
        {
            if (other is not DialogueNode dialogue)
            {
                continue;
            }

            // 분기가 다녀가던 카드가 사라졌다 — 분기점은 이어지지 않은 채 제자리에 남는다(연결만 끊은 것과 같다).
            foreach (DialogueLineExtension extension in dialogue.LineExtensions)
            {
                List<string?> slots = extension.DetourSlots();
                int at = slots.IndexOf(nodeId);

                if (at >= 0)
                {
                    slots[at] = null;
                    extension.SetDetourSlots(slots);
                    dialogue.EdgeShapes.Remove(
                        EdgeShape.KeyOf(ExitPortKind.Detour, ExitPort.DetourKey(extension.LineId, nodeId)));
                }
            }
        }
    }

    private StoryFile RequireFile(string fileId)
    {
        return Project.FindFile(fileId)
            ?? throw new InvalidOperationException(string.Format(Msg.Edit_CanTFindStoryFile, fileId));
    }

    private DialogueNode RequireDialogue(string nodeId)
    {
        return Project.FindDialogue(nodeId)
            ?? throw new InvalidOperationException(string.Format(Msg.Edit_IsnTDialogueNode, nodeId));
    }

    /// <summary>
    /// 그 챕터 · 장면의 다음 자리표시 EpisodeId(<see cref="NewNames.NextEpisodeId"/>). <b>화면이 손수 세지 않게</b> 열어 둔다 — 세는 규칙이
    /// 화면마다 있으면 하나가 다른 목록을 훑다가 겹치는 Id를 내고, 그러면 <c>AddEpisode</c>가 *"이미 있습니다"*로 던진다.
    /// </summary>
    public string NextEpisodeId(string chapterId, string? sceneId) =>
        NewNames.NextEpisodeId(Project, RequireChapter(chapterId), sceneId);

    /// <summary>
    /// 분기를 낸 에피소드 카드의 장면 — 새 분기 카드의 자동 이름이 쓴다. 분기를 내는 것은 에피소드 카드뿐이다(<see cref="CanBranchFrom"/> ·
    /// ⛔ 분기 카드에서 낸 분기는 집(처음 부르는 에피소드)의 장면을 따랐다 — 2026-11-19에 걷혔다).
    /// </summary>
    private string? SceneOfCard(DialogueNode? card)
    {
        if (card is null)
        {
            return null;
        }

        ChapterDocument chapter = EpisodeNaming.ChapterOf(Project, card);
        return EpisodeNaming.EpisodeFor(chapter, card)?.EpisodeId is { } episodeId ? FindEpisode(chapter, episodeId)?.SceneId : null;
    }
}
