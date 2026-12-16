using Ked.Presentation.Core;
using Sa.Core;
using St.Authoring.Reading;

namespace Km.Ui.Work;

/// <summary>
/// 재료의 화면을 모르는 쪽. 재료의 도메인(Sa.Core)을 그대로 부른다 — 훑기 · 검사 · 넣기 · 빼기의 규칙은 PC의 Story Assets와 같다.
/// PC와 다른 것은 바깥 둘이다: 대본에게 묻는 길(PC는 <c>st assets</c>를 켠다 → 같은 앱 안의 St.Authoring)과 휴지통(→ 앱의 저장 자리 아래).
/// </summary>
public sealed class AssetDesk
{
    readonly string _project;
    readonly PhoneOutside _outside = new();
    readonly InProcessScriptQuery _query = new();

    public AssetLibrary Library { get; private set; }
    /// <summary>대본이 부르는 재료와 맞댄 것. 대본을 읽지 못했으면 까닭이 든다.</summary>
    public ScriptMatch Match { get; private set; }
    public AssetUsage? Usage { get; private set; }
    public IReadOnlyList<Finding> Findings { get; private set; }

    public AssetDesk(ProjectEntry project)
    {
        _project = project.Folder;
        (Library, Match, Usage, Findings) = Read();
    }

    (AssetLibrary, ScriptMatch, AssetUsage?, IReadOnlyList<Finding>) Read()
    {
        var library = AssetLibrary.Read(_project);
        var match = _query.Ask(_project);
        return (library, match, AssetUsage.Of(match), AssetChecks.Run(library, match));
    }

    public void Reload() => (Library, Match, Usage, Findings) = Read();

    /// <summary>「쓰는 이야기」의 글. 대본과 맞대지 못했으면 빈 글이다.</summary>
    public string UsedIn(UseKind kind, string key) => Usage?.StoriesText(kind, key) ?? "";

    // ── 넣기 ──
    /// <summary>넣기 전의 한 장. 파일을 건드리지 않는다. <paramref name="replace"/>면 같은 이름이 있는 것을 바꿔 넣는 것으로 셈한다.</summary>
    public static IntakePlan Plan(IntakeTarget target, IEnumerable<string> sources, bool replace)
    {
        var plan = AssetIntake.Plan(target, sources);
        if (!replace) return plan;
        for (var i = 0; i < plan.Items.Count; i++)
            if (plan.Items[i].State == IntakeState.Exists) plan = plan.WithReplace(i, true);
        return plan;
    }

    /// <summary>넣는다. 바꿔 넣는 옛 파일은 휴지통으로 간다. 결과의 글을 돌려준다.</summary>
    public string Intake(IntakePlan plan)
    {
        var result = AssetIntake.Apply(plan, _outside);
        Reload();
        return result.Describe(plan.Target.Label);
    }

    public NewCharacterPlan PlanCharacter(string name, string outfit, IEnumerable<string> sources) =>
        AssetIntake.PlanCharacter(Library, name, outfit, sources);

    /// <summary>새 인물을 만든다. 못 만들었으면 까닭.</summary>
    public (string? Problem, string Text) CreateCharacter(NewCharacterPlan plan)
    {
        var (pictures, _, problem) = AssetIntake.CreateCharacter(plan, _outside);
        Reload();
        return problem is not null ? (problem, "") : (null, pictures?.Describe($"인물 {plan.Name}") ?? $"인물 {plan.Name}을 만들었다");
    }

    // ── 빼기 ──
    /// <summary>대본이 그것을 부르는 곳. 빼기 직전에 대본에게 새로 묻는다.</summary>
    public (IReadOnlyList<ScriptUse> Uses, string Text) UsesOf(RemovalTarget target)
    {
        var match = _query.Ask(_project);
        var uses = AssetRemoval.UsesOf(target, match);
        return (uses, AssetRemoval.Describe(uses, match));
    }

    /// <summary>휴지통으로 보낸다. 지우지 않는다. 못 보냈으면 까닭.</summary>
    public string? Remove(RemovalTarget target)
    {
        var problem = AssetRemoval.Remove(target, _outside);
        Reload();
        return problem;
    }

    /// <summary>휴지통의 자리. 앱의 저장 자리 아래다 — 프로젝트 폴더 안에 두지 않는다.</summary>
    public static string TrashFolder => Path.Combine(AppInfo.DataDir, "trash");

    /// <summary>폰의 바깥. 폴더를 열거나 다른 프로그램을 켜지 않는다. 휴지통은 앱의 저장 자리 아래로 옮기는 것이다.</summary>
    sealed class PhoneOutside : IOutside
    {
        public string? Reveal(FolderSpot spot) => "폰에서는 폴더를 열지 않는다";
        public string? OpenStoryTools(string path, string? line = null) => "폰에서는 연출 메뉴에서 연다";
        public string? FindPlayer(out string why) { why = "폰에서는 재생 시트에서 Player로 넘긴다"; return null; }
        public string? StartPlayer(string player, IReadOnlyList<string> arguments) => "폰에서는 재생 시트에서 Player로 넘긴다";

        public string? Trash(string path)
        {
            try
            {
                var isFolder = Directory.Exists(path);
                if (!isFolder && !File.Exists(path)) return $"없는 파일이다 — {path}";
                var bin = Path.Combine(TrashFolder, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N")[..6]);
                Directory.CreateDirectory(bin);
                var to = Path.Combine(bin, Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar)));
                if (isFolder) Directory.Move(path, to);
                else File.Move(path, to);
                return null;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return $"휴지통으로 보내지 못했다 — {e.Message}";
            }
        }
    }

    /// <summary><c>st assets &lt;프로젝트&gt;</c>가 하는 일을 앱 안에서 한다 — 플레이어가 트는 대본이 부르는 재료를 모은다.</summary>
    sealed class InProcessScriptQuery : IScriptQuery
    {
        public ScriptMatch Ask(string project)
        {
            try
            {
                if (ScriptAssets.Read(project, StageCommandSpecTable.Default) is not { } read) return ScriptMatch.Failed("프로젝트 밖이다");
                return ScriptMatch.Of(
                    [.. read.Uses.Select(u => new ScriptUse(u.Catalog, u.Name, u.Story, u.File, u.Line, u.Command, u.Character, u.Pose))],
                    [.. read.Problems.Select(p => new ScriptProblem(p.File, p.Why))]);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                return ScriptMatch.Failed(e.Message);
            }
        }
    }
}
