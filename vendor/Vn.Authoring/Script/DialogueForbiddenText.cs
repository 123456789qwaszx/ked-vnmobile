using Vn.Authoring.Strings;

namespace Vn.Authoring.Script;

/// <summary>
/// <b>대사에 쓸 수 없는 글자 — 고정 검열 문구</b>(2026-11-30 소유자 — 「작가가 변경할 수 없는 고정된 검열 문구」).
///
/// 런타임(ked-presentation-runtime <c>EpisodeScriptReader</c>)은 대사 글에 역슬래시나 중괄호가 있으면 <b>그 에피소드를 통째로</b> 굽지 않고, 첫
/// <c>#</c>에서 줄을 잘라 꼬리표로 읽는다. 이 툴이 <c>\</c> · <c>#</c> · <c>&lt;&lt;</c> · <c>&gt;&gt;</c> · <c>//</c>를 역슬래시로 감싸
/// 내보내도 런타임이 아직 역슬래시를 풀지 않는다 — 그래서 이 글자들은 <b>쓰는 자리에서</b> 막는다. 「디렉터를 통과한 글은 게임에 나온다」.
///
/// <b>목록은 여기 하나뿐이다</b> — 카드 글 칸 · 인스펙터 줄 표(번역 칸도) · 검증 보고 · 설정 창의 안내가 모두 이것을 본다. 사람이 바꾸는 설정이
/// 아니다. 런타임이 글자를 받게 되면 여기서 그 항목을 빼면 된다(예: 닉네임 · 캐릭터 키 참조를 <c>{키}</c>로 쓰게 될 때 중괄호).
/// </summary>
public static class DialogueForbiddenText
{
    /// <summary>
    /// 검열 문구 하나 — <paramref name="Text"/>가 대사(화자 칸 · 대사 칸)에 들어 있으면 받지 않는다.
    /// </summary>
    /// <param name="Text">찾는 글자 그대로.</param>
    /// <param name="Shown">사람에게 보이는 이름(중괄호는 <c>{ }</c> 한 항목으로 보인다).</param>
    /// <param name="Reason">왜 막는가 — 설정 창 · 거절 문구에 그대로 나온다.</param>
    public sealed record Entry(string Text, string Shown, string Reason);

    /// <summary>
    /// 고정 목록 — 차례가 곧 설정 창의 차례이고, 한 줄에 여럿이 있으면 앞의 것으로 말한다. 중괄호는 여는 쪽과 닫는 쪽이 따로 걸리되
    /// 보이는 이름은 같다(<see cref="Shown"/>). 부를 때마다 짓는다 — 이유 문구가 그때의 언어를 따른다.
    /// </summary>
    public static IReadOnlyList<Entry> All =>
    [
        new("{", "{ }", Msg.Forbidden_BracesReason),
        new("}", "{ }", Msg.Forbidden_BracesReason),
        new("\\", "\\", Msg.Forbidden_BackslashReason),
        new("#", "#", Msg.Forbidden_HashReason),
        new("<<", "<<", Msg.Forbidden_CommandReason),
        new(">>", ">>", Msg.Forbidden_CommandReason),
        new("//", "//", Msg.Forbidden_CommentReason)
    ];

    /// <summary>설정 창이 보이는 목록 — 보이는 이름마다 한 줄(중괄호 둘은 하나로).</summary>
    public static IReadOnlyList<Entry> Shown =>
        All.GroupBy(entry => entry.Shown, StringComparer.Ordinal).Select(group => group.First()).ToList();

    /// <summary>그 글에서 처음 걸리는 검열 문구 — 없으면 <c>null</c>.</summary>
    public static Entry? Find(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        Entry? first = null;
        int at = int.MaxValue;

        foreach (Entry entry in All)
        {
            int index = text.IndexOf(entry.Text, StringComparison.Ordinal);

            if (index >= 0 && index < at)
            {
                first = entry;
                at = index;
            }
        }

        return first;
    }

    /// <summary>대사 한 줄(화자 · 대사)에서 처음 걸리는 검열 문구 — 화자 칸이 먼저다.</summary>
    public static Entry? Find(string? speaker, string? text) => Find(speaker) ?? Find(text);

    /// <summary>
    /// 사람에게 하는 말 — 「<paramref name="shown"/> — 대사에 「#」를 쓸 수 없습니다. 이유」. <paramref name="shown"/>은 그 줄을 사람이 쓴 꼴이다.
    /// </summary>
    public static string Refusal(string shown, Entry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        return string.Format(Msg.Forbidden_InDialogue, shown, entry.Shown, entry.Reason);
    }

    /// <summary>그 줄을 사람이 쓴 꼴 — 화자가 있으면 <c>화자: 대사</c>.</summary>
    public static string LineText(string? speaker, string? text) =>
        string.IsNullOrWhiteSpace(speaker) ? text ?? string.Empty : $"{speaker}: {text}";
}
