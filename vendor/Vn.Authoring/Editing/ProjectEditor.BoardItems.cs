using System.Collections.Immutable;
using Vn.Authoring.Chapters;
using Vn.Authoring.Model;
using Vn.Authoring.Strings;

namespace Vn.Authoring.Editing;

public sealed partial class ProjectEditor
{
    public BoardItem AddBoardItem(string fileId, BoardItemKind kind, string title, string body,
        BoardTone tone, double x, double y, double width, double height, IEnumerable<string>? members = null, string? sceneId = null)
    {
        StoryFile file = RequireFile(fileId);
        string id;
        do
        {
            id = Identifier.Create("bi");
        }
        while (Project.FindNode(id) is not null || Project.Files.Any(board => board.BoardItems.Any(item => item.Id == id)));

        var item = new BoardItem(id, kind, title, body, tone, x, y, width, height, members?.ToImmutableArray() ?? [])
        {
            SceneId = sceneId
        };
        CheckFrameScene(file, item);
        BoardItem.Validate(file, [.. file.BoardItems, item]);
        Mutate(ProjectChangeKind.BoardItems, () => file.BoardItems.Add(item));
        return item;
    }

    /// <summary>그룹의 왼쪽 위를 옮길 때만 구성원도 한 번씩 이동한다. 크기를 고쳐도 소속은 그대로다.</summary>
    public void UpdateBoardItem(string fileId, BoardItem changed)
    {
        StoryFile file = RequireFile(fileId);
        int index = file.BoardItems.FindIndex(item => item.Id == changed.Id);
        if (index < 0 || file.BoardItems[index].Kind != changed.Kind)
        {
            throw new InvalidOperationException(string.Format(Msg.File_InvalidBoardItem, file.Name));
        }

        CheckFrameScene(file, changed);
        BoardItem old = file.BoardItems[index];
        if (old == changed)
        {
            return;
        }

        // 실패한 명령은 현재 프로젝트도 실행 취소 기록도 바꾸지 않는다.
        var next = file.BoardItems.ToArray();
        next[index] = changed;
        BoardItem.Validate(file, next);
        double dx = changed.X - old.X;
        double dy = changed.Y - old.Y;
        var cards = new List<StoryNode>();
        if ((dx != 0 || dy != 0) && !old.Members.IsEmpty)
        {
            var ids = old.Members.ToHashSet(StringComparer.Ordinal);
            cards.AddRange(file.Nodes.Where(node => ids.Contains(node.Id)));
            for (int i = 0; i < next.Length; i++)
            {
                if (ids.Contains(next[i].Id))
                {
                    next[i] = next[i] with { X = next[i].X + dx, Y = next[i].Y + dy };
                }
            }

            BoardItem.Validate(file, next);
            if (cards.Any(card => card.Layout.X + dx < 0 || card.Layout.Y + dy < 0 ||
                                  card.Layout.X + dx > BoardSize.Maximum || card.Layout.Y + dy > BoardSize.Maximum))
            {
                throw new InvalidOperationException(string.Format(Msg.File_InvalidBoardItem, file.Name));
            }
        }

        // 기존 그룹은 이동할 때 대사 카드도 옮길 수 있다. 이 경우 카드와 연결선도 갱신한다.
        Mutate(cards.Count == 0 ? ProjectChangeKind.BoardItems : ProjectChangeKind.Layout, () =>
        {
            file.BoardItems.Clear();
            file.BoardItems.AddRange(next);
            foreach (StoryNode card in cards)
            {
                card.Layout.X += dx;
                card.Layout.Y += dy;
            }
        });
    }

    public void RemoveBoardItem(string fileId, string itemId)
    {
        StoryFile file = RequireFile(fileId);
        if (file.BoardItems.Find(item => item.Id == itemId) is not { } found)
        {
            return;
        }

        Mutate(ProjectChangeKind.BoardItems, () =>
        {
            file.BoardItems.Remove(found);
            DetachMember(file, itemId);
        });
    }

    private void CheckFrameScene(StoryFile file, BoardItem frame)
    {
        if (frame.SceneId is not { } sceneId)
        {
            return;
        }

        var chapter = EpisodeNaming.ChapterOfBoard(Project, file);
        if (!ChapterSceneNotes.IsOwned(chapter.Episodes, sceneId) ||
            frame.Members.Any(id => Project.FindNode(id) is DialogueNode { IsBranchCard: false } node &&
                EpisodeNaming.EpisodeFor(chapter, node)?.SceneId != sceneId))
        {
            throw new InvalidOperationException(string.Format(Msg.File_InvalidBoardMembers, frame.Id));
        }
    }

    private static void DetachMember(StoryFile file, string id)
    {
        int index = file.BoardItems.FindIndex(item => item.Members.Contains(id));
        if (index >= 0)
        {
            BoardItem frame = file.BoardItems[index];
            file.BoardItems[index] = frame with { Members = frame.Members.Remove(id) };
        }
    }
}
