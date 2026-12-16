namespace Kl.Core;

public sealed partial class LauncherSession
{
    private static readonly (string Target, string Title)[] SampleOffers =
    [
        ("stories/dune_bazaar", "모래 시장"),
        ("assets/portraits/maru", "마루"),
        ("assets/portraits/seori", "서리"),
        ("assets/backgrounds/bazaar_street_day.png", "시장 거리 · 낮"),
        ("assets/backgrounds/tent_inside_day.png", "상회 천막 · 낮"),
        ("assets/audio/bazaar_theme.wav", "시장 테마"),
    ];

    public bool HasMarketSample => BundledSample(out _) != null;

    public static bool HasAllSampleTargets(IReadOnlyList<MarketOffer> offers) =>
        SampleOffers.All(sample => offers.Any(o => o.Item.Unit.Target == sample.Target));

    // 사용자가 편집한 samples 사본이나 현재 프로젝트를 마켓에 올리지 않는다.
    public LibraryList<MarketOffer> AddMarketSample()
    {
        List<MarketOffer> added = [];
        List<string> problems = [];
        try
        {
            if (BundledSample(out _) is not { } root)
                return new([], ["도구 관리에서 견본이 포함된 Player를 설치하세요."]);
            ContentUnit.RejectLink(root);
            ContentUnit.RejectLink(Market);
            Directory.CreateDirectory(Market);
            foreach (var (target, title) in SampleOffers)
            {
                try
                {
                    string file = Path.Combine(Market, $".{Guid.NewGuid():N}.part");
                    using var package = new FileStream(file, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None,
                        65536, FileOptions.DeleteOnClose);
                    ContentPackage.Pack(root, new ContentUnit(target), package);
                    package.Position = 0;
                    var item = ContentPackage.Read(package, true);
                    var listing = new Listing(title, "KED 견본", "로컬 체험용 예시 · 배포 시 원본 이용 조건 확인");
                    if (SaveListing(package, item, listing)) added.Add(new(item, listing));
                }
                catch (Exception e) when (ContentError(e)) { problems.Add($"{title} · {e.Message}"); }
            }
        }
        catch (Exception e) when (ContentError(e)) { problems.Add(e.Message); }
        return new(added, problems);
    }
}
