namespace Ked.Presentation.Core
{
    // ─────────────────────────────────────────────────────────────────
    // 코어의 이징 어휘. DOTween Ease의 표준 항목과 이름이 1:1이다
    // (Unset · INTERNAL_* 제외 — 재생 가능한 이징만 담는다).
    //
    // 이름과 차례는 계약이다: 대본은 이름으로 적고, 에셋은 숫자(차례)로 저장한다.
    // EditMode 테스트(EaseFunctionsGoldenTests)가 굳혀 둔 골든 값과 항목 · 차례 · 값을
    // 함께 고정한다. 항목을 더하거나 빼거나 차례를 바꾸면 그 테스트가 먼저 운다.
    // ─────────────────────────────────────────────────────────────────
    public enum EaseKind
    {
        Linear,
        InSine,
        OutSine,
        InOutSine,
        InQuad,
        OutQuad,
        InOutQuad,
        InCubic,
        OutCubic,
        InOutCubic,
        InQuart,
        OutQuart,
        InOutQuart,
        InQuint,
        OutQuint,
        InOutQuint,
        InExpo,
        OutExpo,
        InOutExpo,
        InCirc,
        OutCirc,
        InOutCirc,
        InElastic,
        OutElastic,
        InOutElastic,
        InBack,
        OutBack,
        InOutBack,
        InBounce,
        OutBounce,
        InOutBounce,
        Flash,
        InFlash,
        OutFlash,
        InOutFlash,
    }
}