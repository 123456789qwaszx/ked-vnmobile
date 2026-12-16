namespace Sa.Core;

/// <summary>대본이 부르는 재료의 갈래 — 폴더에서 무엇과 맞대는가.</summary>
public enum UseKind
{
    /// <summary>배경 · 큰 카드의 바탕 — <c>assets/backgrounds</c>.</summary>
    Background,

    /// <summary>컷인 판 — <c>assets/cutin-panels</c>.</summary>
    CutInPanel,

    /// <summary>팝업 — <c>assets/popups</c>.</summary>
    Popup,

    /// <summary>인물 — <c>assets/portraits/&lt;인물&gt;/</c>.</summary>
    Character,

    /// <summary>표정 — 그 인물 · 옷의 표정 번호.</summary>
    Face,

    /// <summary>배경 음악 · 효과음 · 목소리 — <c>assets/audio</c>.</summary>
    Sound,

    /// <summary>이모지 — <c>game/emojis.json</c>의 이름.</summary>
    Emoji,
}

/// <summary>
/// <b>대본이 부르는 것과 폴더를 맞댄 모습</b> — 점검(§5의 1 · 7)과 화면(그림 · 소리 탭의 "쓰는 이야기")이 함께 본다.
/// 대본의 이름을 폴더의 키로 맞추는 규칙은 플레이어와 같다(docs/PLAN.md §9.1):
///   그림 · 소리 · 인물 · 옷은 대소문자를 가리지 않는다(<c>\</c>는 <c>/</c>로) · 표정 번호는 두 자리로 · 이모지의 이름은 대소문자를 가린다.
/// 소리의 키는 <c>assets/</c>에서 본 경로 그대로다(<c>audio/&lt;이름&gt;</c>) — <c>audio/</c>로 시작하지 않으면 플레이어는 찾지 않는다.
/// </summary>
public sealed class AssetUsage
{
    /// <summary>이야기 폴더 밖(<c>game/story/</c> 바로 아래)에 둔 대본의 이야기 이름 — 화면의 글.</summary>
    public const string NoStory = "(이야기 밖)";

    private static readonly Dictionary<string, UseKind> Kinds = new(StringComparer.Ordinal)
    {
        ["background"] = UseKind.Background,
        ["cutin_panel"] = UseKind.CutInPanel,
        ["popup"] = UseKind.Popup,
        ["character"] = UseKind.Character,
        ["face"] = UseKind.Face,
        ["bgm"] = UseKind.Sound,
        ["sfx"] = UseKind.Sound,
        ["voice"] = UseKind.Sound,
        ["emoji"] = UseKind.Emoji,
    };

    private readonly Dictionary<(UseKind Kind, string Key), List<ScriptUse>> _byKey = [];

    private AssetUsage(IReadOnlyList<ScriptUse> uses)
    {
        foreach (ScriptUse use in uses)
        {
            if (KindOf(use.Catalog) is { } kind && kind != UseKind.Face)
            {
                (UseKind, string) key = (kind, KeyOf(kind, use.Name));

                if (!_byKey.TryGetValue(key, out List<ScriptUse>? list))
                {
                    _byKey[key] = list = [];
                }

                list.Add(use);
            }
        }
    }

    /// <summary>맞댄 결과로 짓는다. 맞대지 못했으면 <c>null</c> — 화면은 "쓰는 이야기"를 보이지 않는다.</summary>
    public static AssetUsage? Of(ScriptMatch? match) => match is { Matched: true } ? new AssetUsage(match.Uses) : null;

    /// <summary>그 목록(catalog)이 무엇과 맞대는가 — 모르는 목록(<c>motion</c> · <c>stage</c> · 프리셋 …)이면 <c>null</c>.</summary>
    public static UseKind? KindOf(string catalog) => Kinds.TryGetValue(catalog, out UseKind kind) ? kind : null;

    /// <summary>대본의 이름을 폴더의 키로 — 이모지만 적힌 그대로, 그 밖은 소문자 · <c>/</c>.</summary>
    public static string KeyOf(UseKind kind, string name)
        => kind == UseKind.Emoji ? name.Trim() : name.Trim().Replace('\\', '/').ToLowerInvariant();

    /// <summary>그 재료(폴더의 키)를 부르는 곳 — 대본의 차례.</summary>
    public IReadOnlyList<ScriptUse> UsesOf(UseKind kind, string key)
        => _byKey.TryGetValue((kind, key), out List<ScriptUse>? uses) ? uses : [];

    /// <summary>그 재료를 사용처 · — 겹치지 않게 · 이름 순.</summary>
    public IReadOnlyList<string> StoriesOf(UseKind kind, string key)
        => UsesOf(kind, key).Select(use => use.Story ?? NoStory).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();

    /// <summary>그 소리를 부르는 커맨드의 목록 — <c>bgm</c> · <c>sfx</c> · <c>voice</c> 가운데.</summary>
    public IReadOnlySet<string> SoundCatalogsOf(string key)
        => UsesOf(UseKind.Sound, key).Select(use => use.Catalog).ToHashSet(StringComparer.Ordinal);

    /// <summary>화면의 한 줄 — "사용처 · dune_bazaar" · "사용처 없음".</summary>
    public string StoriesText(UseKind kind, string key)
        => StoriesOf(kind, key) is { Count: > 0 } stories ? "사용처 · " + string.Join(" · ", stories) : "사용처 없음";
}
