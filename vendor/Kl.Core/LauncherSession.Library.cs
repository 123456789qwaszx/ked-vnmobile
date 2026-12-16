namespace Kl.Core;

public sealed record LibraryResult(LibraryItem? Item, string? Problem);
public sealed record LibraryList<T>(IReadOnlyList<T> Items, IReadOnlyList<string> Problems);

public sealed partial class LauncherSession
{
    private static bool ContentError(Exception e) => e is IOException or InvalidDataException or UnauthorizedAccessException
        or ArgumentException or NotSupportedException or System.Text.Json.JsonException;

    public string? ShowLibrary()
    {
        try
        {
            ContentUnit.RejectLink(_paths.LibraryDirectory);
            return ShowFolder(Directory.CreateDirectory(_paths.LibraryDirectory).FullName);
        }
        catch (Exception e) when (ContentError(e)) { return e.Message; }
    }

    public LibraryList<ContentUnit> ProjectContents(string project)
    {
        List<ContentUnit> items = [];
        try
        {
            var read = KedProject.Read(project);
            if (read.Project is not { } view)
                return new([], [read.Problem!]);
            items.AddRange(ContentUnit.Discover(view));
            return new(items, []);
        }
        catch (Exception e) when (ContentError(e)) { return new(items, [e.Message]); }
    }

    public LibraryList<LibraryItem> LibraryContents() => LibraryContents(null);

    private LibraryList<LibraryItem> LibraryContents(Dictionary<string, Dictionary<string, string>>? contents)
    {
        List<LibraryItem> items = [];
        List<string> problems = [];
        try
        {
            ContentUnit.RejectLink(_paths.LibraryDirectory);
            if (!Directory.Exists(_paths.LibraryDirectory)) return new([], []);
            foreach (string file in Directory.EnumerateFiles(_paths.LibraryDirectory, "*.kedpack"))
            {
                try
                {
                    ContentUnit.RejectLink(file);
                    using var input = File.OpenRead(file);
                    Dictionary<string, string>? paths = contents == null ? null : [];
                    var item = ContentPackage.Read(input, verify: false, paths: paths);
                    if (Path.GetFileName(file) != item.FileName)
                        throw new InvalidDataException("파일 이름이 바뀌었습니다. 패키지 열기로 다시 등록하세요.");
                    contents?.Add(item.Id, paths!);
                    items.Add(item);
                }
                catch (Exception e) when (ContentError(e))
                {
                    problems.Add($"{Path.GetFileName(file)} · {e.Message}");
                }
            }
        }
        catch (Exception e) when (ContentError(e)) { problems.Add(e.Message); }
        return new([.. items.OrderBy(i => i.Unit.Kind).ThenBy(i => i.FileName)], problems);
    }

    public LibraryResult StoreContent(string project, ContentUnit unit) => Register(output =>
    {
        EnsureProject(project);
        ContentPackage.Pack(project, unit, output);
    });

    public LibraryResult ImportPackage(string path) => Register(output =>
    {
        ContentUnit.RejectLink(path);
        using var input = File.OpenRead(path);
        if (input.Length > ContentPackage.MaxArchive) throw new InvalidDataException("패키지가 너무 큽니다.");
        input.CopyTo(output);
    });

    private LibraryResult Register(Action<Stream> write, MarketOffer? offer = null, Listing? listing = null)
    {
        string folder = _paths.LibraryDirectory;
        string temp = Path.Combine(folder, $".{Guid.NewGuid():N}.part");
        try
        {
            if (listing != null) ValidateListing(listing);
            ContentUnit.RejectLink(folder);
            Directory.CreateDirectory(folder);
            var output = File.Open(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
            try
            {
                LibraryItem item;
                using (output)
                {
                    write(output);
                    output.Position = 0;
                    item = ContentPackage.Read(output, verify: true, expected: offer?.Item);
                }
                string target = Path.Combine(folder, item.FileName);
                if (listing != null)
                {
                    // 이미 보관한 파일은 출처와 내용을 다시 검사한 뒤 그대로 사용한다.
                    if (Path.Exists(target)) return ListLocally(item, listing);
                    if (File.Exists(Receipt(item.Id))) return new(null, "이전에 마켓에서 받은 콘텐츠는 다시 등록할 수 없습니다.");
                    File.Move(temp, target);
                    var result = ListLocally(item, listing);
                    return result.Problem == null ? result : new(item, $"보관함에 저장했지만 마켓 등록에 실패했습니다. {result.Problem}");
                }
                if (Path.Exists(target)) return new(null, "같은 내용의 패키지가 이미 보관함에 있습니다.");
                if (offer == null) File.Move(temp, target);
                else SaveCollected(temp, target, offer);
                return new(item, null);
            }
            finally
            {
                File.Delete(temp);
            }
        }
        catch (Exception e) when (ContentError(e)) { return new(null, e.Message); }
    }

    private static void EnsureProject(string project)
    {
        ContentUnit.RejectLink(project);
        if (KedProject.Read(project).Problem is { } problem) throw new InvalidDataException(problem);
    }

    private const string ExistingContent = "같은 이름의 항목이 있어 기존 파일을 보호했습니다.";

    private static string Destination(string project, ContentUnit unit, out bool exists)
    {
        unit.Validate();
        string target = ContentUnit.Resolve(project, unit.Target);
        exists = Path.Exists(target) || unit.IsStory && Path.Exists(ContentUnit.Resolve(project, $"game/story/{unit.Name}"));
        return target;
    }

    public static (string? Problem, bool Exists) ContentConflict(string project, ContentUnit unit)
    {
        try
        {
            Destination(project, unit, out bool exists);
            return (exists ? ExistingContent : null, exists);
        }
        catch (Exception e) when (ContentError(e)) { return (e.Message, false); }
    }

    // 창고에서 직접 꺼낼 때도 재료와 출처 정보를 함께 확정한다.
    public LibraryResult ApplyContent(string project, LibraryItem item)
    {
        try
        {
            EnsureProject(project);
            using var batch = new CastingBatch(project);
            StageContent(project, item, batch);
            TrackImports(project, batch, new Dictionary<string, LibraryItem> { { item.Unit.Target, item } });
            batch.Commit();
            return new(item, null);
        }
        catch (Exception e) when (ContentError(e)) { return new(null, e.Message); }
    }

    private void StageContent(string project, LibraryItem item, CastingBatch batch)
    {
        string target = Destination(project, item.Unit, out bool exists);
        if (exists) throw new InvalidDataException(ExistingContent);
        ContentUnit.RejectLink(_paths.LibraryDirectory);
        using var input = File.OpenRead(ContentUnit.Resolve(_paths.LibraryDirectory, item.FileName));
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        string stage = Path.Combine(batch.Root, Guid.NewGuid().ToString("N"));
        ContentPackage.Read(input, verify: true, stage, item);
        Destination(project, item.Unit, out exists);
        if (exists) throw new InvalidDataException(ExistingContent);
        batch.Add(stage, target);
    }
}
