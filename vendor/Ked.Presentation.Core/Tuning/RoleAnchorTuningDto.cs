using System;
using System.Collections.Generic;

namespace Ked.Presentation.Core
{
    // ─────────────────────────────────────────────────────────────────
    // ExportedTuning/presets/role-anchor.json의 전송 타입.
    // EditorJsonUtility 직렬화 모양 그대로다: {"MonoBehaviour": { "entries": [...] }}.
    // m_* 메타 필드는 담지 않는다(역직렬화가 무시한다).
    //
    // 이 파일을 tuning에 배선하는 것은 재작성이 원본과 다르게 간 지점이다.
    // 원본은 "엔트리가 전부 기본값(0/1)"이라 가정하고 Default로 접었는데,
    // 실측 결과 11건 중 2건이 기본값이 아니다(tyrant: (-30,-800)/5.0 · Amber: (330,0)/10.0).
    // ─────────────────────────────────────────────────────────────────

    [Serializable]
    public sealed class RoleAnchorTuningFileDto
    {
        public RoleAnchorTuningBodyDto MonoBehaviour;
    }

    [Serializable]
    public sealed class RoleAnchorTuningBodyDto
    {
        public List<RoleAnchorEntryDto> entries = new();

        /// <summary>
        /// (캐릭터, 옷) → 앵커 튜닝. 런타임 RoleAnchorTuningDBSO.TryGet과 같은 규약:
        /// 키는 Trim 후 소문자로 견준다(초상의 키 규칙 — PortraitKeyNormalizer). 찾는 차례는
        /// **그 옷의 항목 → 인물의 항목(옷 칸이 빈 것)**이다 — 이모지의 자리 표와 같은 꼴.
        /// 옷이 비면 기본 옷(a)으로 찾는다 — 그림을 고르는 규칙과 같다. 같은 키가 둘이면 **나중 것이 이긴다**
        /// (런타임 Build가 덮는다). 없으면 false — 호출자가 Default를 쓴다
        /// (엔트리 부재는 오류가 아니라 "기본값 캐릭터"라는 데이터 의미다).
        ///
        /// 옷의 항목은 완성된 값이다 — 옷에 적지 않은 칸을 인물의 값으로 채우는 일은 항목을 짓는 쪽
        /// (ProjectCharacters — docs/PLAN_player.md §5.2)이 한다. 여기서는 섞지 않는다.
        /// </summary>
        public bool TryGet(string characterKey, string variantKey, out NodeTargets.RoleAnchorTuning tuning)
        {
            tuning = NodeTargets.RoleAnchorTuning.Default;

            string character = PortraitKeyNormalizer.CharacterKey(characterKey);

            if (character.Length == 0)
                return false;

            string variant = PortraitKeyNormalizer.VariantKey(variantKey);

            if (variant.Length == 0)
                variant = PortraitKeyNormalizer.DefaultVariantKey;

            RoleAnchorEntryDto characterEntry = null;
            RoleAnchorEntryDto variantEntry = null;

            for (int i = 0; i < entries.Count; i++)
            {
                RoleAnchorEntryDto entry = entries[i];

                if (entry == null || PortraitKeyNormalizer.CharacterKey(entry.key) != character)
                    continue;

                string entryVariant = PortraitKeyNormalizer.VariantKey(entry.variant);

                if (entryVariant.Length == 0)
                    characterEntry = entry;
                else if (entryVariant == variant)
                    variantEntry = entry;
            }

            RoleAnchorEntryDto found = variantEntry ?? characterEntry;

            if (found == null)
                return false;

            tuning = new NodeTargets.RoleAnchorTuning(
                found.offset?.ToVec2() ?? Vec2.Zero,
                found.visualScale);

            return true;
        }
    }

    [Serializable]
    public sealed class RoleAnchorEntryDto
    {
        public string key;

        /// <summary>옷(변형) — 비면 그 인물의 모든 옷에 쓰이는 항목이다. 적으면 그 옷일 때만(플레이어 0.5부터 — N3).</summary>
        public string variant;

        public Float2Dto offset;
        public float visualScale;
    }
}