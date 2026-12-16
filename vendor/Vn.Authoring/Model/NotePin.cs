using Vn.Authoring.Chapters;
using Vn.Authoring.Strings;

namespace Vn.Authoring.Model;

public enum NoteScope { Scene, Episode }

/// <summary>장면은 판 안의 장면 ID, 에피소드는 개명에도 남는 카드의 노드 ID를 쓴다.</summary>
public sealed record NoteTarget(NoteScope Scope, string Id)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? MemoId { get; init; }
}

/// <summary>원문은 챕터에만 있다. 접어도 주인으로부터의 거리와 모양은 남긴다.</summary>
public sealed record NotePin(NoteTarget Target, double OffsetX, double OffsetY,
    double Width, double Height, BoardTone Tone, bool Visible = true)
{
    // 장면 팔레트 칸 또는 사용자 RGB. 값이 없으면 기존 주제색(Tone)을 그대로 쓴다.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? AccentColor { get; init; }

    internal static void Validate(StoryFile file, IEnumerable<NotePin> pins, ChapterDocument? chapter = null)
    {
        var seen = new HashSet<NoteTarget>();
        foreach (NotePin pin in pins)
        {
            if (pin?.Target is not { } target || string.IsNullOrWhiteSpace(target.Id) ||
                !seen.Add(target) || !Enum.IsDefined(target.Scope) || !Enum.IsDefined(pin.Tone) ||
                (pin.AccentColor is int color && !SceneColors.IsValid(color)) ||
                !double.IsFinite(pin.OffsetX) || !double.IsFinite(pin.OffsetY) ||
                Math.Abs(pin.OffsetX) > BoardSize.Maximum || Math.Abs(pin.OffsetY) > BoardSize.Maximum ||
                !double.IsFinite(pin.Width) || !double.IsFinite(pin.Height) ||
                pin.Width < BoardItem.MinWidth || pin.Width > BoardSize.Maximum ||
                pin.Height < BoardItem.MinHeight || pin.Height > BoardSize.Maximum ||
                !HasOwner(file, target, chapter))
            {
                throw new InvalidDataException(string.Format(Msg.File_InvalidNotePin, file.Name));
            }
        }
    }

    // 판 하나를 읽을 때는 카드까지, 프로젝트를 열거나 편집할 때는 챕터의 원문 소속까지 확인한다.
    private static bool HasOwner(StoryFile file, NoteTarget target, ChapterDocument? chapter)
    {
        if (target.Scope == NoteScope.Scene)
        {
            return (target.MemoId is null || target.MemoId.StartsWith("sm_", StringComparison.Ordinal)) &&
                (chapter is null || (ChapterSceneNotes.IsOwned(chapter.Episodes, target.Id) &&
                    (target.MemoId is null || ChapterSceneNotes.MemoText(chapter.SceneNotes, target.Id, target.MemoId) is not null)));
        }

        return target.MemoId is null && file.Nodes.FirstOrDefault(node => node.Id == target.Id) is DialogueNode { IsBranchCard: false } card &&
            (chapter is null || EpisodeNaming.EpisodeFor(chapter, card) is { HasNoteCard: true });
    }
}
