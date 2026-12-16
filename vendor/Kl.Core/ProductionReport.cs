namespace Kl.Core;

public enum MaterialState { Unassigned, Missing, Invalid, Assigned }
public sealed record ProductionMaterial(CastingField Field, MaterialState State, string Detail, ProjectSource? Credit);

/// <summary>원고와 저장된 배정, 출력 파일을 매번 대조한다. 체크 표시를 별도로 저장하지 않는다.</summary>
public sealed record ProductionReport(CastingPlan Plan, IReadOnlyList<ProductionMaterial> Materials,
    IReadOnlyList<ProjectSource> Sources, string? SourceProblem, bool HasGameFiles, string? PlayerProblem)
{
    public bool Exported => Plan.HasDialogue && Plan.DraftProblem == null;
    public bool HasBrokenBindings => Materials.Any(m => m.State is MaterialState.Missing or MaterialState.Invalid);
    public bool ReadyToPreview => Exported && !HasBrokenBindings && !Plan.NeedsReview &&
        Plan.State == DraftState.Applied && HasGameFiles && PlayerProblem == null;

    public string Next => !Exported ? Plan.DraftProblem ?? "시나리오 편집에서 원고를 저장해 대사와 재생 데이터를 내보내세요."
        : Plan.NeedsReview || HasBrokenBindings ? "캐릭터·배경 설정에서 이전 연결과 누락된 파일을 확인하세요."
        : Plan.State is DraftState.Changed or DraftState.Unknown ? "기존 연출을 확인하세요. 수동 편집한 파일은 그대로 유지됩니다."
        : Plan.State == DraftState.None ? "캐릭터·배경 설정에서 원하는 인물과 배경, 음악을 골라 주세요. 빈 칸은 남겨도 됩니다."
        : Plan.State == DraftState.Pending ? "저장한 배정을 반영하려면 캐릭터·배경 설정에서 연출 초안을 적용하세요."
        : !HasGameFiles ? "재생용 장면이 없거나 비어 있습니다. 시나리오 편집과 연출 편집에서 다시 확인하세요."
        : PlayerProblem ?? "초안이 현재 배정과 일치합니다. 미리보기로 확인하세요.";

    public string Draft => Plan.State switch
    {
        DraftState.None => "초안 없음",
        DraftState.Pending => "배정 저장됨 · 초안에 미반영",
        DraftState.Applied when !Exported => "이전 초안 있음 · 대사 재확인",
        DraftState.Applied => "저장한 배정 반영됨",
        DraftState.Changed => "적용 후 연출 또는 재생 파일 변경",
        _ => "이전 배정표 · 반영 여부 확인 필요",
    };
}

public sealed partial class LauncherSession
{
    public (ProductionReport? Report, string? Problem) CheckProduction(string root, string story)
    {
        var (plan, problem) = LoadCasting(root, story);
        if (plan == null) return (null, problem);
        try
        {
            var sources = plan.Sources;
            var local = plan.Options.Where(o => o.Package == null).ToDictionary(o => o.Path);
            var available = plan.Options.Select(o => o.Kind).ToHashSet();
            List<ProductionMaterial> materials = [];
            foreach (var field in plan.Fields)
            {
                if (!plan.Saved.TryGetValue(field.Key, out var path))
                {
                    string hint = available.Contains(field.Kind) ? "미배정" : "미배정 · 프로젝트와 보관함에 후보 없음";
                    materials.Add(new(field, MaterialState.Unassigned, hint, null));
                    continue;
                }
                var credit = sources.FirstOrDefault(c => c.Includes(path));
                if (!local.TryGetValue(path, out var entry) || entry.Kind != field.Kind)
                {
                    materials.Add(new(field, MaterialState.Missing, "다시 배정 필요 · " + path, credit));
                    continue;
                }
                try
                {
                    CastingMedia.Check(root, entry);
                    materials.Add(new(field, MaterialState.Assigned, entry.Label, credit));
                }
                catch (Exception ex) when (ContentError(ex))
                {
                    materials.Add(new(field, MaterialState.Invalid, ex.Message, credit));
                }
            }
            var scenes = plan.Fields.Where(f => f.Kind == CastingKind.Background).ToArray();
            bool game = scenes.Length > 0 && scenes.All(f =>
                new FileInfo(ContentUnit.Resolve(root, $"game/story/{story}/" + f.Key["background/".Length..])) is { Exists: true, Length: > 0 });
            var choice = KedProject.Read(root).Project is { } view ? SelectionOf(view, true, out _) : null;
            string? player = choice?.Template != null || choice?.Problem != null ? choice.Problem :
                PlayerExecutable() == null ? "도구 관리에서 Player를 설치하거나 실행 파일을 확인하세요." :
                !HasExternalPlayer && KedProject.Read(root).Project is { } project && MatchPlayer(project) is { Ok: false } match ? match.Line : null;
            return (new(plan, materials, sources, plan.SourceProblem, game, player), null);
        }
        catch (Exception ex) when (CastingError(ex)) { return (null, ex.Message); }
    }
}
