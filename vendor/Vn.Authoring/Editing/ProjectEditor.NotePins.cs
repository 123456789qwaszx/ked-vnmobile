using Vn.Authoring.Chapters;
using Vn.Authoring.Model;

namespace Vn.Authoring.Editing;

public sealed partial class ProjectEditor
{
    public void SetNotePin(string fileId, NotePin pin)
    {
        ArgumentNullException.ThrowIfNull(pin);
        StoryFile file = RequireFile(fileId);
        NotePin.Validate(file, [pin], EpisodeNaming.ChapterOfBoard(Project, file));
        int index = file.NotePins.FindIndex(existing => existing.Target == pin.Target);
        if (index < 0)
        {
            Mutate(ProjectChangeKind.BoardItems, () => file.NotePins.Add(pin));
        }
        else if (file.NotePins[index] != pin)
        {
            Mutate(ProjectChangeKind.BoardItems, () => file.NotePins[index] = pin);
        }
    }

    /// <summary>원문은 그대로 두고 판의 표시 설정만 잊는다.</summary>
    public void RemoveNotePin(string fileId, NoteTarget target)
    {
        StoryFile file = RequireFile(fileId);
        int index = file.NotePins.FindIndex(pin => pin.Target == target);
        if (index >= 0)
        {
            Mutate(ProjectChangeKind.BoardItems, () => file.NotePins.RemoveAt(index));
        }
    }

    // 예전 파일에는 지시 본문만 있고 NoteCard가 없을 수 있다. 원문을 비워도 판에 붙인 카드는 유지한다.
    private bool HasDirectionPin(string chapterId, string episodeId) =>
        BoardOf(chapterId) is { NotePins.Count: > 0 } file &&
        EpisodeNaming.CardFor(Project, chapterId, episodeId) is { } card &&
        file.NotePins.Any(pin => pin.Target.Scope == NoteScope.Episode && pin.Target.Id == card.Id);

    private void PruneScenePins(ChapterDocument chapter)
    {
        if (BoardOf(chapter.ChapterId) is not { } file)
        {
            return;
        }

        file.NotePins.RemoveAll(pin => pin.Target.Scope == NoteScope.Scene &&
            !ChapterSceneNotes.IsOwned(chapter.Episodes, pin.Target.Id));
        for (int i = 0; i < file.BoardItems.Count; i++)
        {
            var frame = file.BoardItems[i];
            if (frame.SceneId is not { } scene)
            {
                continue;
            }

            var members = frame.Members.RemoveAll(id => Project.FindNode(id) is DialogueNode { IsBranchCard: false } card &&
                EpisodeNaming.EpisodeFor(chapter, card)?.SceneId != scene);
            // 마지막 카드가 떠나도 작성한 그룹 이름과 설명은 잃지 않는다.
            file.BoardItems[i] = frame with
            {
                SceneId = ChapterSceneNotes.IsOwned(chapter.Episodes, scene) ? scene : null,
                Members = members
            };
        }
    }

    private void RenameScenePin(ChapterDocument chapter, string from, string to)
    {
        if (from == to || BoardOf(chapter.ChapterId) is not { } file)
        {
            return;
        }

        for (int i = 0; i < file.BoardItems.Count; i++)
        {
            if (file.BoardItems[i].SceneId == from)
            {
                file.BoardItems[i] = file.BoardItems[i] with { SceneId = to };
            }
        }

        // 합친 장면에 이미 원문이 있다면 이전 원문은 주인 없는 메모로 남는다.
        bool orphan = ChapterSceneNotes.Of(chapter.SceneNotes, to) is not null;
        var pins = file.NotePins;
        for (int i = pins.Count - 1; i >= 0; i--)
        {
            var pin = pins[i];
            if (pin.Target.Scope != NoteScope.Scene || pin.Target.Id != from)
            {
                continue;
            }

            var target = pin.Target with { Id = to };
            if (orphan || pins.Any(p => p.Target == target))
            {
                pins.RemoveAt(i);
            }
            else
            {
                pins[i] = pin with { Target = target };
            }
        }
    }
}
