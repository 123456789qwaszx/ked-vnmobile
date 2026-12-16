namespace Kl.Core;

/// <summary>확인 화면에 표시한 작업 하나. 실행 직전에 선택 버전과 변경할 버전을 다시 확인한다.</summary>
public sealed record ToolChange(string Tool, string Title, ToolVersion? Picked, ToolVersion Version)
{
    public static IReadOnlyList<ToolChange> Updates(IEnumerable<ToolCard> cards) => cards
        .Where(card => card.Status == CardStatus.UpdateAvailable && card.Available is not null)
        .Select(card => new ToolChange(card.Tool, card.Title, card.Picked, card.Available!.Value)).ToList();

    public static IReadOnlyList<ToolChange> Cleanup(IEnumerable<ToolCard> cards) => cards
        .SelectMany(card => card.CleanupVersions.Select(version => new ToolChange(card.Tool, card.Title, card.Picked, version)))
        .ToList();
}
