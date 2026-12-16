namespace Ked.Presentation.Core
{
    /// <summary>
    /// move · rotate · 초상 축의 배율 · 회전 · motion — 표적 노드와 값만 정하면 끝나는 변형.
    ///
    /// 폴드 본문은 전부 "토큰 파싱 → 표적 노드 → 목표 계산 호출" 세 줄 모양이다.
    /// </summary>
    public static partial class StageReducer
    {
        // bg_move — 배경 슬롯의 본래 자리(Track)에 상대값. 캐릭터의 move_by는 걷었다(docs/PLAN_move-axes.md M4) —
        // 배경은 본래 자리와 움직임을 가르는 쓰임이 없어 그대로 둔다(§4.1).
        private static bool ApplyBackgroundMove(
            StageState state, in StageCommand cmd, StageReducerTuning tuning, out string reason)
        {
            if (!TryGetSpawnedSlot(state, cmd, out string slotKey, out reason))
                return false;

            if (!UnitToken.TryParseSignedPixels(cmd.Arg(1, "0u"), tuning.ReferenceStageWidth, out float x) ||
                !UnitToken.TryParseSignedPixels(cmd.Arg(2, "0u"), tuning.ReferenceStageWidth, out float y))
            {
                reason = $"거리 토큰을 읽지 못했다: '{cmd.Arg(1)}', '{cmd.Arg(2)}'";
                return false;
            }

            ApplyMoveTarget(state, slotKey, "CharSlot_Track", relative: true, new Vec2(x, y));
            return true;
        }

        private static bool ApplyMoveReset(StageState state, in StageCommand cmd, out string reason)
        {
            if (!TryGetSpawnedSlot(state, cmd, out string slotKey, out reason))
                return false;

            // 쌓인 움직임(Move_X · _Y)만 0으로 — 본래 자리(place의 Track)는 그대로다(docs/PLAN_move-axes.md M6).
            // 브리지도 두 노드에 절대 0을 건다. 포커스는 focus_reset이 걷는다.
            ApplyMoveTarget(state, slotKey, NodeTargets.SlotMoveXNodeId, relative: false, Vec2.Zero);
            ApplyMoveTarget(state, slotKey, NodeTargets.SlotMoveYNodeId, relative: false, Vec2.Zero);
            return true;
        }

        private static void ApplyMoveTarget(
            StageState state, string slotKey, string targetId, bool relative, Vec2 delta)
        {
            string nodeKey = StageState.NodeKeyOf(slotKey, targetId);

            state.Apply(NodeTargets.MoveBy(
                nodeKey,
                new NodeTargets.MoveByArgs(!relative, delta),
                state.Nodes.GetState(nodeKey).AnchoredPosition));
        }

        // char_scale_to — 초상 축의 절대 배율(브리지: CharacterPortrait_ActingScale).
        // size가 놓는 깊이(CharacterPortrait_DepthScale)와는 다른 노드다 — 그 사람의 크기와
        // 연기의 배율은 다른 일이고, 겹쳐 써도 서로를 덮지 않는다.
        private static bool ApplyPortraitScaleTo(StageState state, in StageCommand cmd, out string reason)
        {
            if (!TryGetSpawnedSlot(state, cmd, out string slotKey, out reason))
                return false;

            if (!NumberToken.TryParseFloat(cmd.Arg(1), out float scale))
            {
                reason = $"배율을 읽지 못했다: '{cmd.Arg(1)}'";
                return false;
            }

            string nodeKey = StageState.NodeKeyOf(slotKey, "CharacterPortrait_ActingScale");

            // 브리지가 xy 하나를 두 축에 함께 넣는다(toScale = new Vector2(xy, xy)).
            state.Apply(NodeTargets.ScaleTo(
                nodeKey,
                new NodeTargets.ScaleToArgs(false, new Vec2(scale, scale)),
                state.Nodes.GetState(nodeKey).LocalScale.XY));

            return true;
        }

        /// <summary>
        /// motion(slot, name, mode?) — restore면 무변(정착값이 시작값 그대로다), commit이면 채널마다 **마지막 키**를 그 노드의
        /// 타깃으로 접는다. 종점이 평가 결과가 아니라 키 값이라 샘플링이 필요 없다 — "이징은 종점에 관여하지
        /// 않는다"가 모션에서도 그대로 선다. mode는 이름 뒤의 낱말(생략 = relative): relative는 현재 상태 위에
        /// (위치·회전 덧셈, 배율 곱셈), absolute는 그 값으로. 클립은 mode를 모른다(motions/2).
        /// 그 뒤의 flip · 길이 배율 · 세기 배율(MotionPlayToken)은 세기와 좌우만 종점에 든다 — 길이는 종점에 관여하지 않는다.
        ///
        /// 재생(MotionCommandCharR.ClaimTarget)과 같은 함수(MotionMath.TargetFor)를 지난다 —
        /// 트윈 종점·상태 폴드가 같은 값을 본다.
        /// </summary>
        private static bool ApplyMotion(
            StageState state, in StageCommand cmd, StageReducerTuning tuning, out string reason)
        {
            if (!TryGetSpawnedSlot(state, cmd, out string slotKey, out reason))
                return false;

            string name = cmd.Arg(1);

            if (string.IsNullOrEmpty(name))
            {
                reason = "모션 이름이 없다";
                return false;
            }

            if (tuning.Motions == null || !tuning.Motions.TryGetValue(name, out MotionClip clip))
            {
                reason = tuning.Motions == null
                    ? $"모션 '{name}' — 튜닝에 motions.json이 없다"
                    : $"모션 '{name}'을 모른다 (motions.json에 없거나 검증에서 걸렸다)";
                return false;
            }

            // 이름 뒤의 인자 — [relative|absolute] [flip] [길이 배율] [세기 배율]. 재생의 파서와 같은 한 곳이 읽는다.
            // 범위 밖의 배율은 재생과 같이 잘라 낸 값으로 접는다(경고는 재생이 소리 낸다).
            if (!MotionPlayToken.TryParse(cmd.Args, 2, out MotionPlay play, out string problem, out _))
            {
                reason = $"모션 '{name}': {problem}";
                return false;
            }

            // 채널이 가리키는 노드가 하나라도 없으면 통째로 거부한다 — 반만 접힌 모션은 거짓 정지 프레임이다.
            for (int i = 0; i < clip.Channels.Length; i++)
            {
                if (!state.Nodes.Contains(StageState.NodeKeyOf(slotKey, clip.Channels[i].Node)))
                {
                    reason = $"모션 '{name}' 채널 {i}: 리그에 노드 '{clip.Channels[i].Node}'가 없다";
                    return false;
                }
            }

            // restore — 남기는 것이 없다. 노드 검사는 위에서 했다(없는 노드를 가리키는 모션은 restore라도 거짓이다).
            if (clip.End == MotionEnd.Restore)
                return true;

            for (int i = 0; i < clip.Channels.Length; i++)
            {
                ref readonly MotionChannel channel = ref clip.Channels[i];
                string nodeKey = StageState.NodeKeyOf(slotKey, channel.Node);

                Vec3 start = MotionMath.StartOf(channel, state.Nodes.GetState(nodeKey));
                state.Apply(MotionMath.TargetFor(channel, play, nodeKey, start));
            }

            return true;
        }

        // char_rotate_to — 초상 축의 절대 회전(브리지: CharacterPortrait_SwayPivot).
        // rotate_by가 미는 CharSlot_SwayPivot과는 다른 노드다.
        private static bool ApplyPortraitRotateTo(StageState state, in StageCommand cmd, out string reason)
        {
            if (!TryGetSpawnedSlot(state, cmd, out string slotKey, out reason))
                return false;

            if (!NumberToken.TryParseFloat(cmd.Arg(1), out float degree))
            {
                reason = $"각도를 읽지 못했다: '{cmd.Arg(1)}'";
                return false;
            }

            string nodeKey = StageState.NodeKeyOf(slotKey, "CharacterPortrait_SwayPivot");

            state.Apply(NodeTargets.RotateTo(
                nodeKey,
                new NodeTargets.RotateToArgs(false, new Vec3(0f, 0f, degree)),
                state.Nodes.GetState(nodeKey).LocalEulerAngles));

            return true;
        }
        private static bool ApplyRotateBy(StageState state, in StageCommand cmd, out string reason)
        {
            if (!TryGetSpawnedSlot(state, cmd, out string slotKey, out reason))
                return false;

            if (!NumberToken.TryParseFloat(cmd.Arg(1), out float degree))
            {
                reason = $"각도를 읽지 못했다: '{cmd.Arg(1)}'";
                return false;
            }

            string nodeKey = StageState.NodeKeyOf(slotKey, "CharSlot_SwayPivot");

            state.Apply(NodeTargets.RotateTo(
                nodeKey,
                new NodeTargets.RotateToArgs(true, new Vec3(0f, 0f, degree)),
                state.Nodes.GetState(nodeKey).LocalEulerAngles));

            return true;
        }

        private static bool ApplyRotateReset(StageState state, in StageCommand cmd, out string reason)
        {
            if (!TryGetSpawnedSlot(state, cmd, out string slotKey, out reason))
                return false;

            string nodeKey = StageState.NodeKeyOf(slotKey, "CharSlot_SwayPivot");

            state.Apply(NodeTargets.RotateTo(
                nodeKey,
                new NodeTargets.RotateToArgs(false, Vec3.Zero),
                state.Nodes.GetState(nodeKey).LocalEulerAngles));

            return true;
        }
    }
}
