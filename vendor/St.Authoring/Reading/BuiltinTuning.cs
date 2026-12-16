using System.Text.Json;
using Ked.Presentation.Core;

namespace St.Authoring.Reading;

/// <summary>
/// 내장 튜닝 — 런타임 <c>ExportedTuning/</c>의 사본(리그 스키마 · 기준 해상도)으로 지은, 코어의 폴드가 받는 값(docs/PLAN.md §2.7 L2).
/// 이 툴은 무대를 그리지 않는다 — 폴드로 아는 것은 "어느 슬롯이 어느 자리에 살아 있는가"뿐이라 깊이 · 초상 크기 · 모션은 싣지 않는다
/// (그 커맨드들은 폴드의 Unhandled로 남을 뿐 슬롯의 있고 없음을 바꾸지 않는다).
/// </summary>
public static class BuiltinTuning
{
    private const string Prefix = "Defaults/ExportedTuning/";

    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true };

    private static readonly Lazy<StageReducerTuning> ReducerLazy = new(Load);

    /// <summary>폴드가 받는 튜닝. 읽기만 한다 — 고치지 않는다.</summary>
    public static StageReducerTuning Reducer => ReducerLazy.Value;

    private static StageReducerTuning Load()
    {
        RigSchemasFileDto rigs = JsonSerializer.Deserialize<RigSchemasFileDto>(Text("rig-schemas.json"), Json)
            ?? throw new InvalidDataException("내장 리그 스키마가 비었다.");

        using JsonDocument resolution = JsonDocument.Parse(Text("base-resolution.json"));
        JsonElement size = resolution.RootElement.GetProperty("referenceResolution");
        float width = size.GetProperty("x").GetSingle();
        float height = size.GetProperty("y").GetSingle();

        return new StageReducerTuning
        {
            RigSchemas = rigs,
            ReferenceStageWidth = width,
            BaseResolution = new Vec2(width, height),
            RoleAnchors = new RoleAnchorTuningBodyDto(),
        };
    }

    private static string Text(string file)
    {
        string wanted = Prefix + file;

        // LogicalName의 구분자는 빌드한 OS를 따른다 — 양쪽 다 받는다.
        foreach (string name in typeof(BuiltinTuning).Assembly.GetManifestResourceNames())
        {
            if (string.Equals(name.Replace('\\', '/'), wanted, StringComparison.Ordinal))
            {
                using Stream stream = typeof(BuiltinTuning).Assembly.GetManifestResourceStream(name)
                    ?? throw new InvalidOperationException($"내장 리소스를 열 수 없다: {name}");
                using StreamReader reader = new(stream);
                return reader.ReadToEnd();
            }
        }

        throw new InvalidOperationException($"내장 리소스가 없다: {wanted}");
    }
}
