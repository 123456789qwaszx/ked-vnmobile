using System;

namespace Ked.Presentation.Core
{
    // ─────────────────────────────────────────────────────────────────
    // presets/layer-profile.json의 전송 타입 — 슬롯의 깊이(level 눈금 — DepthLevelLabels)에 대한 반응 곡선의 표본.
    // 표본은 깊이 오름차순이어야 한다. LayerProfileCurve.FromDto가 검증한다.
    // ─────────────────────────────────────────────────────────────────

    [Serializable]
    public sealed class LayerProfileFileDto
    {
        public LayerProfileSampleDto[] samples;
    }

    [Serializable]
    public sealed class LayerProfileSampleDto
    {
        public float depth;
        public Float2Dto focusSpreadPerZoom;
        public Float2Dto panResponse;
        public float zoomScaleResponse;

        // 트랙 · 달리의 층 반응. 옛 파일에는 없다 — 없으면 0이다(트랙 · 달리에 인물처럼 반응한다).
        public Float2Dto trackResponse;
        public float dollyScaleResponse;
    }
}
