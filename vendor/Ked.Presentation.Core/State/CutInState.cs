namespace Ked.Presentation.Core
{
    /// <summary>
    /// 덮는 무대 하나의 컷인 끝 상태 — docs/PLAN_cutin.md §6.
    /// 창의 모션(팝 인 · 팝 아웃) 도중은 접지 않는다. 다른 커맨드처럼 끝값만이다:
    /// 열림 = 창 항등 + 판이 이 자리 · 배율로 보인다, 닫힘 = 창 항등 + 마스크 숨김(무대 내용도 안 보인다).
    /// 판 모양 · 기본 크기는 게임 프리셋(런타임 CutInPresetDBSO)이라 여기 없다 — 툴 미리보기는 프리셋과 이 값으로 그린다.
    /// </summary>
    public readonly struct CutInState
    {
        public readonly bool IsOpen;

        /// <summary>판 그림 키 — assets/cutin-panels/{키}.png.</summary>
        public readonly string PanelKey;

        /// <summary>판 중심. 무대 중심 기준 px, y 위.</summary>
        public readonly Vec2 Center;

        /// <summary>판 기본 크기에 곱하는 배율.</summary>
        public readonly float Scale;

        /// <summary>
        /// 모양 — 보통 판인가 큰 카드인가(bigcard_open). 큰 카드면 PanelKey는 바탕 그림 키(assets/backgrounds),
        /// Center는 정해진 자리에서 옮긴 만큼, Scale은 정해진 크기에 곱한 배율이다 — 자리 · 모양 자체는 프리셋이 든다.
        /// </summary>
        public readonly CutInShape Shape;

        public CutInState(bool isOpen, string panelKey, Vec2 center, float scale, CutInShape shape = CutInShape.Panel)
        {
            IsOpen = isOpen;
            PanelKey = panelKey;
            Center = center;
            Scale = scale;
            Shape = shape;
        }

        public CutInState Closed() => new(false, PanelKey, Center, Scale, Shape);

        public override string ToString()
            => $"{(IsOpen ? "열림" : "닫힘")} {ShapeLabel}{PanelKey} @({Center.X:0.##}, {Center.Y:0.##}) ×{Scale:0.###}";

        private string ShapeLabel => Shape switch
        {
            CutInShape.BigCardLeft => "큰 카드(왼쪽) ",
            CutInShape.BigCardRight => "큰 카드(오른쪽) ",
            _ => "",
        };
    }

    /// <summary>컷인의 모양 — 보통 판(cutin_open)과 큰 카드(bigcard_open — 왼쪽 · 오른쪽).</summary>
    public enum CutInShape
    {
        Panel = 0,
        BigCardLeft = 1,
        BigCardRight = 2,
    }
}
