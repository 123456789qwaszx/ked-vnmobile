using System;
using System.Collections.Generic;
using System.Text;

namespace Ked.Presentation.Core
{
    /// <summary>
    /// 대사창의 종류 — 줄 태그가 고르는 글의 모양(ked-story-tools docs/PLAN.md §2.11).
    /// 런타임 Playback/DialoguePresenter/Box/DialogueBoxKind.cs의 사본이다 — 이름과 번호가 같아야 한다.
    /// 런타임에 종류가 생기거나 걷히면 여기에 적는다(명세 표와 같다 — 맞대는 시험은 없다).
    /// </summary>
    public enum LineBoxKind
    {
        Portrait = 0,
        Speaker = 1,
        Caption = 2,
        OnlyText = 3,
        BlackBook = 4,
        Surface = 5,
        Thought = 6,
        Messenger = 7,
        Stack = 8,
        Bare = 9,
    }

    /// <summary>
    /// 줄 태그 → 대사창의 종류. 런타임의 읽기(DialogueBoxTagNormalizer · DialogueBoxKindParser · DialogueBoxTagResolver)를 그대로 옮겼다 —
    /// 표기 흔들림을 접고(소문자 · '_' '-' 빈칸 '#' 빼기 · ':'는 '='), <c>box=</c> 접두사를 벗기고, <c>msg</c>로 시작하면 메신저,
    /// 별칭(<c>surfacebox</c> · <c>text</c>) 밖에는 종류 이름 그대로. 태그가 여럿이면 앞에서부터 처음 읽히는 것이다.
    /// </summary>
    public static class LineBoxes
    {
        /// <summary>종류마다 화면에 적는 이름(제안 — 소유자 확인 전).</summary>
        public static string Label(LineBoxKind kind)
        {
            switch (kind)
            {
                case LineBoxKind.Portrait: return "초상";
                case LineBoxKind.Speaker: return "이름표";
                case LineBoxKind.Caption: return "자막";
                case LineBoxKind.OnlyText: return "글만";
                case LineBoxKind.BlackBook: return "검은 책";
                case LineBoxKind.Surface: return "표면";
                case LineBoxKind.Thought: return "속말";
                case LineBoxKind.Messenger: return "메신저";
                case LineBoxKind.Stack: return "쌓이는 글";
                case LineBoxKind.Bare: return "판 없는 대사";
                default: return kind.ToString();
            }
        }

        /// <summary>JSON의 키 — 종류 이름의 소문자(<c>caption</c> · <c>onlytext</c>).</summary>
        public static string Key(LineBoxKind kind) => kind.ToString().ToLowerInvariant();

        /// <summary>태그 하나('#'은 있어도 없어도 된다)가 대사창의 종류를 고르는가.</summary>
        public static bool TryParse(string tag, out LineBoxKind kind)
        {
            kind = default;

            string token = Normalize(tag);

            if (token.Length == 0)
                return false;

            if (token.StartsWith("box=", StringComparison.Ordinal))
                token = token.Substring(4);

            // 메신저 줄 — #msg로 시작하는 태그(#msg · #msg=system · #msg_now · #msg_me=…). 정규형에서는 '_'가 빠져 있다.
            if (token.StartsWith("msg", StringComparison.Ordinal))
            {
                kind = LineBoxKind.Messenger;
                return true;
            }

            switch (token)
            {
                case "surfacebox":
                    kind = LineBoxKind.Surface;
                    return true;

                case "text":
                    kind = LineBoxKind.OnlyText;
                    return true;
            }

            // Enum.TryParse는 "0" 같은 숫자 글도 받는다 — 태그가 우연히 숫자면 0번 종류로 읽히므로 먼저 막는다.
            if (token.Length == 0 || char.IsDigit(token[0]))
                return false;

            return Enum.TryParse(token, true, out kind) && Enum.IsDefined(typeof(LineBoxKind), kind);
        }

        /// <summary>줄의 태그들에서 처음 읽히는 종류. 없으면 null — 그 줄은 대사창의 기본 모양이다.</summary>
        public static LineBoxKind? Resolve(IEnumerable<string> tags)
        {
            if (tags == null)
                return null;

            foreach (string tag in tags)
            {
                if (TryParse(tag, out LineBoxKind kind))
                    return kind;
            }

            return null;
        }

        /// <summary>
        /// 걷힌 줄 태그면 무엇으로 바뀌었는지 — 아니면 null. 런타임은 모르는 태그를 말없이 버리므로(그 줄은 기본 모양이 된다) 여기서 알린다.
        /// </summary>
        public static string Retired(string tag)
        {
            switch (Normalize(tag))
            {
                case "letterbox":
                case "box=letterbox":
                    return "줄 태그 #letterbox는 걷혔다(2026-12-03) — 띠는 screen_bars, 글의 모양은 #caption(가운데 자막) · #bare(판 없는 대사)";
                default:
                    return null;
            }
        }

        // 런타임 DialogueBoxTagNormalizer와 같다.
        private static string Normalize(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return string.Empty;

            StringBuilder sb = new StringBuilder(raw.Length);

            foreach (char c in raw)
            {
                if (c == '_' || c == '-' || c == ' ' || c == '#')
                    continue;

                sb.Append(c == ':' ? '=' : char.ToLowerInvariant(c));
            }

            return sb.ToString();
        }
    }
}
