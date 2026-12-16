namespace Kl.Core;

public enum CardStatus
{
    /// <summary>깔리지 않았고 받을 판이 있다.</summary>
    NotInstalledAvailable,

    /// <summary>깔리지 않았고 확인 필요 — 아직 확인하지 못했다(처음 켰거나 닿지 못했다).</summary>
    NotInstalledUnknown,

    /// <summary>깔리지 않았고, 확인해 보니 이 런처가 읽을 수 있는 판이 아직 없다.</summary>
    NotReleased,

    /// <summary>깔리지 않았고 최신 판에 이 PC용 꾸러미가 없다.</summary>
    NotInstalledNoPackage,

    /// <summary>깔려 있고 더 새 판을 모른다.</summary>
    UpToDate,

    /// <summary>깔려 있고 더 새 판을 받을 수 있다.</summary>
    UpdateAvailable,
}

/// <summary>길잡이의 「툴」에 점을 붙일 까닭(docs/SPEC.md §8.1).</summary>
public enum ToolsAttention
{
    /// <summary>알릴 것이 없다.</summary>
    None,

    /// <summary>새 판이 있다 — 파란 점(알림).</summary>
    Update,

    /// <summary>깔린 툴이 하나도 없다 — 주황 점(할 일).</summary>
    NothingInstalled,
}

/// <summary>
/// 카드 하나가 보일 것(docs/SPEC.md §8.1) — 화면은 이것을 그리기만 한다. 받는 중의 진행은 화면의 상태라 여기 없다.
/// </summary>
/// <param name="InstalledVersions">깔린 판 — 높은 차례.</param>
/// <param name="Picked">「실행」이 여는 판.</param>
/// <param name="Available">받을 수 있는 판 — 깔린 어느 것보다 높은 최신 판.</param>
/// <param name="PinLine">고른 판(없으면 받을 판)의 짝 한 줄.</param>
/// <param name="PinWarnings">다른 툴과 어긋난 짝.</param>
/// <param name="Notices">이 툴에 대해 알릴 것 — 확인하지 못했다 · 런처가 낡았다 · 건너뛴 릴리스 · PC에 적는 자리(docs/SPEC.md §6.1).</param>
/// <param name="GuideUrl">그 툴의 설명서(<c>tools.json</c>의 <c>guides</c>) — 깔기 전에도 연다.</param>
public sealed record ToolCard(
    string Tool,
    string Title,
    string? Summary,
    CardStatus Status,
    IReadOnlyList<ToolVersion> InstalledVersions,
    ToolVersion? Picked,
    ToolVersion? Available,
    string? PinLine,
    IReadOnlyList<string> PinWarnings,
    string? NotesUrl,
    IReadOnlyList<string> Notices,
    string? GuideUrl)
{
    /// <summary>다른 툴과 짝이 어긋난 부품의 이름(연출 코어 · 진행 코어) — 목록 아래의 흐린 한 줄이 모은다.</summary>
    public IReadOnlyList<string> PinParts { get; init; } = [];

    public ToolVersion? Latest { get; init; }
    public bool CheckFailed { get; init; }

    // 직접 선택한 버전과 가장 높은 설치 버전은 모두 남긴다.
    public IEnumerable<ToolVersion> CleanupVersions =>
        InstalledVersions.Skip(1).Where(version => version != Picked);

    public string StateText => Status switch
    {
        CardStatus.UpToDate when Picked != InstalledVersions.FirstOrDefault() => "이전 버전 사용 중",
        CardStatus.UpToDate when CheckFailed => "확인 필요",
        CardStatus.UpToDate when Latest > Picked => "설치본 없음",
        CardStatus.UpToDate => "최신",
        CardStatus.UpdateAvailable => "업데이트 가능",
        CardStatus.NotInstalledAvailable => "미설치",
        CardStatus.NotInstalledUnknown => "확인 필요",
        CardStatus.NotReleased => "출시 전",
        _ => "설치본 없음",
    };

    public static string? PinSummary(IReadOnlyList<ToolCard> cards)
    {
        List<ToolCard> mismatched = cards.Where(card => card.PinWarnings.Count > 0).ToList();

        if (mismatched.Count == 0)
        {
            return null;
        }

        string parts = string.Join(" · ", mismatched.SelectMany(card => card.PinParts).Distinct());
        return $"{parts} 버전 차이 · {string.Join(" ↔ ", mismatched.Select(card => card.Title))}";
    }

    /// <summary>길잡이의 「툴」에 붙일 점 — 깔린 툴이 하나도 없으면 할 일, 새 판이 있으면 알림.</summary>
    public static ToolsAttention Attention(IReadOnlyList<ToolCard> cards)
        => cards.Count > 0 && cards.All(card => card.Picked is null) ? ToolsAttention.NothingInstalled
            : cards.Any(card => card.Status == CardStatus.UpdateAvailable) ? ToolsAttention.Update
            : ToolsAttention.None;

    public static ToolCard Build(
        string tool,
        IReadOnlyList<InstalledVersion> installed,
        ToolVersion? pickedInState,
        ToolReleases releases,
        IReadOnlyList<PinMismatch> mismatches,
        string? guideUrl = null,
        IReadOnlyList<string>? locationNotices = null,
        string? role = null)
    {
        InstalledVersion? picked = Pick(installed, pickedInState);
        ReleaseManifest? latest = releases.Latest;
        bool hasPackage = latest?.Packages.ContainsKey(ToolInstaller.Platform) == true;

        ToolVersion? available = latest is not null && hasPackage && (installed.Count == 0 || latest.Version > installed[0].Version)
            ? latest.Version
            : null;

        CardStatus status = installed.Count > 0
            ? (available is null ? CardStatus.UpToDate : CardStatus.UpdateAvailable)
            : latest is null ? (releases.CheckedAt is null ? CardStatus.NotInstalledUnknown : CardStatus.NotReleased)
            : hasPackage ? CardStatus.NotInstalledAvailable
            : CardStatus.NotInstalledNoPackage;

        ReleaseManifest? shown = picked?.Manifest ?? latest;

        List<string> notices = [];

        if (releases.Problem is { } problem)
        {
            string when = releases.CheckedAt is { } at ? $" (마지막으로 확인한 때 {at.ToLocalTime():MM-dd HH:mm})" : string.Empty;
            notices.Add($"업데이트 확인 실패 — {problem}{when}");
        }

        if (releases.NeedsNewerLauncher)
        {
            notices.Add("새 버전을 확인하려면 런처를 업데이트하세요.");
        }

        notices.AddRange(releases.Skipped.Select(skipped => $"건너뛴 릴리스 {skipped}"));
        notices.AddRange(locationNotices ?? []);

        return new ToolCard(
            tool,
            shown?.Name ?? tool,
            role switch
            {
                ToolsFile.WriterRole => "시나리오 및 분기 편집",
                ToolsFile.StagerRole => "장면 및 대사 연출 편집",
                ToolsFile.RiggerRole => "캐릭터 리깅 및 모션 편집",
                ToolsFile.PlayerRole => "비주얼 노벨 실행 및 테스트",
                ToolsFile.AssetsRole => "캐릭터, 이미지 및 오디오 관리",
                _ => shown?.Summary,
            },
            status,
            installed.Select(i => i.Version).ToList(),
            picked?.Version,
            available,
            shown is { Pins.Count: > 0 } ? string.Join(" · ", shown.Pins.Select(PinText)) : null,
            mismatches.Select(WarningText).ToList(),
            releases.Entry?.PageUrl is { } url && url.StartsWith("https://", StringComparison.Ordinal) ? url : null,
            notices,
            guideUrl)
        {
            Latest = latest?.Version,
            CheckFailed = releases.Problem is not null || latest is null || releases.NeedsNewerLauncher,
            PinParts = mismatches.Select(mismatch => PinCheck.PartLabel(mismatch.Part)).Distinct().ToList(),
        };
    }

    /// <summary>고른 판 — 적어 둔 판이 깔려 있으면 그것, 아니면 깔린 것 가운데 가장 높은 판.</summary>
    public static InstalledVersion? Pick(IReadOnlyList<InstalledVersion> installed, ToolVersion? pickedInState)
        => installed.FirstOrDefault(i => i.Version == pickedInState) ?? installed.FirstOrDefault();

    private static string PinText(ReleasePin pin)
        => $"{PinCheck.RepoLabel(pin.Repo)} {PinCheck.PartLabel(pin.Part)} {PinCheck.ShortCommit(pin.Commit)}";

    private static string WarningText(PinMismatch mismatch)
    {
        string others = string.Join(", ", mismatch.Others.Select(o => $"{o.Name}은(는) {PinCheck.ShortCommit(o.Commit)}"));
        return $"짝이 다르다 — {PinCheck.RepoLabel(mismatch.Repo)} {PinCheck.PartLabel(mismatch.Part)}: 이 판은 {PinCheck.ShortCommit(mismatch.Commit)}, {others}에 맞춰져 있다";
    }
}
