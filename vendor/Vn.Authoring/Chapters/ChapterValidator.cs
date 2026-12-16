using Vn.Authoring.Model;
using Vn.Authoring.Strings;

namespace Vn.Authoring.Chapters;

/// <param name="Reachability">도달성 증명 결과. 챕터 모델만으로 돈다(증감은 간선의 것).</param>
public sealed record ChapterValidationResult(
    IReadOnlyList<ChapterDiagnostic> Diagnostics,
    ChapterReachabilityResult Reachability)
{
    public bool HasErrors =>
        Diagnostics.Any(item => item.Severity == ChapterDiagnosticSeverity.Error) ||
        Reachability.HasErrors;

    public IEnumerable<ChapterDiagnostic> All =>
        Diagnostics.Concat(Reachability.Diagnostics);
}

/// <summary>
/// 챕터를 검증한다. 구조 검증(모델이 이미 낸 것 + 판과의 교차 검증)과 도달성 증명을 묶어,
/// 내보내기가 <b>이 결과 하나만 보고 거부를 결정</b>하게 한다.
///
/// <b>프로젝트만 본다</b>. 스탯 증감은 챕터 모델(간선)에서 읽고 "줄이 없는 노드"는
/// 프로젝트(<see cref="VerifyScenesFilled"/>)로 본다 — 산출물 파일을 읽으면 원본이 같은데
/// 산출물의 상태(없음·손상·잠김)로 판정이 달라진다.
/// </summary>
public static class ChapterValidator
{
    /// <param name="project">
    /// 있으면 판(카드의 대본 · 분기 카드)까지 본다. null이면 그 검사를 건너뛴다 — 판을 볼 수 없는 자리(콘솔·테스트)에서도 나머지 검증은 돌아야 한다.
    /// </param>
    public static ChapterValidationResult Validate(
        ChapterGraphModel chapter,
        StoryProject? project = null)
    {
        ArgumentNullException.ThrowIfNull(chapter);

        var diagnostics = new List<ChapterDiagnostic>(chapter.Diagnostics);

        VerifyScenesFilled(chapter, project, diagnostics);

        // 스탯 증감의 원천은 간선이다 — 증명기가 챕터 모델에서 직접 읽는다.
        ChapterReachabilityResult reachability = ChapterReachabilityProver.Prove(chapter);

        // 분기 카드는 에피소드가 아니라 증명(간선만 — 런타임의 오라클) 밖이다 — 그 결과를 받아 따로 본다(2026-11-17).
        if (project is not null)
        {
            ChapterBranchCards.Verify(chapter, project, reachability.ReachableEpisodeIds, diagnostics);

            // Yarn 노드 이름은 프로젝트에서 하나다 — 다른 챕터의 것과 겹치면 오류(2026-11-17).
            ChapterYarnNames.Verify(chapter, project, diagnostics);

            // 대사에 나오는데 캐릭터 키가 없는 화자 — 경고(2026-11-18 writer-comfort WC6).
            ChapterSpeakerKeys.Verify(chapter, project, diagnostics);

            // 대사에 쓸 수 없는 글자(검열 문구)가 든 줄 — 오류(2026-11-30 · 그 전 자리의 {stat("키")} 경고는 걷혔다).
            ChapterForbiddenText.Verify(chapter, project, diagnostics);
        }

        return new ChapterValidationResult(diagnostics, reachability);
    }

    /// <summary>
    /// 재생할 줄이 하나도 없는 노드를 <b>경고로</b> 짚는다 — 에피소드의 카드든, 분기 카드든(분기 카드는 <see cref="ChapterBranchCards"/>).
    ///
    /// <b>오류가 아니라 경고다</b>(2026-12-14 소유자 — 「빈 글도 허용을 하는 게 맞지 않을까 … 빨간색 보다는 노란색으로」). 줄 없는 에피소드는 게임에서
    /// 아무것도 보이지 않고 지나간다 — 런타임(ked-presentation-runtime)이 <c>.yarn</c>을 스스로 읽어(<c>EpisodeScriptReader</c>) 줄 없는 노드도 빈 에피소드로
    /// 굽고 돌다 곧장 끝낸다. 비워 둔 것을 알려 주기만 한다.
    /// ⛔ 그 전에는 오류였다 — Yarn Spinner의 컴파일러가 줄 없는 노드를 YarnProject에 넣지 않아(실측) 진행 JSON이 부르는 이름이 저쪽에 없고 유니티의
    /// 사전 대조가 챕터째 재생을 막았다. 런타임이 Yarn Spinner 패키지를 걷어(2026-11-30 · runtime-owns-script 4-2b) 그 사정이 사라졌다.
    ///
    /// 커맨드만 있고 <b>대사가 빈 줄</b>은 여기서 세지 않는다 — 그것이 순수 연출 씬의
    /// 정상 모양이고, 이미터가 보이지 않는 글자로 채워 내므로 노드가 살아남는다.
    /// 여기가 보는 것은 <b>줄 자체가 없는</b> 노드다.
    /// </summary>
    private static void VerifyScenesFilled(
        ChapterGraphModel chapter,
        StoryProject? project,
        List<ChapterDiagnostic> diagnostics)
    {
        if (project is null)
        {
            return;
        }

        ChapterBoard board = ChapterBoard.For(project, chapter.ChapterId);

        foreach (ChapterEpisode episode in chapter.Episodes)
        {
            // ① 에피소드 자신의 대사 노드가 비었다. 에피소드마다 카드가 있는 것은 저장 검증이 지킨다(old-shapes O4 —
            //    ⛔ 그 전에는 카드 없는 에피소드를 `DialogueEntryNodeMissing`으로 짚었다).
            if (board.EpisodeNodeFor(episode) is { } own && !HasPlayableLine(own))
            {
                diagnostics.Add(new ChapterDiagnostic(
                    ChapterDiagnosticSeverity.Warning,
                    ChapterDiagnosticCode.EpisodeSceneEmpty,
                    chapter.SourcePath,
                    ChapterSheetNames.Episodes,
                    episode.EpisodeId,
                    // 런타임이 줄 없는 에피소드를 지나간다는 사정은 위 주석의 것이다 — 작가에게는 무슨 일이 나는지와 고치는 법이면 된다.
                    string.Format(Msg.Diag_DialogueNodeOfHasNo, episode.EpisodeId, own.Name)));
            }

        }
    }

    /// <summary>재생될 줄이 하나라도 있는가 — 본문이 비어도 줄은 줄이다(연출이 매달린다).</summary>
    private static bool HasPlayableLine(DialogueNode scene) =>
        scene.Script.ActiveLines.Any();
}
