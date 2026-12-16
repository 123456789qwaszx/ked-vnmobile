using System;

namespace Ked.Presentation.Core
{
    public enum NodeTargetKind
    {
        AnchoredPosition,
        LocalScaleXY,
        LocalEulerAngles,

        /// <summary>
        /// sizeDelta (크기 축). 초상 사이징만 쓴다 — 트윈이 없는 즉시 쓰기다
        /// (확정 쓰기 NodeTargetWriter는 받지 않는다).
        /// </summary>
        SizeDelta,

        /// <summary>
        /// CanvasGroup alpha (가시성 축). RectNodeState에 살지 않는다 —
        /// 무대 상태의 alpha 저장소로 접히고, 호스트는 CanvasGroup에 쓴다.
        /// ApplyTo(RectNodeState)는 이 종류를 받으면 예외를 낸다(조용한 무시 금지).
        /// </summary>
        CanvasAlpha,
    }

    /// <summary>
    /// 목표 계산의 출력 단위 — 커맨드 하나가 노드 하나에 거는 끝값.
    ///
    /// 57곳에 흩어져 있던 "dest 계산" 관습을 타입 경계로 승격한 것.
    /// 이 값이 두 갈래로 흐르고, 둘이 같은 값을 보므로
    /// "재생 결과 = 정지 프레임"이 한 곳에서 갈라진다:
    ///
    ///   1. 트윈 종점 · 확정 : 호스트가 target.Value를 트윈 종점으로, 확정은 NodeTargetWriter.Write(target)로
    ///                        (트윈은 시간의 세계라 호스트 몫 — 확정 쓰기는 아래 ApplyTo와 같은 규칙을 지난다)
    ///   2. 상태 폴드        : target.ApplyTo(tree) — 정지 프레임 계산
    /// </summary>
    public readonly struct NodeTarget
    {
        public readonly string NodeKey;
        public readonly NodeTargetKind Kind;
        public readonly Vec3 Value;

        private NodeTarget(string nodeKey, NodeTargetKind kind, Vec3 value)
        {
            if (string.IsNullOrEmpty(nodeKey))
                throw new ArgumentException("타깃의 노드 키가 비어 있다.", nameof(nodeKey));

            NodeKey = nodeKey;
            Kind = kind;
            Value = value;
        }

        public static NodeTarget AnchoredPosition(string nodeKey, Vec2 value)
            => new(nodeKey, NodeTargetKind.AnchoredPosition, new Vec3(value, 0f));

        public static NodeTarget LocalScaleXY(string nodeKey, Vec2 value)
            => new(nodeKey, NodeTargetKind.LocalScaleXY, new Vec3(value, 0f));

        public static NodeTarget LocalEuler(string nodeKey, Vec3 value)
            => new(nodeKey, NodeTargetKind.LocalEulerAngles, value);

        public static NodeTarget SizeDelta(string nodeKey, Vec2 value)
            => new(nodeKey, NodeTargetKind.SizeDelta, new Vec3(value, 0f));

        public static NodeTarget CanvasAlpha(string nodeKey, float alpha)
            => new(nodeKey, NodeTargetKind.CanvasAlpha, new Vec3(alpha, 0f, 0f));

        /// <summary>타깃을 상태 값에 적용한다. 스케일 z 보존 규약이 여기 산다.</summary>
        public RectNodeState ApplyTo(in RectNodeState state)
        {
            switch (Kind)
            {
                case NodeTargetKind.AnchoredPosition:
                    return state.WithAnchoredPosition(Value.XY);

                case NodeTargetKind.LocalScaleXY:
                    return state.WithLocalScale(new Vec3(Value.X, Value.Y, state.LocalScale.Z));

                case NodeTargetKind.LocalEulerAngles:
                    return state.WithLocalEuler(Value);

                case NodeTargetKind.SizeDelta:
                    return state.WithSizeDelta(Value.XY);

                case NodeTargetKind.CanvasAlpha:
                    throw new InvalidOperationException(
                        $"CanvasAlpha 타깃('{NodeKey}')은 RectNodeState에 적용할 수 없다 — " +
                        "alpha는 좌표가 아니라 가시성 축이다. 무대 상태의 alpha 저장소로 보낼 것.");

                default:
                    throw new InvalidOperationException($"모르는 타깃 종류: {Kind}");
            }
        }

        /// <summary>트리의 해당 노드에 적용한다. 노드가 없으면 트리가 예외를 낸다(침묵 금지).</summary>
        public void ApplyTo(RectNodeTree tree)
        {
            if (tree == null)
                throw new ArgumentNullException(nameof(tree));

            tree.SetState(NodeKey, ApplyTo(tree.GetState(NodeKey)));
        }

        public override string ToString() => $"{NodeKey}.{Kind} = {Value}";
    }
}