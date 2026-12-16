namespace Sa.Core;

/// <summary>빼는 단위.</summary>
public enum RemovalKind
{
    /// <summary>그림 하나 — 배경 · 컷인 판 · 팝업 · 이모지.</summary>
    Picture,

    /// <summary>소리 하나.</summary>
    Sound,

    /// <summary>표정 하나.</summary>
    Expression,

    /// <summary>옷 하나 — 폴더째.</summary>
    Outfit,

    /// <summary>인물 하나 — 폴더째(인물 파일 함께).</summary>
    Character,
}

/// <summary>
/// 뺄 것 하나 — 무엇이 가는지(파일이나 폴더)와, 대본이 그것을 부르는지 셀 때 볼 이름들.
/// </summary>
/// <param name="Title">확인의 머리 — "배경 dune_day" · "표정 maru/b/03" · "옷 maru/b — 표정 8개" · "인물 maru — 옷 2 · 표정 38".</param>
/// <param name="Path">휴지통으로 갈 파일이나 폴더(절대 경로).</param>
/// <param name="Use">그림 · 소리 · 인물일 때 대본의 갈래. 이모지 그림이면 <c>null</c>(대본은 이모지의 이름을 부른다 — <see cref="EmojiNames"/>).</param>
/// <param name="Key">폴더의 키 — 그림 · 소리 · 인물의 이름(소문자) · 표정의 번호.</param>
/// <param name="EmojiNames">이모지 그림이면 그 그림을 쓰는 이모지의 이름(움직임 파일에서) — 대본이 그 이름을 부르면 센다.</param>
public sealed record RemovalTarget(
    RemovalKind Kind, string Title, string Path, UseKind? Use, string Key, string? Character = null, string? Outfit = null,
    IReadOnlyList<string>? EmojiNames = null);

/// <summary>
/// <b>재료를 빼는 셈</b>(N2) — 무엇을 빼면 어느 파일이 가고, 대본이 어디서 그것을 부르는가. 빼는 일은 언제나 휴지통이다(<see cref="IOutside.Trash"/>) — 지우지 않는다.
/// 부르는 곳은 빼기 직전에 대본에게 <b>새로</b> 물은 결과(<see cref="IScriptQuery"/>)로 센다. 이름을 맞추는 규칙은 <see cref="AssetUsage.KeyOf"/>와 같다 —
/// 그림 · 소리 · 인물 · 옷은 대소문자를 가리지 않고, 표정 번호는 두 자리로, 이모지의 이름은 가린다. 옷 · 인물을 빼면 그 아래의 표정 · 옷을 부르는 곳까지 센다.
/// 표정 · 옷을 부르는 곳은 <c>st</c>가 그 슬롯의 인물(· 옷)을 알 때만 센다 — 옷을 모르면 <c>a</c>로 본다(명세 표의 생략값).
/// </summary>
public static class AssetRemoval
{
    private const string DefaultOutfit = "a";

    /// <summary>그림 하나. <paramref name="use"/>는 배경 · 컷인 판 · 팝업이면 그 갈래, 이모지면 <c>null</c>.</summary>
    public static RemovalTarget ForPicture(AssetLibrary library, string label, UseKind? use, Picture picture)
        => new(RemovalKind.Picture, $"{label} {picture.Key}", picture.File, use, picture.Key,
            EmojiNames: use is null ? library.EmojiMotions.NamesUsing(picture.Key) : null);

    public static RemovalTarget ForSound(Sound sound) => new(RemovalKind.Sound, $"소리 {sound.Key}", sound.File, UseKind.Sound, sound.Key);

    public static RemovalTarget ForExpression(Character character, Outfit outfit, Expression expression)
        => new(RemovalKind.Expression, $"표정 {character.Key}/{outfit.Key}/{expression.Code}", expression.File, null, expression.Code, character.Key, outfit.Key);

    public static RemovalTarget ForOutfit(Character character, Outfit outfit)
        => new(RemovalKind.Outfit, $"옷 {character.Key}/{outfit.Key} — 표정 {outfit.Expressions.Count}개",
            outfit.Expressions.Count > 0 ? System.IO.Path.GetDirectoryName(outfit.Expressions[0].File)! : System.IO.Path.Combine(character.Folder, outfit.Key),
            null, outfit.Key, character.Key, outfit.Key);

    public static RemovalTarget ForCharacter(Character character)
        => new(RemovalKind.Character, $"인물 {character.Key} — 옷 {character.Outfits.Count} · 표정 {character.ExpressionCount}", character.Folder, UseKind.Character, character.Key, character.Key);

    /// <summary>대본이 그것을 부르는 곳 — 대본의 차례. 맞대지 못했으면 빈 목록(그때는 <see cref="ScriptMatch.Why"/>를 보인다).</summary>
    public static IReadOnlyList<ScriptUse> UsesOf(RemovalTarget target, ScriptMatch match)
    {
        if (!match.Matched)
        {
            return [];
        }

        return match.Uses.Where(use => Calls(target, use)).ToList();
    }

    /// <summary>
    /// 휴지통으로 보낸다. 했으면 <c>null</c>, 못 했으면 까닭 — 지우지 않는다.
    /// </summary>
    public static string? Remove(RemovalTarget target, IOutside outside) => outside.Trash(target.Path);

    /// <summary>확인 창의 한 줄 — "대본이 아직 부른다 — 3곳" · "대본이 부르지 않는다" · "대본이 부르는지 모른다 — 까닭".</summary>
    public static string Describe(IReadOnlyList<ScriptUse> uses, ScriptMatch match)
        => !match.Matched ? $"대본이 부르는지 모른다 — {match.Why}"
            : uses.Count > 0 ? $"대본이 아직 부른다 — {uses.Count}곳"
            : "대본이 부르지 않는다";

    /// <summary>곳 하나의 글 — "dune_bazaar · game/story/…/x.yarn · 줄 db01_001 (bg_spawn)".</summary>
    public static string Where(ScriptUse use)
        => $"{use.Story ?? AssetUsage.NoStory} · {use.Where}{(use.Command.Length > 0 ? $" ({use.Command})" : string.Empty)}";

    private static bool Calls(RemovalTarget target, ScriptUse use)
    {
        bool SameCharacter() => use.Character is { } c && AssetUsage.KeyOf(UseKind.Character, c) == target.Character;
        string PoseOf() => use.Pose is { Length: > 0 } pose ? AssetUsage.KeyOf(UseKind.Character, pose) : DefaultOutfit;

        switch (target.Kind)
        {
            case RemovalKind.Picture when target.Use is null:
                return use.Catalog == "emoji" && target.EmojiNames is { } names && names.Contains(AssetUsage.KeyOf(UseKind.Emoji, use.Name));

            case RemovalKind.Picture or RemovalKind.Sound:
                return AssetUsage.KindOf(use.Catalog) == target.Use && AssetUsage.KeyOf(target.Use!.Value, use.Name) == target.Key;

            case RemovalKind.Expression:
                return use.Catalog == "face" && SameCharacter() && PoseOf() == target.Outfit
                    && AssetLibrary.NormalizeExpressionCode(use.Name) == target.Key;

            case RemovalKind.Outfit:
                return SameCharacter() && (use.Catalog == "face" ? PoseOf() == target.Outfit
                    : use.Catalog == "pose" && AssetUsage.KeyOf(UseKind.Character, use.Name) == target.Outfit);

            case RemovalKind.Character:
                return use.Catalog == "character" ? AssetUsage.KeyOf(UseKind.Character, use.Name) == target.Key
                    : use.Catalog is "face" or "pose" && SameCharacter();

            default:
                return false;
        }
    }
}
