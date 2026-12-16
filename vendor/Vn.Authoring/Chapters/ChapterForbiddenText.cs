using Vn.Authoring.Model;
using Vn.Authoring.Script;
using Vn.Authoring.Strings;

namespace Vn.Authoring.Chapters;

/// <summary>
/// <b>검열 문구가 든 대사</b>(<see cref="DialogueForbiddenText"/> · 2026-11-30 소유자) — 그 챕터의 대사(에피소드 카드 · 분기 카드)에서 화자 칸이나
/// 대사 칸에 쓸 수 없는 글자가 든 살아 있는 줄마다 검증 보고에 <b>오류</b> 한 줄. 글 칸 · 줄 표가 이미 받지 않으므로 여기 걸리는 것은 옛 프로젝트 ·
/// 손으로 고친 파일뿐이다.
///
/// <b>오류다</b> — 진행 JSON과 대사 Yarn을 막는다. 런타임이 그 에피소드를 통째로 굽지 않으니 내보내도 게임에 안 나온다. 번역 칸도 본다 — 그 언어로
/// 내보내면 같은 일이 난다.
/// </summary>
public static class ChapterForbiddenText
{
    /// <summary>걸린 줄 하나 — 사람이 읽는 곳 · 카드 안에서 몇째 줄(1부터) · 그 줄을 쓴 꼴 · 걸린 검열 문구.</summary>
    public sealed record Hit(string Place, int Number, string Line, DialogueForbiddenText.Entry Entry)
    {
        public string? NodeId { get; init; }
    }

    public static void Verify(ChapterGraphModel chapter, StoryProject project, List<ChapterDiagnostic> diagnostics)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);

        foreach (Hit hit in HitsOf(chapter, project))
        {
            diagnostics.Add(new ChapterDiagnostic(
                ChapterDiagnosticSeverity.Error,
                ChapterDiagnosticCode.DialogueForbiddenText,
                chapter.SourcePath,
                ChapterSheetNames.Episodes,
                null,
                string.Format(Msg.Diag_ForbiddenTextInDialogue, hit.Place, hit.Number, hit.Line, hit.Entry.Shown, hit.Entry.Reason)) { NodeId = hit.NodeId });
        }
    }

    /// <summary>
    /// 그 챕터에서 검열 문구가 든 살아 있는 줄 — 에피소드 차례, 그다음 분기 카드 · 카드 안에서는 줄 차례 · 줄마다 처음 걸린 언어 하나. 검증 캐시의
    /// 지문도 이것을 싣는다 — 대사 글은 챕터 모델 밖이라 싣지 않으면 글을 고쳐도 옛 오류가 남는다.
    /// </summary>
    public static IReadOnlyList<Hit> HitsOf(ChapterGraphModel chapter, StoryProject project)
    {
        ArgumentNullException.ThrowIfNull(chapter);
        ArgumentNullException.ThrowIfNull(project);

        var hits = new List<Hit>();

        foreach ((DialogueNode node, string place) in ChapterScripts.PlacesOf(chapter, project))
        {
            int number = 0;

            foreach (ScriptLine line in node.Script.ActiveLines)
            {
                number++;

                foreach (ScriptLocale locale in node.Script.Locales)
                {
                    LocalizedLine said = locale.Find(line.Id);

                    if (DialogueForbiddenText.Find(said.Speaker, said.Text) is { } entry)
                    {
                        hits.Add(new Hit(place, number, DialogueForbiddenText.LineText(said.Speaker, said.Text), entry) { NodeId = node.Id });
                        break;
                    }
                }
            }
        }

        return hits;
    }
}
