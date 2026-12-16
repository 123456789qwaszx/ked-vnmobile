namespace Sa.Core;

/// <summary>
/// 인물 하나를 화면에 적을 글 — 화면은 이것을 그대로 그린다(무엇을 보일지는 여기서 정하고, 화면 없이 시험한다).
/// </summary>
/// <param name="Summary">한 줄 요약 — "옷 2 · 표정 45".</param>
/// <param name="FileLine">인물 파일의 형편 — 자리이거나, 없거나 못 읽은 까닭.</param>
/// <param name="FileSeverity">인물 파일이 점검에 걸리는 무게 — 괜찮으면 <c>null</c>.</param>
public sealed record CharacterSheet(string Summary, string FileLine, Severity? FileSeverity)
{
    public static CharacterSheet Of(AssetLibrary library, Character character)
    {
        string summary = $"옷 {character.Outfits.Count} · 표정 {character.ExpressionCount}";

        if (character.File.Problem is { } problem)
        {
            return new CharacterSheet(summary, $"인물 파일을 읽지 못했다 — 기본값으로 선다. {problem}", Severity.Wrong);
        }

        return character.File.Exists
            ? new CharacterSheet(summary, AssetProject.Relative(library.Project, Path.Combine(character.Folder, AssetProject.CharacterFileName)), null)
            : new CharacterSheet(summary, "인물 파일이 없다 — 배율 1 · 자리 0으로 선다", Severity.Look);
    }

    /// <summary>옷 줄의 형편 — 그 옷이 무엇으로 서는가(옷에 적은 칸 · 인물의 값을 따르는 칸).</summary>
    public static string OutfitState(CharacterValues values, string outfit) => values.AnchorOf(outfit) switch
    {
        null or { IsEmpty: true } => "인물의 값을 따른다",
        { Scale: not null, Offset: not null } => "옷의 배율 · 서는 자리",
        { Scale: not null } => "옷의 배율 · 서는 자리는 인물의 값",
        _ => "옷의 서는 자리 · 배율은 인물의 값",
    };

    /// <summary>
    /// 옷마다의 값에 붙일 말 — 플레이어가 그 칸을 읽는 판인가. 깔린 플레이어가 0.5보다 낮으면 무게를 단다(그 판은 옷의 값을 넘기고 인물의 값으로 세운다).
    /// 판을 모르면(플레이어가 없거나 판을 적지 않았으면) 언제부터 읽는지만 적는다.
    /// </summary>
    public static (string Text, Severity? Severity) OutfitNotice(Version? player)
        => player is not null && player < PlayerLink.OutfitAnchorsSince
            ? ($"깔린 플레이어는 {player.ToString(3)}이다 — 옷마다의 값은 플레이어 {PlayerLink.OutfitAnchorsSince.ToString(2)}부터 읽는다(그 아래 판은 인물의 값으로 세운다). 런처에서 Player를 받는다", Severity.Look)
            : ($"옷마다의 배율 · 서는 자리는 플레이어 {PlayerLink.OutfitAnchorsSince.ToString(2)}부터 읽는다 — 흐린 칸은 인물의 값을 따른다. 고치면 그 옷의 값이 된다", null);
}
