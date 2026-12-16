namespace Ked.Presentation.Core
{
    // ─────────────────────────────────────────────────────────────────
    // 모션 샘플링과 합성 — 정본은 여기다.
    //
    // 재생(호스트의 샘플러)과 툴 프리뷰와 정지 프레임(리듀서)이 전부 이 함수를 지난다.
    // 성분마다 CurveFunctions.Evaluate를 부르므로 AnimationCurve.Evaluate와 같은 값이다
    // (CurveFunctionsAnimationCurveParityTests).
    //
    // mode는 채널이 아니라 **호출부(커맨드)**가 준다 — 같은 클립을 relative로도 absolute로도 재생한다.
    // relative의 뜻은 종류마다 다르다: 위치·회전은 start + v, 배율은 start × v.
    // 그래서 중립값(Neutral)이 위치·회전은 0, 배율은 1이고, 없는 성분은 중립값으로 친다 — 시작값이 그대로 남는다.
    //
    // 규칙(EaseFunctions·CurveFunctions와 같다): 순수 함수, UnityEngine 타입 금지.
    // ─────────────────────────────────────────────────────────────────
    public static class MotionMath
    {
        /// <summary>relative에서 "아무 변화 없음"인 값. 위치·회전 0, 배율 1. 없는 성분은 이 값으로 샘플된다.</summary>
        public static float Neutral(MotionChannelKind kind)
            => kind == MotionChannelKind.Scale ? 1f : 0f;

        /// <summary>
        /// 채널의 원시 값. 없는 성분은 중립값이다 — 합성(Compose)이 "건드리지 않는다"로 읽는다.
        /// seconds는 키 범위 밖이면 끝값으로 클램프된다(CurveFunctions 규칙).
        /// </summary>
        public static Vec3 Sample(in MotionChannel channel, float seconds)
        {
            float neutral = Neutral(channel.Kind);

            return new Vec3(
                channel.HasX ? CurveFunctions.Evaluate(channel.X, seconds) : neutral,
                channel.HasY ? CurveFunctions.Evaluate(channel.Y, seconds) : neutral,
                channel.HasZ ? CurveFunctions.Evaluate(channel.Z, seconds) : neutral);
        }

        /// <summary>
        /// 세기를 곱한 원시 값 — 중립값에서 벗어난 만큼에 intensity를 곱한다. 위치 · 회전은 v × 세기,
        /// 배율은 1 + (v − 1) × 세기. 세기 1이면 Sample 그대로, 0이면 중립이다. 없는 성분은 중립값 그대로다.
        /// 화면 흔들림(shot_shake)이 같은 클립을 세기만 바꿔 튼다 — 흔들림 노드는 언제나 항등에서 시작하므로
        /// 이 값이 곧 노드에 쓰는 값이다.
        /// </summary>
        public static Vec3 SampleScaled(in MotionChannel channel, float seconds, float intensity)
        {
            float neutral = Neutral(channel.Kind);
            Vec3 sample = Sample(channel, seconds);

            return new Vec3(
                neutral + (sample.X - neutral) * intensity,
                neutral + (sample.Y - neutral) * intensity,
                neutral + (sample.Z - neutral) * intensity);
        }

        /// <summary>
        /// 시작값 위에 채널을 얹은 실제 값. 한 함수가 모션의 모양을 전부 정한다.
        ///   Relative : 위치·회전 start + v · 배율 start × v (없는 성분은 중립값이라 start 그대로)
        ///   Absolute : v, 없는 성분은 start 유지
        /// 첫 키가 중립값이 아니면 첫 프레임부터 그만큼 움직인다("지금 값 +140에서 시작") — 그것도 뜻이다.
        /// </summary>
        public static Vec3 Compose(in MotionChannel channel, MotionChannelMode mode, Vec3 start, float seconds)
            => Apply(channel, mode, start, Sample(channel, seconds));

        /// <summary>
        /// 트는 법(길이 · 세기 · 좌우)을 입힌 원시 값. 시각은 길이 배율로 나누고, 세기는 중립값에서 벗어난 만큼에 곱하고
        /// (SampleScaled), flip은 위치의 가로와 회전(Y · Z)의 부호를 뒤집는다 — 배율은 좌우가 없다.
        /// 배율 1 · flip 없음이면 Sample과 비트까지 같다. absolute는 세기 · flip을 받지 않는다(MotionPlayToken이 막는다).
        /// </summary>
        public static Vec3 Sample(in MotionChannel channel, in MotionPlay play, float seconds)
            => Played(channel, play, Sample(channel, play.ClipTime(seconds)));

        /// <summary>시작값 위에 트는 법을 입힌 채널을 얹은 실제 값 — 재생의 샘플러가 프레임마다 부른다.</summary>
        public static Vec3 Compose(in MotionChannel channel, in MotionPlay play, Vec3 start, float seconds)
            => Apply(channel, play.Mode, start, Sample(channel, play, seconds));

        /// <summary>
        /// 채널의 종점 — 마지막 키를 합성한 값. 규칙이 "마지막 키 Time = 길이"를 보장하므로
        /// Compose(duration)과 같지만, 길이를 몰라도 되게 키에서 직접 읽는다.
        /// </summary>
        public static Vec3 EndValue(in MotionChannel channel, MotionChannelMode mode, Vec3 start)
        {
            float neutral = Neutral(channel.Kind);

            Vec3 last = new(
                channel.HasX ? channel.X[channel.X.Length - 1].Value : neutral,
                channel.HasY ? channel.Y[channel.Y.Length - 1].Value : neutral,
                channel.HasZ ? channel.Z[channel.Z.Length - 1].Value : neutral);

            return Apply(channel, mode, start, last);
        }

        /// <summary>트는 법을 입힌 종점 — 마지막 키에 세기 · 좌우를 입혀 합성한다. 길이 배율은 종점에 관여하지 않는다.</summary>
        public static Vec3 EndValue(in MotionChannel channel, in MotionPlay play, Vec3 start)
        {
            float neutral = Neutral(channel.Kind);

            Vec3 last = new(
                channel.HasX ? channel.X[channel.X.Length - 1].Value : neutral,
                channel.HasY ? channel.Y[channel.Y.Length - 1].Value : neutral,
                channel.HasZ ? channel.Z[channel.Z.Length - 1].Value : neutral);

            return Apply(channel, play.Mode, start, Played(channel, play, last));
        }

        private static Vec3 Played(in MotionChannel channel, in MotionPlay play, Vec3 v)
        {
            if (play.Mode != MotionChannelMode.Relative)
                return v;

            if (play.Strength != 1f)
            {
                float neutral = Neutral(channel.Kind);

                v = new Vec3(
                    neutral + (v.X - neutral) * play.Strength,
                    neutral + (v.Y - neutral) * play.Strength,
                    neutral + (v.Z - neutral) * play.Strength);
            }

            if (!play.Flip)
                return v;

            return channel.Kind switch
            {
                MotionChannelKind.Position => new Vec3(-v.X, v.Y, v.Z),
                MotionChannelKind.Euler => new Vec3(v.X, -v.Y, -v.Z),
                _ => v,
            };
        }

        private static Vec3 Apply(in MotionChannel channel, MotionChannelMode mode, Vec3 start, Vec3 v)
        {
            if (mode == MotionChannelMode.Relative)
                return channel.Kind == MotionChannelKind.Scale ? Vec3.Scale(start, v) : start + v;

            return new Vec3(
                channel.HasX ? v.X : start.X,
                channel.HasY ? v.Y : start.Y,
                channel.HasZ ? v.Z : start.Z);
        }

        /// <summary>
        /// 채널의 타깃 — 트윈 종점·상태 폴드 두 갈래가 같은 값을 본다. commit 모션에서만 뜻이 있다
        /// (restore는 남기는 것이 없다 — 호출부가 End를 보고 부르지 않는다).
        /// 종류가 NodeTargetKind로 가는 자리는 여기 하나다.
        /// </summary>
        public static NodeTarget TargetFor(in MotionChannel channel, MotionChannelMode mode, string nodeKey, Vec3 start)
            => TargetFor(channel, new MotionPlay(mode), nodeKey, start);

        /// <summary>트는 법을 입힌 타깃 — 재생과 폴드가 이것을 부른다.</summary>
        public static NodeTarget TargetFor(in MotionChannel channel, in MotionPlay play, string nodeKey, Vec3 start)
        {
            Vec3 end = EndValue(channel, play, start);

            return channel.Kind switch
            {
                MotionChannelKind.Position => NodeTarget.AnchoredPosition(nodeKey, end.XY),
                MotionChannelKind.Scale => NodeTarget.LocalScaleXY(nodeKey, end.XY),
                MotionChannelKind.Euler => NodeTarget.LocalEuler(nodeKey, end),
                _ => throw new System.ArgumentOutOfRangeException(nameof(channel), channel.Kind, "모르는 채널 종류"),
            };
        }

        /// <summary>채널 종류에 맞는 시작값을 노드 상태에서 읽는다 — Position은 z=0, Scale은 z를 그대로 든다.</summary>
        public static Vec3 StartOf(in MotionChannel channel, in RectNodeState state)
            => channel.Kind switch
            {
                MotionChannelKind.Position => new Vec3(state.AnchoredPosition, 0f),
                MotionChannelKind.Scale => state.LocalScale,
                MotionChannelKind.Euler => state.LocalEulerAngles,
                _ => throw new System.ArgumentOutOfRangeException(nameof(channel), channel.Kind, "모르는 채널 종류"),
            };
    }
}
