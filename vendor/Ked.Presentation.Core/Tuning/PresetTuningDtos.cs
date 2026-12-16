using System;
using System.Collections.Generic;

namespace Ked.Presentation.Core
{
    // ─────────────────────────────────────────────────────────────────
    // presets/depth.json · presets/focus-tuning.json의 전송 타입.
    // EditorJsonUtility 직렬화 모양 그대로다: {"MonoBehaviour": { ...필드... }}.
    // m_* 메타 필드는 담지 않는다(역직렬화가 무시한다).
    // 필드 의미·단위는 ExportedTuning/schema.md가 규범이다.
    // ─────────────────────────────────────────────────────────────────

    [Serializable]
    public sealed class DepthTuningFileDto
    {
        public DepthLevelTuningDto MonoBehaviour;
    }

    // ── 깊이의 앵커 (presets/depth.json) ──────────────────────────────
    //
    // 깊이 → 크기 · Y는 앵커의 목록 하나다: "깊이 얼마일 때 배율 · Y는 이것". 그 사이는 AnchorCurve가 잇는다
    // (접선을 저장하지 않는다 — 유니티 AnimationCurve가 아니다). 라벨(far · mid …)은 이 곡선 위의 눈금이다(DepthLevelLabels).
    // 런타임 CharacterDepthTuningSO.ResolveLevel과 같은 함수 · 같은 하한을 지난다.

    [Serializable]
    public sealed class DepthLevelTuningDto
    {
        public List<DepthAnchorDto> anchors = new();

        public bool TryResolve(float level, out float depthY, out float depthScale)
        {
            depthY = 0f;
            depthScale = 0f;

            if (anchors == null || anchors.Count == 0)
                return false;

            DepthAnchors.Sorted(anchors, a => a.depth, a => a.scale, a => a.y, out float[] depths, out float[] scales, out float[] ys);

            depthY = AnchorCurve.Evaluate(depths, ys, level);
            depthScale = DepthAnchors.ClampScale(AnchorCurve.Evaluate(depths, scales, level));

            return true;
        }
    }

    [Serializable]
    public sealed class DepthAnchorDto
    {
        /// <summary>깊이(level 눈금 — 설계 구간 0 ~ 20).</summary>
        public float depth;

        /// <summary>그 깊이에서의 배율.</summary>
        public float scale;

        /// <summary>그 깊이에서의 Y(px — 위가 +).</summary>
        public float y;
    }

    /// <summary>앵커 목록을 곡선에 넘길 꼴(깊이 오름차순의 배열 셋)로 편다 — 폴드와 런타임이 같은 차례 · 같은 하한을 쓴다.</summary>
    public static class DepthAnchors
    {
        /// <summary>배율의 하한 — 0 이하로 내려가 그림이 뒤집히지 않게.</summary>
        public const float MinScale = 0.0001f;

        public static float ClampScale(float scale) => scale < MinScale ? MinScale : scale;

        /// <summary>깊이 오름차순으로 편다. 같은 깊이의 앵커는 뒤의 것이 이긴다(목록의 차례).</summary>
        public static void Sorted<T>(
            IReadOnlyList<T> anchors, Func<T, float> depthOf, Func<T, float> scaleOf, Func<T, float> yOf,
            out float[] depths, out float[] scales, out float[] ys)
        {
            SortedDictionary<float, T> byDepth = new();

            for (int i = 0; i < anchors.Count; i++)
                byDepth[depthOf(anchors[i])] = anchors[i];

            depths = new float[byDepth.Count];
            scales = new float[byDepth.Count];
            ys = new float[byDepth.Count];

            int k = 0;
            foreach (KeyValuePair<float, T> pair in byDepth)
            {
                depths[k] = pair.Key;
                scales[k] = scaleOf(pair.Value);
                ys[k] = yOf(pair.Value);
                k++;
            }
        }
    }

    [Serializable]
    public sealed class FocusTuningFileDto
    {
        public FocusTuningBodyDto MonoBehaviour;
    }

    [Serializable]
    public sealed class FocusTuningBodyDto
    {
        public FocusOffsetSetDto baseOffsets;
        public List<FocusEntryDto> entries = new();

        public bool TryGetEntry(string characterKey, out FocusEntryDto entry)
        {
            if (!string.IsNullOrWhiteSpace(characterKey))
            {
                string key = characterKey.Trim();

                for (int i = 0; i < entries.Count; i++)
                {
                    if (string.Equals(entries[i]?.key?.Trim(), key, StringComparison.Ordinal))
                    {
                        entry = entries[i];
                        return true;
                    }
                }
            }

            entry = null;
            return false;
        }
    }

    [Serializable]
    public sealed class FocusEntryDto
    {
        public string key;
        public Float2Dto defaultOffset;
        public FocusOffsetSetDto offsets;
    }

    [Serializable]
    public sealed class FocusOffsetSetDto
    {
        public Float2Dto feet;
        public Float2Dto body;
        public Float2Dto bust;
        public Float2Dto face;
        public Float2Dto faceAura;
        public Float2Dto handLeft;
        public Float2Dto handRight;

        public bool TryGet(string presetName, out Vec2 offset)
        {
            Float2Dto value = presetName switch
            {
                "feet" => feet,
                "body" => body,
                "bust" => bust,
                "face" => face,
                "faceAura" => faceAura,
                "handLeft" => handLeft,
                "handRight" => handRight,
                _ => null,
            };

            offset = value?.ToVec2() ?? Vec2.Zero;
            return value != null;
        }
    }

    /// <summary>
    /// focus 프리셋 어휘. 런타임 CharacterFocusPreset과의 대응은 값으로 잇는다.
    ///
    /// 코어는 정규 이름만 안다(bust · body · face …). 모르는 이름은 조용히 넘기지 않는다.
    /// </summary>
    public static class FocusPresetName
    {
        /// <summary>yarn 토큰("bust") 정규화. 모르면 false — 추측 보정하지 않는다.</summary>
        public static bool TryNormalizeToken(string token, out string name)
        {
            name = (token ?? "").Trim().ToLowerInvariant() switch
            {
                "feet" => "feet",
                "body" => "body",
                "bust" => "bust",
                "face" => "face",
                "face_aura" or "faceaura" => "faceAura",
                "hand_left" or "handleft" => "handLeft",
                "hand_right" or "handright" => "handRight",
                _ => null,
            };

            return name != null;
        }
    }
}
