using System.Reflection;
using Ked.Presentation.Core;
using Kl.Core;
using St.Authoring.Composing;

namespace Km.Ui.Work;

/// <summary>배정할 자리 하나와 지금 고른 것.</summary>
public sealed record CastingRow(CastingField Field, CastingOption? Picked, string? Missing);

/// <summary>
/// 배정의 화면을 모르는 쪽. 런처의 도메인(Kl.Core의 Casting*)을 그대로 부른다 — 배정표(casting.json)의 꼴과 연출 초안은 PC의 런처가 내는 것과 같다.
///
/// PC와 다른 것은 합성을 부르는 길 하나다. 런처는 Story Tools의 실행 파일을 켜서 합성한다. 폰에는 실행 파일이 없고 같은 앱 안에
/// 합성(St.Authoring)이 있다. 런처의 도메인에는 합성을 끼울 자리가 안쪽에만 있어서(<c>LauncherSession.WriteCasting</c> — internal),
/// 들여온 사본을 고치지 않고 그 함수를 이름으로 찾아 부른다. 원래 저장소가 그 자리를 밖으로 내면 이 우회를 걷는다.
/// </summary>
public sealed class CastingDesk
{
    static readonly MethodInfo? WriteCasting = typeof(LauncherSession).GetMethod("WriteCasting", BindingFlags.Instance | BindingFlags.NonPublic);

    readonly LauncherSession _launcher;

    public CastingDesk()
    {
        // 런처의 폴더는 보관함 · 상태를 두는 자리다. 폰에서는 앱의 저장 자리 아래에 둔다. 도구를 받고 켜는 일은 하지 않는다.
        var root = Path.Combine(AppInfo.DataDir, "launcher");
        Directory.CreateDirectory(root);
        _launcher = new LauncherSession(new LauncherPaths(root), new ToolsFile("ked", []), new NoReleases(), new NoProcesses(), new ToolVersion(0, 0, 0));
    }

    /// <summary>끼울 자리를 찾았는가. 들여온 사본의 판이 바뀌어 이름이 달라지면 false다 — 시험이 본다.</summary>
    public static bool CanCompose => WriteCasting is not null;

    public (CastingPlan? Plan, string? Problem) Load(string projectFolder, string story) => _launcher.LoadCasting(projectFolder, story);

    /// <summary>자리마다 지금의 배정. 저장된 배정이 가리키는 재료가 없어졌으면 <see cref="CastingRow.Missing"/>에 그 경로가 든다.</summary>
    public static IReadOnlyList<CastingRow> Rows(CastingPlan plan, IReadOnlyDictionary<string, CastingOption>? picked = null) =>
    [
        .. plan.Fields.Select(field =>
        {
            if (picked is not null) return new CastingRow(field, picked.GetValueOrDefault(field.Key), null);
            var path = plan.Saved.GetValueOrDefault(field.Key);
            var option = path is null ? null : plan.Options.FirstOrDefault(o => o.Kind == field.Kind && o.Path == path && o.Package is null);
            return new CastingRow(field, option, path is not null && option is null ? path : null);
        }),
    ];

    /// <summary>그 자리에 고를 수 있는 재료. 화자에게 인물 키가 적혀 있으면 그 인물의 그림이 앞에 선다.</summary>
    public static IReadOnlyList<CastingOption> OptionsFor(CastingPlan plan, CastingField field)
    {
        var options = plan.Options.Where(o => o.Kind == field.Kind);
        if (field.Kind != CastingKind.Portrait || field.Detail.Length == 0) return [.. options];
        var own = $"assets/portraits/{field.Detail}/";
        return [.. options.OrderBy(o => o.Path.StartsWith(own, StringComparison.OrdinalIgnoreCase) ? 0 : 1)];
    }

    /// <summary>배정표를 적는다. <paramref name="draft"/>면 배정대로 연출 초안을 지어 연출 층과 게임 폴더에 합친다.</summary>
    public CastingResult Save(CastingPlan plan, IReadOnlyDictionary<string, CastingOption> selections, bool draft, bool confirmReview = false)
    {
        if (!draft) return _launcher.SaveCasting(plan, selections, compose: false, confirmReview);
        if (WriteCasting is null) return new CastingResult("이 판의 도메인에서는 연출 초안을 앱 안에서 합칠 수 없다. 배정만 저장한다.");
        try
        {
            Action<string> compose = Compose;
            return (CastingResult)WriteCasting.Invoke(_launcher, [plan, selections, compose, confirmReview])!;
        }
        catch (TargetInvocationException e) when (e.InnerException is not null)
        {
            return new CastingResult(e.InnerException.Message);
        }
    }

    /// <summary><c>st compose &lt;연출 층&gt;</c>이 하는 일을 앱 안에서 한다. 못 합쳤으면 던진다 — 런처의 도메인이 그렇게 받는다.</summary>
    static void Compose(string staging)
    {
        var settings = ComposeSettings.Load(staging) ?? throw new InvalidDataException("합성할 연출 층이 프로젝트 안에 있지 않다");
        var outcome = ComposeFolder.Run(staging, settings, force: false, dryRun: false, StageCommandSpecTable.Default);
        if (!outcome.Result.Ok) throw new InvalidDataException("연출 초안을 합치지 못했다 · " + string.Join(" · ", outcome.Result.Errors.Take(3)));
        if (outcome.Held) throw new InvalidDataException("연출 초안을 합치지 못했다 · 손으로 고친 파일이 있어 덮지 않았다");
    }

    public static string StateText(DraftState state) => state switch
    {
        DraftState.None => "배정이 없다",
        DraftState.Pending => "배정이 연출에 아직 들어가지 않았다",
        DraftState.Applied => "배정이 연출 초안에 들어가 있다",
        DraftState.Changed => "연출 초안을 넣은 뒤에 연출을 손으로 고쳤다",
        _ => "연출 초안의 상태를 알 수 없다",
    };

    public static string KindText(CastingKind kind) => kind switch { CastingKind.Portrait => "인물", CastingKind.Background => "배경", _ => "음악" };

    sealed class NoReleases : IReleaseSource
    {
        public Task<ListingResult> ListAsync(string tool, string? etag, CancellationToken cancellation) =>
            Task.FromResult(new ListingResult(ListingStatus.Offline, [], Detail: "폰에서는 도구를 받지 않는다"));
        public Task<string> ReadTextAsync(string location, CancellationToken cancellation) => throw new ReleaseSourceException("폰에서는 도구를 받지 않는다");
        public Task DownloadAsync(string location, string destinationPath, IProgress<DownloadProgress>? progress, CancellationToken cancellation) =>
            throw new ReleaseSourceException("폰에서는 도구를 받지 않는다");
    }

    sealed class NoProcesses : IProcessStarter
    {
        public StartResult Start(string fileName, string workingDirectory, IReadOnlyList<string> arguments) => new(null, "폰에서는 다른 프로그램을 켜지 않는다");
        public string? Open(string url) => "폰에서는 여기서 주소를 열지 않는다";
    }
}
