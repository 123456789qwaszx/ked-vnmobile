using System.Collections.Immutable;
using Vn.Authoring.Chapters;
using Vn.Authoring.Strings;

namespace Vn.Authoring.Model;

public enum BoardItemKind { Frame, Heading, Note }
public enum BoardTone { Blue, Green, Amber }

/// <summary>
/// 대본 판의 작가용 요소. 노드나 에피소드가 아니며 진행·대사·시작점이 없다.
/// 그룹은 같은 판의 카드와 글만 명시적으로 담는다. 위치만으로 소속이 바뀌지 않는다.
/// </summary>
public sealed record BoardItem(
    string Id, BoardItemKind Kind, string Title, string Body, BoardTone Tone,
    double X, double Y, double Width, double Height, ImmutableArray<string> Members)
{
    // 자리를 바꾸거나 구성원을 모두 빼도 장면은 바뀌지 않는다. 예전 그룹은 소속 값이 없다.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? SceneId { get; init; }

    // 장면 팔레트 칸 또는 사용자 RGB. 값이 없으면 기존 주제색(Tone)을 그대로 쓴다.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? AccentColor { get; init; }

    public const double MinWidth = 160;
    public const double MinHeight = 56;

    internal static void Validate(StoryFile file, IReadOnlyList<BoardItem> items)
    {
        if (items.Count == 0)
        {
            return;
        }

        HashSet<string> ids = file.Nodes.Select(node => node.Id).ToHashSet(StringComparer.Ordinal);
        var eligible = new HashSet<string>(ids, StringComparer.Ordinal);
        foreach (BoardItem item in items)
        {
            if (item is null || string.IsNullOrWhiteSpace(item.Id) || !item.Id.StartsWith("bi_", StringComparison.Ordinal) ||
                (item.SceneId is not null && (item.Kind != BoardItemKind.Frame || string.IsNullOrWhiteSpace(item.SceneId))) ||
                !ids.Add(item.Id) || !Enum.IsDefined(item.Kind) || !Enum.IsDefined(item.Tone) ||
                (item.AccentColor is int color && !SceneColors.IsValid(color)) ||
                string.IsNullOrWhiteSpace(item.Title) || item.Body is null || item.Members.IsDefault ||
                !double.IsFinite(item.X) || !double.IsFinite(item.Y) || item.X < 0 || item.Y < 0 ||
                !double.IsFinite(item.Width) || !double.IsFinite(item.Height) ||
                item.Width < MinWidth || item.Height < MinHeight ||
                item.X + item.Width > BoardSize.Maximum || item.Y + item.Height > BoardSize.Maximum)
            {
                throw new InvalidDataException(string.Format(Msg.File_InvalidBoardItem, file.Name));
            }

            if (item.Kind != BoardItemKind.Frame)
            {
                eligible.Add(item.Id);
            }
        }

        // 지울 수 있는 대상은 한 번만 나온다. 중첩·중복·다른 판의 대상·없는 대상은 모두 거절한다.
        foreach (BoardItem item in items)
        {
            if ((!item.Members.IsEmpty && item.Kind != BoardItemKind.Frame) ||
                item.Members.Any(id => !eligible.Remove(id)))
            {
                throw new InvalidDataException(string.Format(Msg.File_InvalidBoardMembers, item.Id));
            }
        }
    }
}
