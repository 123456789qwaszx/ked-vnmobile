using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Vn.Authoring.Serialization;
using Vn.Authoring.Strings;

namespace Vn.Authoring.Chapters;

/// <summary>
/// 한 번의 보내기 결과.
/// </summary>
/// <param name="Sent">보낸 형식과 그 자리 — 「진행 JSON → ../game」.</param>
/// <param name="Missing">정했지만 그 폴더가 없어 못 보낸 형식과 자리. 폴더는 만들지 않는다.</param>
/// <param name="Failed">쓰거나 걷지 못한 파일(잠김 · 권한).</param>
/// <param name="Removed">이번에 걷은 지난 파일 — 이 툴이 보낸 그대로였다.</param>
/// <param name="Held">연출 층이 있어 보내지 않은 형식 — 대사 Yarn. 게임 Yarn은 합치기가 쓴다(잘못이 아니라 알림이다).</param>
public sealed record ExportDeliveryRun(
    IReadOnlyList<string> Sent,
    IReadOnlyList<string> Missing,
    IReadOnlyList<string> Failed,
    IReadOnlyList<string> Removed,
    IReadOnlyList<string>? Held = null)
{
    public static ExportDeliveryRun Empty { get; } = new([], [], [], []);

    /// <summary>
    /// 나간 자리 — 「보낸 곳 → 진행 JSON ../game · 대사 Yarn …」, 이어서 연출 층이 있어 보내지 않은 것. 말할 것이 없으면 null.
    /// </summary>
    public string? Where
    {
        get
        {
            string? sent = Sent.Count == 0 && Removed.Count == 0
                ? null
                : Msg.Export_CopiedTo + string.Join(" · ", Sent) +
                  (Removed.Count == 0 ? string.Empty : string.Format(Msg.Export_RemovedOldFiles, string.Join(", ", Removed)));

            string? held = Held is { Count: > 0 } kept
                ? string.Join(" · ", kept.Select(label => string.Format(Msg.Export_HeldForStaging, label)))
                : null;

            return string.Join(" · ", new[] { sent, held }.Where(part => part is not null)) is { Length: > 0 } text ? text : null;
        }
    }

    /// <summary>복제하지 못한 것 — 없으면 null.</summary>
    public string? Problem => Missing.Count == 0 && Failed.Count == 0
        ? null
        : string.Join("\n", new[]
        {
            Missing.Count == 0
                ? null
                : string.Format(Msg.Export_NotCopiedBecauseMirrorFolder, string.Join(" · ", Missing)),
            Failed.Count == 0
                ? null
                : string.Format(Msg.Export_CouldnTWriteToOr, string.Join(", ", Failed))
        }.Where(part => part is not null));
}

/// <summary>
/// <b>보내기</b> — 저장할 때 <c>exported/</c>를 형식마다 보낼 곳(<see cref="ExportDestinations"/>)으로 비춘다(2026-11-17 ·
/// export-destinations). <c>exported/</c>는 바뀔 때마다 나가는 툴의 작업 사본이고, 보낼 곳(게임 폴더 등
/// 프로젝트 밖)에는 <b>저장할 때만</b> 쓴다 — 저장 안 된 중간 상태가 런타임 저장소에 나가 유니티가 다시 읽거나 git에 잡히지 않게.
///
/// <b>보낸 기록</b>(<c>exported/.delivered.json</c>)이 이 툴이 보낸 파일과 그 바이트의 지문을 든다. 이번에 안 보낸 파일은 <b>기록과 바이트가
/// 같을 때만</b> 걷는다 — 보낼 곳은 다른 프로젝트 · 견본과 나눠 쓰는 폴더라, 사람이 고쳤거나 남이 둔 파일은 건드리지 않는다. 보낼 곳을 바꾸거나
/// 끈 형식은 옛 폴더를 건드리지 않는다(기록만 놓는다).
///
/// <b>ked 프로젝트 안의 이야기</b>는 보낼 곳을 적지 않아도 게임 폴더(<c>game/story/&lt;이야기&gt;</c>)로 간다(<see cref="ExportDestinations.PlaceOf"/> ·
/// 2026-12-10) — 그 폴더는 없으면 만든다(자리가 정해져 있어 엉뚱한 곳에 서지 않는다). 대사 Yarn은 <b>연출 층이 없을 때만</b> 거기로 간다.
/// 연출 층이 생기면 그때부터 보내지 않고, 이미 보낸 대사 Yarn은 <b>걷지 않고 둔다</b>(기록만 놓는다) — 걷으면 합치기가 쓰기 전까지 플레이어가
/// 틀 것이 없다. 그 파일은 합치기(ked-story-tools)가 넘겨받는다.
///
/// 보낼 곳의 파일은 <b>한 번에 바꿔 쓴다</b>(<see cref="AtomicFile"/>) — 플레이어가 0.5초마다 게임 폴더를 훑는다.
/// </summary>
public static class ExportDelivery
{
    /// <summary>보낸 기록 — <c>exported/</c> 안. 자리는 프로젝트 폴더 기준 상대 경로로 적는다(PC 사이에서 diff가 조용하게).</summary>
    public const string RecordFileName = ".delivered.json";

    public static ExportDeliveryRun Deliver(string projectPath, ExportDestinations destinations)
    {
        ArgumentNullException.ThrowIfNull(projectPath);
        ArgumentNullException.ThrowIfNull(destinations);

        string exported = Path.GetDirectoryName(ChapterExportService.ExportPathFor(projectPath, "_"))!;

        if (!Directory.Exists(exported))
        {
            return ExportDeliveryRun.Empty;
        }

        string projectFolder = Path.GetDirectoryName(Path.GetFullPath(projectPath))!;
        string recordPath = Path.Combine(exported, RecordFileName);
        List<Delivered> before = ReadRecord(recordPath, projectFolder);
        var after = new List<Delivered>();
        var sent = new List<string>();
        var missing = new List<string>();
        var failed = new List<string>();
        var removed = new List<string>();
        var held = new List<string>();

        foreach (ExportFormat format in ExportDestinations.Formats)
        {
            ExportPlace place = destinations.PlaceOf(projectPath, format);

            if (place.Folder is not { } folder || place.Label is not { } written)
            {
                if (place.HeldForStaging)
                {
                    held.Add(ExportDestinations.LabelOf(format));   // 연출 층이 있다 — 이미 보낸 것은 걷지 않고 둔다
                }

                continue;   // 보내지 않는 형식 — 옛 기록은 놓는다(옛 폴더를 건드리지 않는다)
            }

            // 대사 Yarn의 보낼 곳을 게임 폴더(진행 JSON이 가는 곳)와 같게 적은 것은 받지 않는다 — 게임의 Yarn 프로젝트가 연출 든 Yarn과
            //   같은 노드 이름을 둘 읽어 컴파일이 깨진다. 설정 창이 받지 않지만 손으로 고친 파일도 여기서 막는다. ked 프로젝트 안에서 적지 않고
            //   가는 것(연출 층이 없는 이야기 — place.FromProject)은 이 툴의 대사 Yarn이 곧 게임 Yarn이라 막지 않는다.
            if (format == ExportFormat.DialogueYarn && !place.FromProject &&
                destinations.PlaceOf(projectPath, ExportFormat.Progression).Folder is { } game &&
                SameFolder(game, folder))
            {
                failed.Add(string.Format(Msg.Export_NotCopiedToSamePlace, ExportDestinations.LabelOf(format)));
                after.AddRange(before.Where(item => item.Format == format));
                continue;
            }

            if (!Directory.Exists(folder) && !(place.FromProject && TryCreate(folder)))
            {
                missing.Add($"{ExportDestinations.LabelOf(format)} {written}");
                after.AddRange(before.Where(item => item.Format == format));   // 폴더가 다시 보이면 그때 걷는다
                continue;
            }

            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string source in SourcesOf(exported, format))
            {
                string name = Path.GetFileName(source);
                names.Add(name);

                try
                {
                    byte[] bytes = File.ReadAllBytes(source);
                    string target = Path.Combine(folder, name);

                    if (!File.Exists(target) || !File.ReadAllBytes(target).SequenceEqual(bytes))
                    {
                        AtomicFile.WriteAllBytes(target, bytes);
                    }

                    after.Add(new Delivered(format, folder, name, Hash(bytes)));
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    failed.Add(name);
                }
            }

            // 이번에 안 보낸 것 — 같은 폴더에 이 툴이 보낸 그대로 남아 있으면 걷는다.
            foreach (Delivered stale in before.Where(item =>
                         item.Format == format && SameFolder(item.Folder, folder) && !names.Contains(item.Name)))
            {
                string target = Path.Combine(folder, stale.Name);

                try
                {
                    if (File.Exists(target) && Hash(File.ReadAllBytes(target)) == stale.Hash)
                    {
                        File.Delete(target);
                        removed.Add(stale.Name);
                    }
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    failed.Add(stale.Name);
                    after.Add(stale);   // 다음에 다시 걷는다
                }
            }

            sent.Add($"{ExportDestinations.LabelOf(format)} {written}");
        }

        WriteRecord(recordPath, projectFolder, after);

        return new ExportDeliveryRun(sent, missing, failed, removed, held);
    }

    /// <summary>ked 프로젝트의 자리(게임 폴더)를 만든다 — 못 만들면 거짓(「복제할 폴더가 없다」로 알린다).</summary>
    private static bool TryCreate(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>그 형식이 <c>exported/</c>에서 보낼 파일들 — 진행 JSON은 바로 아래, 대사 Yarn은 <c>yarn/</c> 아래.</summary>
    private static IEnumerable<string> SourcesOf(string exported, ExportFormat format)
    {
        (string folder, string pattern) = format switch
        {
            ExportFormat.Progression => (exported, "*" + ChapterExportService.ExportFileSuffix),
            _ => (Path.Combine(exported, ChapterYarnExporter.FolderName), "*" + ChapterYarnExporter.FileExtension)
        };

        return Directory.Exists(folder) ? Directory.EnumerateFiles(folder, pattern).Order(StringComparer.Ordinal) : [];
    }

    private sealed record Delivered(ExportFormat Format, string Folder, string Name, string Hash);

    private static bool SameFolder(string left, string right) =>
        string.Equals(
            Path.GetFullPath(left).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            Path.GetFullPath(right).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            StringComparison.OrdinalIgnoreCase);

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    /// <summary>기록 — 읽지 못하면 빈 기록이다(그러면 걷지 않을 뿐이다 — 지우는 일은 늘 아는 것만 한다).</summary>
    private static List<Delivered> ReadRecord(string path, string projectFolder)
    {
        try
        {
            if (!File.Exists(path) || JsonNode.Parse(File.ReadAllText(path)) is not JsonObject root)
            {
                return [];
            }

            return [.. (root["files"] as JsonArray ?? []).OfType<JsonObject>()
                .Select(item => (
                    Format: Enum.TryParse((string?)item["format"], ignoreCase: true, out ExportFormat format) ? format : (ExportFormat?)null,
                    Folder: (string?)item["folder"],
                    Name: (string?)item["name"],
                    Hash: (string?)item["sha256"]))
                .Where(item => item.Format is not null && item.Folder is not null && item.Name is not null && item.Hash is not null)
                .Select(item => new Delivered(
                    item.Format!.Value, ExportDestinations.ResolveFolder(Path.Combine(projectFolder, "_"), item.Folder!), item.Name!, item.Hash!))];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Text.Json.JsonException
                                              or InvalidOperationException or FormatException)
        {
            return [];
        }
    }

    private static void WriteRecord(string path, string projectFolder, List<Delivered> items)
    {
        try
        {
            if (items.Count == 0)
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }

                return;
            }

            var files = new JsonArray();

            foreach (Delivered item in items.OrderBy(item => item.Format).ThenBy(item => item.Name, StringComparer.Ordinal))
            {
                files.Add(new JsonObject
                {
                    ["format"] = item.Format.ToString(),
                    ["folder"] = ExportDestinations.Relativize(Path.Combine(projectFolder, "_"), item.Folder),
                    ["name"] = item.Name,
                    ["sha256"] = item.Hash
                });
            }

            JsonSupport.WriteAtomic(path, JsonSupport.ToDeterministicText(new JsonObject
            {
                [Msg.Export_NoteKey] = Msg.Export_RecordNote,   // 적을 때의 화면 언어로(english-ui E8) — 읽을 때는 보지 않는다
                ["files"] = files
            }));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // 기록을 못 남기면 다음에 걷지 못할 뿐이다 — 보낸 것은 이미 나갔다.
        }
    }
}
