using Vn.Authoring.Chapters;
using Vn.Authoring.Model;
using Vn.Authoring.Strings;

namespace Vn.Authoring.Editing;

public sealed partial class ProjectEditor
{
    public NoteTarget AddSceneMemo(string chapterId, string sceneId)
    {
        var chapter = RequireChapter(chapterId);
        if (!ChapterSceneNotes.IsOwned(chapter.Episodes, sceneId))
        {
            throw new InvalidOperationException(string.Format(Msg.File_InvalidNotePin, chapterId));
        }

        int index = chapter.SceneNotes.FindIndex(n => n.SceneId == sceneId);
        var current = index < 0 ? new ChapterSceneNote(sceneId, "") : chapter.SceneNotes[index];
        var memo = new SceneMemo(Identifier.Create("sm"), "");
        var updated = current with { Additional = current.Additional.Add(memo) };
        Mutate(() =>
        {
            if (index < 0)
            {
                chapter.SceneNotes.Add(updated);
            }
            else
            {
                chapter.SceneNotes[index] = updated;
            }
        });
        return new NoteTarget(NoteScope.Scene, sceneId) { MemoId = memo.Id };
    }

    public void EditSceneMemo(string chapterId, NoteTarget target, string text)
    {
        var (chapter, index, part) = FindSceneMemo(chapterId, target);
        if (target.MemoId is null)
        {
            SetSceneNote(chapterId, target.Id, text);
            return;
        }

        var note = chapter.SceneNotes[index];
        var updated = note.Additional[part] with { Text = text.Trim() };
        if (updated != note.Additional[part])
        {
            Mutate(ProjectChangeKind.SceneMemo, () => chapter.SceneNotes[index] = note with
            {
                Additional = note.Additional.SetItem(part, updated)
            });
        }
    }

    public void DeleteSceneMemo(string chapterId, NoteTarget target)
    {
        var (chapter, index, part) = FindSceneMemo(chapterId, target);
        Batch(() =>
        {
            if (BoardOf(chapterId) is { } board)
            {
                RemoveNotePin(board.Id, target);
            }

            if (target.MemoId is null)
            {
                SetSceneNote(chapterId, target.Id, "");
                return;
            }

            var note = chapter.SceneNotes[index];
            var updated = note with { Additional = note.Additional.RemoveAt(part) };
            Mutate(() =>
            {
                if (ChapterSceneNotes.IsBlank(updated))
                {
                    chapter.SceneNotes.RemoveAt(index);
                }
                else
                {
                    chapter.SceneNotes[index] = updated;
                }
            });
        });
    }

    // 지시는 에피소드당 한 칸이다. 기존 글과 배치를 우선하고, 보이던 메모는 옮긴 뒤에도 보인다.
    public void SendSceneMemo(string chapterId, NoteTarget target, string episodeId)
    {
        var (chapter, _, _) = FindSceneMemo(chapterId, target);
        var episode = chapter.Episodes[RequireEpisodeIndex(chapter, episodeId)];
        var file = BoardOf(chapterId);
        if (episode.SceneId != target.Id || file is null ||
            EpisodeNaming.CardFor(Project, chapterId, episodeId) is not { } card)
        {
            throw new InvalidOperationException(string.Format(Msg.File_InvalidNotePin, chapterId));
        }

        string text = ChapterSceneNotes.MemoText(chapter.SceneNotes, target.Id, target.MemoId) ?? "";
        var source = file.NotePins.Find(p => p.Target == target);
        var destination = new NoteTarget(NoteScope.Episode, card.Id);
        var previous = file.NotePins.Find(p => p.Target == destination);
        Batch(() =>
        {
            AddEpisodeNoteCard(chapterId, episodeId);
            if (!string.IsNullOrWhiteSpace(text))
            {
                UpdateEpisodeMemo(chapterId, episodeId, string.IsNullOrWhiteSpace(episode.Memo)
                    ? text : episode.Memo + "\n" + text);
            }

            if (source is not null && previous is null)
            {
                var cards = file.Nodes.OfType<DialogueNode>().Where(n => !n.IsBranchCard &&
                    EpisodeNaming.EpisodeFor(chapter, n)?.SceneId == target.Id).ToList();
                SetNotePin(file.Id, source with
                {
                    Target = destination,
                    OffsetX = source.OffsetX + cards.Min(c => c.Layout.X) - card.Layout.X,
                    OffsetY = source.OffsetY + cards.Min(c => c.Layout.Y) - card.Layout.Y
                });
            }
            else if (source is { Visible: true } && previous is { Visible: false })
            {
                SetNotePin(file.Id, previous with { Visible = true });
            }

            DeleteSceneMemo(chapterId, target);
        });
    }

    private (ChapterDocument Chapter, int Index, int Part) FindSceneMemo(string chapterId, NoteTarget target)
    {
        var chapter = RequireChapter(chapterId);
        int index = chapter.SceneNotes.FindIndex(n => n.SceneId == target.Id);
        int part = index < 0 || target.MemoId is null ? -1 :
            chapter.SceneNotes[index].Additional.ToList().FindIndex(m => m.Id == target.MemoId);
        if (target.Scope != NoteScope.Scene || !ChapterSceneNotes.IsOwned(chapter.Episodes, target.Id) ||
            (target.MemoId is not null && part < 0))
        {
            throw new InvalidOperationException(string.Format(Msg.File_InvalidNotePin, chapterId));
        }

        return (chapter, index, part);
    }
}
