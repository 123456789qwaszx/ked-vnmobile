namespace Ked.Presentation.Core
{
    // ─────────────────────────────────────────────────────────────────
    // 깊이 눈금(level)의 이름 — 코드의 생략값과 시험이 쓰는 상수다.
    //
    // 대본은 깊이를 숫자로만 적는다(2026-12-12 — 라벨을 걷었다, docs/PLAN_slot-depth.md).
    // far · back · mid · front · close는 층이 다섯이던 때의 이름이고, 깊이는 이제 0 ~ 20의 숫자 하나다.
    // 깊이의 진실은 커브(presets/depth.json의 앵커) 한 장이고, 이 이름들은 그 위의 자리일 뿐이다.
    // ─────────────────────────────────────────────────────────────────
    public static class DepthLevelLabels
    {
        /// <summary>
        /// 눈금. 커브 설계 구간은 [0,20]이다 — far 0 · back 10 · mid 14 · front 16 · close 20.
        /// 생략값: 인물 slot은 Mid, 배경 bg_spawn은 Far.
        /// </summary>
        public const float Far = 0f;
        public const float Back = 10f;
        public const float Mid = 14f;
        public const float Front = 16f;
        public const float Close = 20f;

        /// <summary>
        /// 깊이 토큰 → 레벨. 숫자만 받는다 — depth의 둘째 칸 · slot의 셋째 칸 · bg_spawn의 넷째 칸이 이것을 지난다.
        /// 재생(브리지)과 폴드가 이 한 곳을 지나므로 토큰에서 둘이 갈리지 않는다.
        /// </summary>
        public static bool TryParseLevel(string token, out float level)
            => NumberToken.TryParseFloat(token, out level);

        /// <summary>
        /// 슬롯의 처음 깊이. 생략하면 fallback(인물 Mid · 배경 Far)이고 true다.
        /// 읽지 못하면 false와 fallback — 호출부가 소리를 낸다.
        /// </summary>
        public static bool TryParseSlotDepth(string token, float fallback, out float level)
        {
            if (string.IsNullOrWhiteSpace(token))
            {
                level = fallback;
                return true;
            }

            if (TryParseLevel(token, out level))
                return true;

            level = fallback;
            return false;
        }
    }
}
