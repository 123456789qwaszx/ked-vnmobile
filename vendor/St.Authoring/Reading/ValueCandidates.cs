using Ked.Presentation.Core;

namespace St.Authoring.Reading;

/// <summary>
/// 칸에 적을 값의 후보 — 그 대본에 이미 쓰인 값이다(docs/PLAN.md §4.4 · Q3). 슬롯 · 표정 · 모션 · 이모지처럼
/// 목록에서 고르는 칸에 보인다. 후보에 없는 값도 적을 수 있다 — 값의 뜻은 런타임이 안다.
/// 프로젝트 안의 대본이면 프로젝트의 그림 이름이 그 뒤에 선다(<see cref="ProjectPictures"/> — 배경 · 컷인 판 · 팝업 · 인물).
/// </summary>
public sealed class ValueCandidates
{
    private readonly Dictionary<string, List<string>> _byKey;

    private ValueCandidates(Dictionary<string, List<string>> byKey) => _byKey = byKey;

    /// <summary>그 칸의 후보 — 많이 쓰인 차례. 후보를 모으지 않는 칸이면 빈 목록.</summary>
    public IReadOnlyList<string> For(CommandArgSpec spec)
        => KeyOf(spec) is { } key && _byKey.TryGetValue(key, out List<string>? values) ? values : [];

    /// <summary>줄들에 적힌 값을 칸의 목록(슬롯 · 표정 · 모션 …)마다 모은다.</summary>
    /// <param name="more">
    /// 더 보일 이름 — 목록(catalog)마다(<see cref="ProjectPictures.NamesFor"/>). 대본에 쓰인 값 뒤에 주어진 차례로 서고, 이미 있는 값은 거듭 세우지 않는다
    /// (대소문자를 가리지 않는다 — 플레이어가 그렇게 찾는다).
    /// </param>
    public static ValueCandidates Collect(IEnumerable<LineRead> lines, IReadOnlyDictionary<string, IReadOnlyList<string>>? more = null)
    {
        ArgumentNullException.ThrowIfNull(lines);

        Dictionary<string, Dictionary<string, int>> counts = new(StringComparer.Ordinal);

        foreach (LineReadCommand command in lines.SelectMany(l => l.Steps).SelectMany(s => s.Commands))
        {
            foreach (BoundArg arg in command.Bound)
            {
                if (arg.Token is null || KeyOf(arg.Spec) is not { } key)
                {
                    continue;
                }

                if (!counts.TryGetValue(key, out Dictionary<string, int>? values))
                {
                    counts.Add(key, values = new Dictionary<string, int>(StringComparer.Ordinal));
                }

                values[arg.Token] = values.GetValueOrDefault(arg.Token) + 1;
            }
        }

        Dictionary<string, List<string>> byKey = counts.ToDictionary(
            c => c.Key,
            c => c.Value.OrderByDescending(v => v.Value).ThenBy(v => v.Key, StringComparer.Ordinal).Select(v => v.Key).ToList(),
            StringComparer.Ordinal);

        foreach ((string key, IReadOnlyList<string> names) in more ?? new Dictionary<string, IReadOnlyList<string>>())
        {
            if (!byKey.TryGetValue(key, out List<string>? list))
            {
                byKey.Add(key, list = []);
            }

            HashSet<string> seen = new(list, StringComparer.OrdinalIgnoreCase);
            list.AddRange(names.Where(seen.Add));
        }

        return new ValueCandidates(byKey);
    }

    // 슬롯은 한 목록, 이름 칸은 명세 표가 적은 목록(face · motion · emoji …)마다.
    private static string? KeyOf(CommandArgSpec spec) => spec.Kind switch
    {
        ArgKind.Slot => "slot",
        ArgKind.Name when !string.IsNullOrEmpty(spec.Catalog) => spec.Catalog,
        _ => null,
    };
}
