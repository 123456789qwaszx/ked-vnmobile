using System;

namespace Ked.Presentation.Core
{
    // ─────────────────────────────────────────────────────────────────
    // 앵커 곡선 — 앵커(가로, 값)의 값만으로 모양이 정해지는 부드러운 보간.
    //
    // 깊이 → 크기 · Y가 쓴다(docs/PLAN_slot-depth.md §4): "깊이 얼마일 때 값은 이것"이라는 앵커를 몇 개 놓으면
    // 그 사이는 여기서 잇는다. 접선은 저장하지 않는다 — 앵커를 옮기면 곡선이 따라온다.
    //
    // 식은 단조 3차 에르미트(PCHIP — Fritsch–Carlson)다:
    //   · 앵커를 정확히 지난다.
    //   · 앵커 사이에서 값이 앵커를 넘어 튀지 않는다 — 양옆 앵커가 오르면 사이도 오르기만 한다.
    //   · 앵커가 둘이면 직선, 하나면 상수다.
    //   · 양 끝 밖은 끝 앵커의 기울기로 곧게 이어 간다(설계 구간 밖의 깊이도 거부하지 않는다).
    //
    // 재생(유니티) · 폴드 · 툴의 미리보기가 모두 이 함수 하나를 지난다 — 유니티 AnimationCurve를 흉내 내지 않는다.
    // ─────────────────────────────────────────────────────────────────
    public static class AnchorCurve
    {
        /// <summary>
        /// xs는 오름차순(같은 값 없음), ys는 같은 길이. x에서의 값을 낸다.
        /// 앵커가 없으면 예외 — 부르는 쪽이 "곡선이 없다"를 따로 다룬다.
        /// </summary>
        public static float Evaluate(float[] xs, float[] ys, float x)
        {
            if (xs == null || ys == null || xs.Length == 0 || xs.Length != ys.Length)
                throw new ArgumentException("앵커 곡선에 앵커가 없거나 가로 · 값의 수가 다르다.");

            int n = xs.Length;

            if (n == 1)
                return ys[0];

            if (x <= xs[0])
                return ys[0] + SlopeAt(xs, ys, 0) * (x - xs[0]);

            if (x >= xs[n - 1])
                return ys[n - 1] + SlopeAt(xs, ys, n - 1) * (x - xs[n - 1]);

            int k = 0;
            while (k < n - 2 && x > xs[k + 1])
                k++;

            float h = xs[k + 1] - xs[k];
            float t = (x - xs[k]) / h;
            float t2 = t * t;
            float t3 = t2 * t;

            float m0 = SlopeAt(xs, ys, k) * h;
            float m1 = SlopeAt(xs, ys, k + 1) * h;

            return (2f * t3 - 3f * t2 + 1f) * ys[k]
                   + (t3 - 2f * t2 + t) * m0
                   + (-2f * t3 + 3f * t2) * ys[k + 1]
                   + (t3 - t2) * m1;
        }

        // 앵커 i에서의 기울기 — 양옆 구간의 할선에서 푼다(모양을 지키는 조화 평균).
        private static float SlopeAt(float[] xs, float[] ys, int i)
        {
            int n = xs.Length;

            if (n == 2)
                return Secant(xs, ys, 0);

            if (i == 0)
                return EndSlope(xs[1] - xs[0], xs[2] - xs[1], Secant(xs, ys, 0), Secant(xs, ys, 1));

            if (i == n - 1)
                return EndSlope(xs[n - 1] - xs[n - 2], xs[n - 2] - xs[n - 3], Secant(xs, ys, n - 2), Secant(xs, ys, n - 3));

            float before = Secant(xs, ys, i - 1);
            float after = Secant(xs, ys, i);

            // 양옆의 방향이 다르거나 한쪽이 평평하면 이 앵커는 꼭대기 · 바닥이다 — 기울기 0.
            if (before * after <= 0f)
                return 0f;

            float hBefore = xs[i] - xs[i - 1];
            float hAfter = xs[i + 1] - xs[i];
            float w1 = 2f * hAfter + hBefore;
            float w2 = hAfter + 2f * hBefore;

            return (w1 + w2) / (w1 / before + w2 / after);
        }

        // 끝 앵커의 기울기 — 끝 구간(h0 · d0)과 그 다음 구간(h1 · d1)의 세 점 식. 끝 구간의 방향을 거스르지 않게 누른다.
        private static float EndSlope(float h0, float h1, float d0, float d1)
        {
            float slope = ((2f * h0 + h1) * d0 - h0 * d1) / (h0 + h1);

            if (slope * d0 <= 0f)
                return 0f;

            if (d0 * d1 <= 0f && Math.Abs(slope) > 3f * Math.Abs(d0))
                return 3f * d0;

            return slope;
        }

        private static float Secant(float[] xs, float[] ys, int k)
            => (ys[k + 1] - ys[k]) / (xs[k + 1] - xs[k]);
    }
}
