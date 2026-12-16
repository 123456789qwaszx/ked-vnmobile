using System.Collections.Generic;

namespace Ked.Presentation.Core
{
    /// <summary>
    /// 모션을 한 번 트는 법 — 클립은 그대로 두고 줄마다 달리 주는 값이다(ked-story-tools docs/PLAN.md §2.6 G5).
    ///
    ///   Mode      키 값을 읽는 법(relative | absolute). 클립은 mode를 모른다(motions/2)
    ///   Length    길이 배율 — 몇 배로 길게 도는가. 1.2면 1.2배 느리다
    ///   Strength  세기 배율 — 움직인 만큼(중립값에서 벗어난 만큼)에 곱한다
    ///   Flip      좌우 반대 — 위치의 가로와 회전(Y · Z)의 부호를 뒤집는다
    ///
    /// 재생(MotionCommandCharR)과 정지 프레임(StageReducer.ApplyMotion)이 같은 값을 MotionMath에 건넨다.
    /// 값은 생성자로만 만든다 — default(MotionPlay)는 길이 0이라 쓰지 않는다.
    /// </summary>
    public readonly struct MotionPlay
    {
        /// <summary>길이 · 세기 배율의 범위. 밖의 값은 잘라 낸다(MotionPlayToken).</summary>
        public const float MinScale = 0.5f;
        public const float MaxScale = 2f;

        public readonly MotionChannelMode Mode;
        public readonly float Length;
        public readonly float Strength;
        public readonly bool Flip;

        public MotionPlay(MotionChannelMode mode, float length = 1f, float strength = 1f, bool flip = false)
        {
            Mode = mode;
            Length = length;
            Strength = strength;
            Flip = flip;
        }

        /// <summary>이 트는 법으로 도는 길이(초) — 클립의 길이 × 길이 배율.</summary>
        public float DurationOf(float clipSeconds) => clipSeconds * Length;

        /// <summary>재생 시각(초)을 클립의 시각으로.</summary>
        public float ClipTime(float seconds) => Length == 1f ? seconds : seconds / Length;
    }

    /// <summary>
    /// motion 커맨드의 이름 뒤 인자 — <c>[relative|absolute] [flip] [길이 배율] [세기 배율]</c>.
    /// 낱말(읽는 법 · flip)은 적었을 때만 자리를 차지한다(명세 표의 Flag). 그래서 옛 대본
    /// (<c>motion s1 nod</c> · <c>motion s1 nod absolute</c>)이 그대로 읽힌다. 파서(재생)와 리듀서(정지 프레임)가 이 한 곳을 지난다.
    /// </summary>
    public static class MotionPlayToken
    {
        public const string Flip = "flip";

        /// <summary>
        /// args의 from번째부터 읽는다. 읽지 못하면 false와 problem(이 커맨드는 틀지 않는다).
        /// 범위 밖의 배율은 잘라 내고 warning에 적는다 — 소리는 호출부가 낸다.
        /// </summary>
        public static bool TryParse(IReadOnlyList<string> args, int from, out MotionPlay play, out string problem, out string warning)
        {
            play = new MotionPlay(MotionModeToken.Default);
            problem = null;
            warning = null;

            int at = from;
            MotionChannelMode mode = MotionModeToken.Default;
            bool modeWritten = false;
            bool flip = false;
            float length = 1f;
            float strength = 1f;

            if (IsModeWord(Token(args, at)))
            {
                MotionModeToken.TryParse(Token(args, at), out mode);
                modeWritten = true;
                at++;
            }

            if (IsWord(Token(args, at), Flip))
            {
                flip = true;
                at++;
            }

            if (Token(args, at) != null)
            {
                if (!TryScale(Token(args, at), "길이 배율", modeWritten || flip, out length, ref problem, ref warning))
                    return false;

                at++;
            }

            if (Token(args, at) != null)
            {
                if (!TryScale(Token(args, at), "세기 배율", true, out strength, ref problem, ref warning))
                    return false;

                at++;
            }

            if (Token(args, at) != null)
            {
                problem = $"남는 인자 '{Token(args, at)}' — motion 슬롯 이름 [relative|absolute] [flip] [길이 배율] [세기 배율]";
                return false;
            }

            if (mode == MotionChannelMode.Absolute && (flip || strength != 1f))
            {
                problem = "absolute에는 세기 배율과 flip을 쓸 수 없다 — 절대값에는 '움직인 만큼'이 없다";
                return false;
            }

            play = new MotionPlay(mode, length, strength, flip);
            return true;
        }

        private static bool TryScale(string token, string label, bool wordsDone, out float value, ref string problem, ref string warning)
        {
            if (IsModeWord(token) || IsWord(token, Flip))
            {
                value = 1f;
                problem = $"'{token}'의 자리가 아니다 — 차례는 [relative|absolute] [flip] [길이 배율] [세기 배율]이다";
                return false;
            }

            if (!NumberToken.TryParseFloat(token, out value))
            {
                problem = wordsDone
                    ? $"{label}을 읽지 못했다 ('{token}')"
                    : $"'{token}'을 읽지 못했다 — mode는 relative|absolute, 좌우 반대는 flip, 그 뒤는 길이 배율 · 세기 배율(수)이다";
                return false;
            }

            if (value < MotionPlay.MinScale || value > MotionPlay.MaxScale)
            {
                float cut = value < MotionPlay.MinScale ? MotionPlay.MinScale : MotionPlay.MaxScale;
                string note = $"{label} {token}은 {MotionPlay.MinScale}~{MotionPlay.MaxScale} 밖이다 — {cut}로 잘라 낸다";

                warning = warning == null ? note : warning + " / " + note;
                value = cut;
            }

            return true;
        }

        // 빈 글은 적지 않은 것이다(StageCommand.Arg와 같다) — 브리지는 생략한 자리를 null로 넘긴다.
        private static string Token(IReadOnlyList<string> args, int index)
            => args != null && index >= 0 && index < args.Count && !string.IsNullOrWhiteSpace(args[index]) ? args[index].Trim() : null;

        private static bool IsModeWord(string token)
            => IsWord(token, MotionModeToken.Relative) || IsWord(token, MotionModeToken.Absolute);

        private static bool IsWord(string token, string word)
            => token != null && string.Equals(token, word, System.StringComparison.OrdinalIgnoreCase);
    }
}
