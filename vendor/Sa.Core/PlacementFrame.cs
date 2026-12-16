namespace Sa.Core;

/// <summary>기본 무대를 한 화면에 맞춘다. 위치는 하단 중앙 기준, PNG의 중심은 높이 1080인 리그의 중심이다.</summary>
public readonly record struct PlacementFrame(double Pixel)
{
    public const int Width = 1920;
    public const int Height = AssetProject.ScreenHeight;

    public static PlacementFrame Fit(double width, double height)
        => new(Math.Min(width / Width, height / Height));

    public Point2 Screen(Point2 point) => new((Width / 2d + point.X) * Pixel, (Height - point.Y) * Pixel);
    public Point2 ImageCenter(Point2 offset, double scale)
        => Screen(new Point2(offset.X, offset.Y + scale * Height / 2d));

    public Point2 Move(Point2 origin, double dx, double dy) => new(
        CharacterFile.RoundPoint(Math.Clamp(origin.X + dx / Pixel, -5000, 5000)),
        CharacterFile.RoundPoint(Math.Clamp(origin.Y - dy / Pixel, -5000, 5000)));

    public double Resize(double original, double dy, int imageHeight)
        => CharacterFile.RoundScale(Math.Clamp(original - 2 * dy / (Pixel * (imageHeight + Height)), 0.01, 10));
}
