using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Kl.Core;

public sealed record DistributionReview(string Project, string Story, bool AllAssets, string Title, string Player,
    int Episodes, int Lines, long Bytes, string[] Content, string[] Runtime, string Credits, string[] Warnings, string Revision);

public sealed partial class LauncherSession
{
    private sealed record ExportFile(string Source, string Name, string Hash, long Size);
    private sealed record ExportPlan(DistributionReview Review, PlayerTemplate Player, string Run, ExportFile[] Files);

    public (DistributionReview? Review, string? Problem) ReviewDistribution(string project, string story, bool allAssets = false)
    {
        try { return (PrepareDistribution(project, story, allAssets).Review, null); }
        catch (Exception e) when (CastingError(e)) { return (null, e.Message); }
    }

    private ExportPlan PrepareDistribution(string project, string story, bool allAssets)
    {
        EnsureProject(project);
        var view = KedProject.Read(project).Project ?? throw new InvalidDataException("작품을 다시 여세요.");
        if (!view.Stories.Any(s => s.Name == story && s.HasGame))
            throw new InvalidDataException("선택한 이야기의 재생 데이터가 없습니다.");
        var data = new DistributionStory(project, story);
        data.Inspect(allAssets);
        var sources = ReadSources(project, out _);
        if (view.Stories.Single(s => s.Name == story).Manuscript != null)
        {
            var (plan, issue) = LoadCasting(project, story);
            if (issue != null) data.Warnings.Add("원고 확인 필요 · " + issue);
            if (plan?.DraftProblem is { } problem) throw new InvalidDataException(problem);
            if (plan is { State: DraftState.Pending } || plan?.NeedsReview == true)
                throw new InvalidDataException("배정이 아직 반영되지 않았습니다. 프로젝트 편집 화면에서 배정을 확인하세요.");
            if (plan is { State: DraftState.Changed or DraftState.Unknown })
                data.Warnings.Add("초안과 다른 연출이 있습니다. 현재 재생본을 확인하세요.");
        }

        var selection = SelectionOf(view, true, out var executable);
        if (selection.Problem != null) throw new InvalidDataException(selection.Problem);
        var player = selection.Template ?? (InstalledPlayer is { } installed ? PlayerTemplate.Standard(installed) :
            throw new InvalidDataException("도구 관리에서 Player를 설치하거나 프로젝트 편집 화면에서 외부 Player를 선택하세요."));
        if (DistributionCommands.Check(player, data.Commands) is { } warning) data.Warnings.Add(warning);
        executable ??= ResolvePlayer(player, view.Player, true);
        string playerFolder = Path.GetDirectoryName(executable)!;
        string run = Path.GetFileName(executable);
        string[] runtime = RuntimeFiles(playerFolder, run, player, data.Warnings);
        string credits = DistributionCredits(view, story, player, data, sources);
        var files = new List<ExportFile>();
        void Include(string root, string relative, string name)
        {
            var file = ContentUnit.Resolve(root, relative);
            if (!File.Exists(file)) throw new InvalidDataException($"배포에 필요한 파일이 없습니다 · {relative}");
            using var input = File.OpenRead(file);
            if (input.Length == 0 && (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Content/", StringComparison.Ordinal)))
                throw new InvalidDataException($"빈 파일입니다 · {relative}");
            string hash = Convert.ToHexStringLower(SHA256.HashData(input));
            files.Add(new(file, name, hash, input.Length));
        }
        Include(_paths.Root, "export/KedStart.exe", "start.exe");
        foreach (string relative in runtime) Include(playerFolder, relative, "Player/" + relative);
        foreach (string relative in data.Files) Include(project, relative, "Content/" + relative);
        if (files.Select(f => f.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != files.Count)
            throw new InvalidDataException("Windows에서 이름이 겹치는 파일이 있습니다.");
        if (player.ExeSha256 != null && files.Single(f => f.Name == "Player/" + run).Hash != player.ExeSha256)
            throw new InvalidDataException("Player가 바뀌었습니다.");
        string revision = CastingFile.Hash(JsonSerializer.SerializeToUtf8Bytes(new
        {
            view.Name,
            view.Player,
            story,
            player,
            selection.Revision,
            allAssets,
            files,
            credits,
            data.Warnings
        }));
        var review = new DistributionReview(project, story, allAssets, view.Name, player.Label,
            data.Episodes, data.Lines, files.Sum(f => f.Size), [.. data.Files], runtime, credits, [.. data.Warnings], revision);
        return new(review, player, run, [.. files]);
    }

    private static string[] RuntimeFiles(string folder, string run, PlayerTemplate player, SortedSet<string> warnings)
    {
        ContentUnit.CheckPath(run);
        ContentUnit.RejectLink(folder);
        if (!run.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Windows 실행 파일이 필요합니다.");
        string data = Path.GetFileNameWithoutExtension(run) + "_Data";
        var files = new SortedSet<string>(StringComparer.Ordinal) { run };
        bool standard = player.Id == PlayerTemplate.BuiltIn;
        if (standard || Directory.Exists(ContentUnit.Resolve(folder, data)))
        {
            files.Add("UnityPlayer.dll");
            files.Add(data + "/globalgamemanagers");
            foreach (string name in new[] { "UnityCrashHandler64.exe", "GameAssembly.dll", "baselib.dll", "WinPixEventRuntime.dll" })
                if (File.Exists(ContentUnit.Resolve(folder, name))) files.Add(name);
            foreach (string directory in new[] { data, "MonoBleedingEdge", "D3D12" })
                foreach (var path in DistributionStory.Walk(folder, directory))
                    if (!path.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase) &&
                        !path.EndsWith(".log", StringComparison.OrdinalIgnoreCase)) files.Add(path);
            if (!files.Contains("GameAssembly.dll"))
            {
                files.Add("MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll");
                files.Add(data + "/Managed/Assembly-CSharp.dll");
            }
        }
        if (!standard)
        {
            string manifest = ContentUnit.Resolve(folder, "ked-runtime-files.json");
            if (File.Exists(manifest))
            {
                using var input = File.OpenRead(manifest);
                if (input.Length > 1024 * 1024 || JsonSerializer.Deserialize<string[]>(input) is not { } extra)
                    throw new InvalidDataException("ked-runtime-files.json 파일 목록을 확인하세요.");
                foreach (string file in extra)
                {
                    ContentUnit.CheckPath(file);
                    files.Add(file);
                }
            }
            warnings.Add("외부 Player의 부속 파일과 저장 방식을 확인하세요. Unity 이외의 추가 파일은 ked-runtime-files.json에 지정합니다.");
        }
        return [.. files];
    }

    private static string DistributionCredits(ProjectView project, string story, PlayerTemplate player,
        DistributionStory data, ProjectSource[] sources)
    {
        var targets = new SortedSet<string>(StringComparer.Ordinal) { "stories/" + story, player.Unit.Target };
        foreach (string file in data.Files)
        {
            if (file.StartsWith("assets/portraits/", StringComparison.Ordinal)) targets.Add(string.Join('/', file.Split('/').Take(3)));
            else if (file.StartsWith("assets/", StringComparison.Ordinal) || file.EndsWith("motions.json", StringComparison.Ordinal)
                || file == "game/emojis.json") targets.Add(file);
        }
        StringBuilder text = new();
        text.AppendLine(project.Name).AppendLine($"이야기 · {story}").AppendLine($"Player · {player.Label}");
        foreach (var target in targets)
        {
            var credit = sources.FirstOrDefault(c => c.Target == target);
            text.AppendLine().AppendLine(target);
            if (credit?.Source is { } listing)
                text.AppendLine($"{listing.Title} · {listing.Creator}").AppendLine(listing.Terms);
            else
            {
                text.AppendLine("창작자와 이용 조건 미기록");
                data.Warnings.Add($"이용 조건 직접 확인 · {target}");
            }
        }
        return text.ToString();
    }

    public (string? File, string? Problem) ExportDistribution(DistributionReview reviewed, string parent, string title)
    {
        string? pending = null;
        bool created = false;
        try
        {
            ContentUnit.CheckPath(title);
            if (title.Length > 80 || title.Contains('/')) throw new InvalidDataException("작품 이름은 1~80자로 입력하세요.");
            parent = Path.GetFullPath(parent);
            ContentUnit.RejectLink(parent);
            if (!Directory.Exists(parent) || KedProject.Find(parent) != null)
                throw new InvalidDataException("프로젝트 밖의 저장 위치를 선택하세요.");
            string destination = ContentUnit.Resolve(parent, title + ".zip");
            if (Path.Exists(destination)) throw new InvalidDataException("같은 이름의 ZIP이 이미 있습니다. 이름이나 저장 위치를 바꾸세요.");
            var plan = PrepareDistribution(reviewed.Project, reviewed.Story, reviewed.AllAssets);
            if (plan.Review.Revision != reviewed.Revision) throw new InvalidDataException("검토 후 파일이 바뀌었습니다. 다시 검사하세요.");
            string edition = Guid.NewGuid().ToString("N");
            string content = $"Content/{edition}/";
            string gameName = title + ".exe";
            pending = Path.Combine(parent, $".ked-{edition}.part");
            using (var output = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var zip = new ZipArchive(output, ZipArchiveMode.Create, false, Encoding.UTF8))
            {
                created = true;
                foreach (var file in plan.Files)
                {
                    string name = file.Name == "start.exe" ? gameName :
                        file.Name.StartsWith("Content/", StringComparison.Ordinal) ? content + file.Name[8..] : file.Name;
                    ContentUnit.RejectLink(file.Source);
                    using var input = File.OpenRead(file.Source);
                    using var entry = zip.CreateEntry(name, CompressionLevel.Fastest).Open();
                    if (ContentPackage.Copy(input, entry, file.Size) != file.Hash)
                        throw new InvalidDataException($"복사 중 파일이 바뀌었습니다 · {file.Name}");
                }
                void Add(string name, byte[] bytes)
                {
                    using var stream = zip.CreateEntry(name).Open();
                    stream.Write(bytes);
                }
                Add(GameStart.FileName, JsonSerializer.SerializeToUtf8Bytes(new
                {
                    format = GameStart.Format,
                    edition,
                    player = plan.Run,
                    story = reviewed.Story,
                    sha256 = plan.Files.Single(f => f.Name == "Player/" + plan.Run).Hash
                }));
                Add(content + KedProject.FileName, JsonSerializer.SerializeToUtf8Bytes(new
                {
                    format = "ked-project/1",
                    name = title,
                    player = plan.Player.ProjectVersion
                }));
                string credits = title + plan.Review.Credits[plan.Review.Title.Length..];
                Add("Credits.txt", Encoding.UTF8.GetBytes(credits));
                string readme = $"{title}\r\n\r\n압축을 새 폴더에 모두 풀고 {gameName} 파일을 실행하세요.\r\n" +
                    "Player 폴더 안의 파일은 직접 실행하지 마세요. 쓰기 가능한 경로에 풀어 주세요.\r\n" +
                    "폴더를 옮기거나 새 배포본으로 교체하면 이전 저장 기록을 찾지 못할 수 있습니다.\r\n" +
                    "창작자와 이용 조건은 Credits.txt에서 확인하세요.\r\n";
                Add("README.txt", Encoding.UTF8.GetBytes(readme));
            }
            File.Move(pending, destination);
            return (destination, null);
        }
        catch (Exception e) when (CastingError(e)) { return (null, e.Message); }
        finally
        {
            if (created && pending != null && File.Exists(pending))
            {
                try { File.Delete(pending); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
        }
    }
}
