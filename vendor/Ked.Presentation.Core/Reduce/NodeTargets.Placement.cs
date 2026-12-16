using System.Collections.Generic;

namespace Ked.Presentation.Core
{
    /// <summary>
    /// 화면 지점 프리셋의 rig-space 좌표. 초점을 무대 지점에 놓는 값을 도구가 풀 때 쓴다(NodeTargets.TrySolveFocusPlacement).
    ///
    /// 주의: 이 비율은 게임별 값이므로 원칙적으로는 tuning 데이터가 맞다(target-boundary.md 백로그).
    /// 화면 지점 덧그림(Samples의 ScreenFocusGridOverlay)은 사본을 두지 않고 이 이름 · 좌표를 부른다.
    /// </summary>
    public static class ScreenPointRatios
    {
        /// <summary>TryResolve가 아는 이름 전부 — 바깥 아홉(가운데 · 변 · 모서리)과 안 넷.</summary>
        public static readonly string[] Names =
        {
            "center", "left", "right", "top", "bottom",
            "tl", "tr", "bl", "br",
            "inner_tl", "inner_tr", "inner_bl", "inner_br",
        };

        public const float OuterXRatio = 0.24f;
        public const float OuterYRatio = 0.16f;
        public const float InnerXRatio = 0.14f;
        public const float InnerYRatio = 0.09f;

        /// <summary>지점 이름 → rig-space 좌표. 모르면 false.</summary>
        public static bool TryResolve(Vec2 frameSize, string pointName, out Vec2 point)
        {
            float ox = frameSize.X * OuterXRatio;
            float oy = frameSize.Y * OuterYRatio;
            float ix = frameSize.X * InnerXRatio;
            float iy = frameSize.Y * InnerYRatio;

            switch ((pointName ?? "").Trim().ToLowerInvariant())
            {
                case "center": point = Vec2.Zero; return true;

                case "left": point = new Vec2(-ox, 0f); return true;
                case "right": point = new Vec2(ox, 0f); return true;
                case "top": point = new Vec2(0f, oy); return true;
                case "bottom": point = new Vec2(0f, -oy); return true;

                case "tl": point = new Vec2(-ox, oy); return true;
                case "tr": point = new Vec2(ox, oy); return true;
                case "bl": point = new Vec2(-ox, -oy); return true;
                case "br": point = new Vec2(ox, -oy); return true;

                case "inner_tl": point = new Vec2(-ix, iy); return true;
                case "inner_tr": point = new Vec2(ix, iy); return true;
                case "inner_bl": point = new Vec2(-ix, -iy); return true;
                case "inner_br": point = new Vec2(ix, -iy); return true;

                default: point = Vec2.Zero; return false;
            }
        }
    }

    /// <summary>
    /// focus 로컬 오프셋 해석 — 런타임 CharacterFocusTuningDBSO.ResolveOffset과 같은 합:
    ///   base[preset] + entry(character).defaultOffset + entry.offsets[preset] + 커맨드 오프셋
    ///
    /// 주의: 좌우 반전(mirror)은 폴드에 없다 — 뒤집힌 인물의 초점은 호출부가 오프셋의 x를 뒤집어 넘긴다
    /// (NodeTargets.TrySolveFocusPlacement의 오프셋을 받는 꼴).
    /// </summary>
    public static class FocusOffsetMath
    {
        public static Vec2 Resolve(
            FocusTuningBodyDto tuning,
            string characterKey,
            string presetName,
            Vec2 commandOffset)
        {
            Vec2 offset = Vec2.Zero;

            if (tuning?.baseOffsets != null && tuning.baseOffsets.TryGet(presetName, out Vec2 baseOffset))
                offset += baseOffset;

            if (tuning != null && characterKey != null && tuning.TryGetEntry(characterKey, out FocusEntryDto entry))
            {
                if (entry.defaultOffset != null)
                    offset += entry.defaultOffset.ToVec2();

                if (entry.offsets != null && entry.offsets.TryGet(presetName, out Vec2 presetOffset))
                    offset += presetOffset;
            }

            return offset + commandOffset;
        }
    }

    public static partial class NodeTargets
    {
        // ── 리그의 세 덩어리가 받는 커맨드의 표적 노드 (docs/PLAN_rig-layers.md §3 · §4) ──

        /// <summary>포커스 — 대화할 때만 서는 자리. focus_move · focus_rotate · focus_scale이 절대값으로 놓는다.</summary>
        public const string FocusTrackNodeId = "CharFocus_Track";
        public const string FocusRotationNodeId = "CharFocus_Rotation";
        public const string FocusScaleNodeId = "CharFocus_Scale";

        /// <summary>슬롯 — 무대 위의 본래 자리. place가 절대값으로 놓는다(배경 슬롯은 bg_move가 상대값으로 민다).</summary>
        public const string SlotTrackNodeId = "CharSlot_Track";

        /// <summary>
        /// 슬롯 — 본래 자리 위의 움직임(docs/PLAN_move-axes.md). 가로(Move_X)와 세로(Move_Y)가 다른 노드라 함께 돈다.
        /// 회전 · 깊이보다 위라 어느 기울기 · 크기에서나 화면 값 그대로다.
        /// </summary>
        public const string SlotMoveXNodeId = "CharSlot_Move_X";
        public const string SlotMoveYNodeId = "CharSlot_Move_Y";

        /// <summary>
        /// 슬롯의 움직임 커맨드(left · right · up · down) → 노드와 방향(단위 벡터). 넷이 아니면 false.
        /// 값은 상대다 — 지금 값에서 방향 × 거리만큼 민다(쌓인다). 런타임 파서와 폴드가 이 표 하나를 본다.
        /// </summary>
        public static bool TryGetSlotMove(string commandName, out string nodeId, out Vec2 direction)
        {
            switch (commandName)
            {
                case "left": nodeId = SlotMoveXNodeId; direction = new Vec2(-1f, 0f); return true;
                case "right": nodeId = SlotMoveXNodeId; direction = new Vec2(1f, 0f); return true;
                case "up": nodeId = SlotMoveYNodeId; direction = new Vec2(0f, 1f); return true;
                case "down": nodeId = SlotMoveYNodeId; direction = new Vec2(0f, -1f); return true;
                default: nodeId = null; direction = Vec2.Zero; return false;
            }
        }

        /// <summary>초상의 깊이 — 그 사람의 크기. size가 놓는다.</summary>
        public const string DepthOffsetNodeId = "CharacterPortrait_DepthOffset";
        public const string DepthScaleNodeId = "CharacterPortrait_DepthScale";

        /// <summary>초점(가슴 · 얼굴 점)을 재는 노드 — 깊이 아래다. 크기를 바꾸면 초점도 따라온다.</summary>
        public const string FocusMeasureNodeId = "CharacterPortrait_VisualOffset";

        // ── 초점을 무대 지점에 놓는 값 — 도구의 보조 계산 ───────────────────
        //
        // 커맨드가 아니다(docs/PLAN_rig-layers.md L11). 대본에는 풀린 값이 적힌다 — place 슬롯 x y(본래 자리) 이거나
        // focus_move 슬롯 x y(대화할 때만 서는 자리). 그 값을 내는 순수 함수가 이것이고, 부르는 쪽은 저작 도구다.
        // 무대 지점은 카메라가 중립일 때 그 화면 지점과 겹치는 무대 위 자리다. 이 노드 트리에는 카메라 ·
        // 깊이 층 프레이밍 노드가 없다 — 그것이 곧 카메라 중립이다.

        /// <param name="moveNodeId">값을 풀 이동 노드 — SlotTrackNodeId(place) 또는 FocusTrackNodeId(focus_move).</param>
        public static bool TrySolveFocusPlacement(
            StageState state,
            string slotKey,
            string characterKey,
            string focusPresetName,
            string screenPointName,
            FocusTuningBodyDto focusTuning,
            string moveNodeId,
            out Vec2 anchoredPosition,
            out string reason)
        {
            anchoredPosition = Vec2.Zero;

            if (!ScreenPointRatios.TryResolve(state.Nodes.RootSpace.Size, screenPointName, out Vec2 desired))
            {
                reason = $"화면 지점 '{screenPointName}'을 모른다";
                return false;
            }

            Vec2 focusOffset = FocusOffsetMath.Resolve(focusTuning, characterKey, focusPresetName, Vec2.Zero);

            return TrySolveFocusPlacement(state, slotKey, focusOffset, desired, moveNodeId, out anchoredPosition, out reason);
        }

        /// <summary>
        /// 초점을 무대 지점에 두는 <c>place</c> 값 — 쌓인 움직임을 걷고(<c>move_reset</c>) 다시 세울 때(docs/PLAN_move-axes.md §4.3 · §10).
        /// 자리 노드(Track · Move_X · Move_Y)는 회전 · 깊이 · 포커스의 회전 · 배율보다 위라 자리를 옮기면 초점이 그대로 평행이동한다 —
        /// 그래서 지금의 초점 하나로 답이 닫힌다. Track을 푸는 TrySolveFocusPlacement와 같은 답이다(시험이 고정한다).
        /// </summary>
        /// <param name="slotTrack">CharSlot_Track의 지금 값(정착값).</param>
        /// <param name="slotMove">CharSlot_Move_X + CharSlot_Move_Y의 지금 값(정착값).</param>
        /// <param name="focusInRigSpace">초점의 지금 무대 좌표(카메라 중립).</param>
        /// <param name="desiredInRigSpace">초점을 둘 무대 지점.</param>
        public static Vec2 PlaceForFocusAt(Vec2 slotTrack, Vec2 slotMove, Vec2 focusInRigSpace, Vec2 desiredInRigSpace)
            => slotTrack + slotMove + (desiredInRigSpace - focusInRigSpace);

        /// <summary>초점의 로컬 오프셋과 무대 지점을 값으로 받는 꼴 — 좌우 반전처럼 호출부가 오프셋을 손본 뒤 부를 때.</summary>
        public static bool TrySolveFocusPlacement(
            StageState state,
            string slotKey,
            Vec2 focusLocalOffset,
            Vec2 desiredInRigSpace,
            string moveNodeId,
            out Vec2 anchoredPosition,
            out string reason)
        {
            anchoredPosition = Vec2.Zero;

            string measureKey = StageState.NodeKeyOf(slotKey, FocusMeasureNodeId);
            string moveKey = StageState.NodeKeyOf(slotKey, moveNodeId);

            List<string> chainKeys = new();
            RectNodeState[] chain = state.Nodes.BuildChainTo(measureKey, chainKeys);

            int moveIndex = chainKeys.IndexOf(moveKey);

            if (moveIndex < 0)
            {
                reason = $"이동 축 '{moveKey}'가 측정 체인에 없다";
                return false;
            }

            anchoredPosition = SettledFocusMath.SolveFocusPlacement(
                chain,
                state.Nodes.RootSpace,
                moveIndex,
                focusLocalOffset,
                desiredInRigSpace,
                state.Nodes.GetState(moveKey).AnchoredPosition);

            reason = null;
            return true;
        }

        // ── depth ───────────────────────────────────────────────
        //
        // depth — 슬롯의 깊이 숫자에서 크기를 푼다: 깊이의 Y(DepthOffset)와 배율(DepthScale). 무대를 재지 않는다 —
        // 커브가 낸 값이 곧 목표다. 깊이는 초상만 곱한다: 슬롯의 자리 · 움직임(place · left · right · up · down)은 그대로다.
        // size · x배율 · keep_y는 걷었다(docs/PLAN_slot-depth.md D4 · D5).

        public static bool TrySetDepth(
            string slotKey,
            float level,
            DepthLevelTuningDto depthLevel,
            out NodeTarget depthOffsetTarget,
            out NodeTarget depthScaleTarget,
            out string reason)
        {
            depthOffsetTarget = default;
            depthScaleTarget = default;

            // 깊이의 진실은 level 커브 하나다 — 재생 · 정지 프레임 · 툴 프리뷰가 같은 커브 한 장을 지난다.
            if (depthLevel == null ||
                !depthLevel.TryResolve(level, out float levelY, out float levelScale))
            {
                reason = $"depth 레벨 {level}을 풀 커브가 tuning에 없다";
                return false;
            }

            depthOffsetTarget = NodeTarget.AnchoredPosition(
                StageState.NodeKeyOf(slotKey, DepthOffsetNodeId), new Vec2(0f, levelY));
            depthScaleTarget = NodeTarget.LocalScaleXY(
                StageState.NodeKeyOf(slotKey, DepthScaleNodeId), new Vec2(levelScale, levelScale));
            reason = null;
            return true;
        }
    }
}
