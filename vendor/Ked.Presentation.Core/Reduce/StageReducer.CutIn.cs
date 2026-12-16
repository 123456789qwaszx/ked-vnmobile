namespace Ked.Presentation.Core
{
    /// <summary>
    /// cutin_open · cutin_close — 덮는 무대의 컷인 끝 상태(docs/PLAN_cutin.md §6).
    ///
    /// 런타임(CutInOpenCommand · CutInCloseCommand)과 같은 규칙으로 접는다:
    ///   · 본 무대(stage00)에는 쓰지 않는다 — 런타임은 경고하고 건너뛰고, 여기서는 Unhandled로 소리를 낸다.
    ///   · 열지 않은 무대를 닫으면 런타임은 경고하고 건너뛴다 — 여기서도 Unhandled.
    ///   · 창 안의 리그는 그대로 접힌다 — 창은 무대 루트 바깥이라 리그 로컬 값이 바뀌지 않는다.
    /// 마스크(stage_mask · stage_mask_reset)는 컷인을 건드리지 않는다. 폴드는 마스크를 모른다(target-boundary) — 그 축은 아직 없다.
    /// </summary>
    public static partial class StageReducer
    {
        private const string DefaultCutInStage = "stage01";

        private static bool ApplyCutInOpen(
            StageState state, in StageCommand cmd, StageReducerTuning tuning, out string reason)
        {
            if (!TryGetCutInStage(cmd, out string stageKey, out reason))
                return false;

            string panelKey = cmd.Arg(1);

            if (string.IsNullOrWhiteSpace(panelKey))
            {
                reason = "판 키 인자가 없다";
                return false;
            }

            if (!UnitToken.TryParseSignedPixels(cmd.Arg(2, "0u"), tuning.ReferenceStageWidth, out float x) ||
                !UnitToken.TryParseSignedPixels(cmd.Arg(3, "0u"), tuning.ReferenceStageWidth, out float y))
            {
                reason = $"자리 인자가 단위 토큰이 아니다 ('{cmd.Arg(2)}', '{cmd.Arg(3)}')";
                return false;
            }

            if (!NumberToken.TryParseFloat(cmd.Arg(4, "1"), out float scale) || !(scale > 0f))
            {
                reason = $"배율은 0보다 큰 수여야 한다 ('{cmd.Arg(4)}')";
                return false;
            }

            state.SetCutIn(stageKey, new CutInState(true, panelKey.Trim(), new Vec2(x, y), scale));
            reason = null;
            return true;
        }

        private static bool ApplyCutInClose(StageState state, in StageCommand cmd, out string reason)
        {
            if (!TryGetCutInStage(cmd, out string stageKey, out reason))
                return false;

            if (!state.TryGetCutIn(stageKey, out CutInState cutIn) || !cutIn.IsOpen)
            {
                reason = $"{stageKey}에 열린 컷인이 없다";
                return false;
            }

            state.SetCutIn(stageKey, cutIn.Closed());

            // 닫으면 그 화면에 선 것이 함께 사라진다(docs/PLAN_overlay-screens.md D6) — 런타임은 닫는 모션 끝에 화면을 부순다.
            RemoveSlotsOn(state, stageKey);

            reason = null;
            return true;
        }

        // insert_close(이름, 전환프리셋, 길이) — 판 없는 덮는 화면을 닫는다. 마스크의 모양은 폴드에 없다(stage_mask와 같다) —
        // 접는 것은 "그 화면에 선 슬롯이 사라진다" 하나다. 여는 쪽(insert_open)은 마스크뿐이라 접을 것이 없다.
        private static bool ApplyInsertClose(StageState state, in StageCommand cmd, out string reason)
        {
            if (!TryGetCutInStage(cmd, out string stageKey, out reason))
                return false;

            RemoveSlotsOn(state, stageKey);

            reason = null;
            return true;
        }

        // bigcard_open(이름, 바탕, left|right, x, y, 배율) — 큰 카드. 자리 · 모양은 프리셋이 들어 폴드에 없다 —
        // 접는 것은 "그 화면에 큰 카드가 열렸다"와 쪽 · 바탕 · 옮긴 만큼 · 배율이다. 닫기(bigcard_close)는 cutin_close와 같다.
        private static bool ApplyBigCardOpen(
            StageState state, in StageCommand cmd, StageReducerTuning tuning, out string reason)
        {
            if (!TryGetCutInStage(cmd, out string stageKey, out reason))
                return false;

            string patternKey = cmd.Arg(1);

            if (string.IsNullOrWhiteSpace(patternKey))
            {
                reason = "바탕 그림 키 인자가 없다";
                return false;
            }

            CutInShape shape;

            switch ((cmd.Arg(2) ?? "").Trim().ToLowerInvariant())
            {
                case "left":
                    shape = CutInShape.BigCardLeft;
                    break;

                case "right":
                    shape = CutInShape.BigCardRight;
                    break;

                default:
                    reason = $"쪽은 left · right 중 하나다 ('{cmd.Arg(2)}')";
                    return false;
            }

            if (!UnitToken.TryParseSignedPixels(cmd.Arg(3, "0u"), tuning.ReferenceStageWidth, out float x) ||
                !UnitToken.TryParseSignedPixels(cmd.Arg(4, "0u"), tuning.ReferenceStageWidth, out float y))
            {
                reason = $"자리 인자가 단위 토큰이 아니다 ('{cmd.Arg(3)}', '{cmd.Arg(4)}')";
                return false;
            }

            if (!NumberToken.TryParseFloat(cmd.Arg(5, "1"), out float scale) || !(scale > 0f))
            {
                reason = $"배율은 0보다 큰 수여야 한다 ('{cmd.Arg(5)}')";
                return false;
            }

            state.SetCutIn(stageKey, new CutInState(true, patternKey.Trim(), new Vec2(x, y), scale, shape));
            reason = null;
            return true;
        }

        // cutin_panel — 열린 컷인의 판 그림만 바꾼다. 닫힌 무대면 런타임은 경고하고 건너뛴다 — 여기서도 Unhandled.
        private static bool ApplyCutInPanel(StageState state, in StageCommand cmd, out string reason)
        {
            if (!TryGetCutInStage(cmd, out string stageKey, out reason))
                return false;

            string panelKey = cmd.Arg(1);

            if (string.IsNullOrWhiteSpace(panelKey))
            {
                reason = "판 키 인자가 없다";
                return false;
            }

            if (!state.TryGetCutIn(stageKey, out CutInState cutIn) || !cutIn.IsOpen)
            {
                reason = $"{stageKey}에 열린 컷인이 없다";
                return false;
            }

            state.SetCutIn(stageKey, new CutInState(true, panelKey.Trim(), cutIn.Center, cutIn.Scale, cutIn.Shape));
            reason = null;
            return true;
        }

        private static void RemoveSlotsOn(StageState state, string stageKey)
        {
            System.Collections.Generic.List<string> slots = state.SlotsOn(stageKey);

            for (int i = 0; i < slots.Count; i++)
                state.RemoveSlot(slots[i]);
        }

        private static bool TryGetCutInStage(in StageCommand cmd, out string stageKey, out string reason)
        {
            string raw = (cmd.Arg(0, DefaultCutInStage) ?? "").Trim().ToLowerInvariant();
            stageKey = raw.Length == 0 ? DefaultCutInStage : raw;

            if (StageRoles.Of(stageKey) == StageRole.Main)
            {
                reason = $"본 무대({stageKey})에는 컷인을 열고 닫을 수 없다 — 덮는 무대에 쓴다";
                return false;
            }

            reason = null;
            return true;
        }
    }
}
