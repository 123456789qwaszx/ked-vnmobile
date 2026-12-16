namespace Kl.Core;

/// <summary>같은 부품에 다른 커밋으로 맞춰진 툴 하나.</summary>
public sealed record PinOther(string Name, string Commit);

/// <summary>이 툴의 짝 하나가 다른 툴과 어긋났다.</summary>
public sealed record PinMismatch(string Repo, string Part, string Commit, IReadOnlyList<PinOther> Others);

/// <summary>
/// 툴끼리 짝이 맞는가(docs/SPEC.md §7). 같은 저장소 · 같은 부품을 든 툴들의 커밋을 견준다 —
/// 부품이 다르면 견주지 않는다(진행 코어와 연출 코어는 서로 짝이 아니다). 판정은 경고일 뿐 실행을 막지 않는다.
/// </summary>
public static class PinCheck
{
    /// <param name="tools">툴마다 지금 고른 판 — 깔리지 않은 툴은 넣지 않는다. 열쇠는 툴(저장소 이름).</param>
    /// <returns>어긋난 툴만. 열쇠는 툴.</returns>
    public static IReadOnlyDictionary<string, IReadOnlyList<PinMismatch>> Run(IReadOnlyDictionary<string, ReleaseManifest> tools)
    {
        Dictionary<string, List<PinMismatch>> found = new(StringComparer.Ordinal);

        var groups = tools
            .SelectMany(pair => pair.Value.Pins.Select(pin => (Tool: pair.Key, pair.Value.Name, Pin: pin)))
            .GroupBy(item => (item.Pin.Repo, item.Pin.Part));

        foreach (var group in groups)
        {
            var members = group.ToList();

            foreach (var member in members)
            {
                List<PinOther> others = members
                    .Where(other => other.Tool != member.Tool && !SameCommit(other.Pin.Commit, member.Pin.Commit))
                    .Select(other => new PinOther(other.Name, other.Pin.Commit))
                    .ToList();

                if (others.Count == 0)
                {
                    continue;
                }

                if (!found.TryGetValue(member.Tool, out List<PinMismatch>? list))
                {
                    found[member.Tool] = list = [];
                }

                list.Add(new PinMismatch(member.Pin.Repo, member.Pin.Part, member.Pin.Commit, others));
            }
        }

        return found.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<PinMismatch>)pair.Value, StringComparer.Ordinal);
    }

    /// <summary>커밋은 줄여 적기도 한다 — 짧은 쪽의 길이만큼 앞머리를 견준다.</summary>
    public static bool SameCommit(string left, string right)
    {
        int length = Math.Min(left.Length, right.Length);
        return string.Compare(left, 0, right, 0, length, StringComparison.OrdinalIgnoreCase) == 0;
    }

    /// <summary>부품의 낱말을 사람의 말로 — 모르는 낱말은 그대로.</summary>
    public static string PartLabel(string part) => part switch
    {
        "presentation-core" => "연출 코어",
        "progression-core" => "진행 코어",
        _ => part,
    };

    /// <summary>저장소의 이름을 사람의 말로.</summary>
    public static string RepoLabel(string repo) => repo == "ked-presentation-runtime" ? "런타임" : repo;

    public static string ShortCommit(string commit) => commit.Length > 8 ? commit[..8] : commit;
}
