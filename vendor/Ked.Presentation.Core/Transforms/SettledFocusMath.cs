using System;

namespace Ked.Presentation.Core
{
    /// <summary>
    /// 정착 체인 위의 focus 지점 계산.
    /// </summary>
    public static class SettledFocusMath
    {
        // 지금 정착 상태에서 focus가 rig space 어디에 있는지 체크.
        // (focus의 최종 실제 좌표)
        public static Vec2 FocusPointInRigSpace(
            ReadOnlySpan<RectNodeState> settledChain,
            RectSpace space,
            Vec2 focusLocalOffset)
        {
            return RectChainMath.TransformPoint(
                settledChain, space, new Vec3(focusLocalOffset, 0f)).XY;
        }

        /// <summary>
        /// focus를 원하는 곳으로 보내려면,
        /// 이동 노드의 Position을 얼마로 해야 하는지 계산.
        /// (원하는 focus 위치 -> 이동 노드가 얼마만큼 움직여야 하는가)
        ///
        /// 현재 focus와 원하는 focus를 둘 다 이동 노드의 부모 좌표계로 바꾼 뒤,
        /// 그 차이만큼 이동 노드의 anchoredPosition을 조정한다.
        ///
        /// 원리: 원하는 지점과 현재 지점을 이동 노드의 "부모" 공간으로 내려 델타를 얻는다.
        /// 두 점이 같은 변환을 타므로 부모 사슬의 평행이동은 상쇄되고 스케일·회전만 남는다.
        /// </summary>
        public static Vec2 SolveFocusPlacement(
            ReadOnlySpan<RectNodeState> settledChain,
            RectSpace space,
            int moveNodeIndex,
            Vec2 focusLocalOffset,
            Vec2 desiredFocusInRigSpace,
            Vec2 currentMoveAnchoredPosition)
        {
            RequireIndex(settledChain.Length, moveNodeIndex, nameof(moveNodeIndex));

            Vec2 currentFocusInRigSpace =
                FocusPointInRigSpace(settledChain, space, focusLocalOffset);

            // 이동시킬 노드의 부모까지의 체인만 역변환해서 잘라냄.
            // anchoredPosition은 해당 노드의 부모 좌표계에서 표현되는 위치이기에, 부모값이 필요.
            ReadOnlySpan<RectNodeState> parentChain = settledChain.Slice(0, moveNodeIndex);

            Vec3 currentInParent = RectChainMath.InverseTransformPoint(
                parentChain, space, new Vec3(currentFocusInRigSpace, 0f));

            Vec3 desiredInParent = RectChainMath.InverseTransformPoint(
                parentChain, space, new Vec3(desiredFocusInRigSpace, 0f));

            Vec2 deltaInParent = desiredInParent.XY - currentInParent.XY;

            return currentMoveAnchoredPosition + deltaInParent;
        }

        private static void RequireIndex(int chainLength, int index, string name)
        {
            if (index < 0 || index >= chainLength)
            {
                throw new ArgumentOutOfRangeException(
                    name, index,
                    $"체인 길이 {chainLength} 밖의 인덱스다. 노드가 측정 체인의 조상이 아니다.");
            }
        }
    }
}