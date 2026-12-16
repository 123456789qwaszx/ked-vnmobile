using System.Text.Json;
using System.Text.Json.Serialization;

namespace Kl.Core;

public sealed record Listing(string Title, string Creator, string Terms);
public sealed record MarketOffer(LibraryItem Item, Listing Info);
public sealed record StudioPart(LibraryItem Item, Listing? Source);

public sealed partial class LauncherSession
{
    private sealed record Credit(string Format, string Id, Listing Info);
    private static readonly JsonSerializerOptions MarketJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 10,
        WriteIndented = true,
    };

    private string Market => Path.Combine(_paths.Root, "market");
    private static void ValidateListing(Listing info)
    {
        static bool Ok(string text, int max) => !string.IsNullOrWhiteSpace(text) && text.Length <= max &&
            !text.Any(char.IsControl) && text.Trim() == text;
        if (!Ok(info.Title, 80) || !Ok(info.Creator, 60) || !Ok(info.Terms, 300))
            throw new InvalidDataException("제목, 창작자, 이용 조건을 모두 입력하세요.");
    }

    private static Listing ReadCredit(string file, string id)
    {
        ContentUnit.RejectLink(file);
        using var input = File.OpenRead(file);
        if (input.Length > 8192 || JsonSerializer.Deserialize<Credit>(input, MarketJson) is not
            { Format: "ked-listing/1" } credit || credit.Id != id)
            throw new InvalidDataException("등록 정보와 패키지 번호가 다릅니다.");
        ValidateListing(credit.Info);
        return credit.Info;
    }

    private static byte[] CreditBytes(MarketOffer offer) =>
        JsonSerializer.SerializeToUtf8Bytes(new Credit("ked-listing/1", offer.Item.Id, offer.Info), MarketJson);

    private string Receipt(string id) => ContentUnit.Resolve(_paths.LibraryDirectory, id + ".source.json");

    public LibraryList<StudioPart> StudioContents()
    {
        var library = LibraryContents();
        List<StudioPart> parts = [];
        List<string> problems = [.. library.Problems];
        foreach (var item in library.Items)
        {
            try
            {
                var path = Receipt(item.Id);
                parts.Add(new(item, File.Exists(path) ? ReadCredit(path, item.Id) : null));
            }
            catch (Exception e) when (ContentError(e)) { problems.Add($"{item.Unit.Name} · {e.Message}"); }
        }
        return new(parts, problems);
    }

    public byte[]? PreviewPicture(LibraryItem item, bool fromMarket)
    {
        try
        {
            string root = fromMarket ? Market : _paths.LibraryDirectory;
            ContentUnit.RejectLink(root);
            string file = ContentUnit.Resolve(root, fromMarket ? item.Id + "/content.kedpack" : item.FileName);
            using var input = File.OpenRead(file);
            return ContentPackage.Preview(input, item);
        }
        catch (Exception e) when (ContentError(e)) { return null; }
    }

    public string? ShowMarket()
    {
        try
        {
            ContentUnit.RejectLink(Market);
            return ShowFolder(Directory.CreateDirectory(Market).FullName);
        }
        catch (Exception e) when (ContentError(e)) { return e.Message; }
    }

    public LibraryList<MarketOffer> MarketContents()
    {
        List<MarketOffer> offers = [];
        List<string> problems = [];
        try
        {
            ContentUnit.RejectLink(Market);
            if (!Directory.Exists(Market)) return new([], []);
            foreach (var folder in Directory.EnumerateDirectories(Market))
            {
                string id = Path.GetFileName(folder);
                if (id.StartsWith('.')) continue;
                try
                {
                    if (id.Length != 64 || !id.All(char.IsAsciiHexDigit)) throw new InvalidDataException("등록 폴더 이름을 확인하세요.");
                    ContentUnit.RejectLink(folder);
                    var info = ReadCredit(ContentUnit.Resolve(folder, "listing.json"), id);
                    using var file = File.OpenRead(ContentUnit.Resolve(folder, "content.kedpack"));
                    var item = ContentPackage.Read(file, verify: false);
                    if (item.Id != id) throw new InvalidDataException("등록 후 패키지가 변경되었습니다.");
                    offers.Add(new(item, info));
                }
                catch (Exception e) when (ContentError(e)) { problems.Add($"{id[..Math.Min(8, id.Length)]} · {e.Message}"); }
            }
        }
        catch (Exception e) when (ContentError(e)) { problems.Add(e.Message); }
        return new([.. offers.OrderBy(o => o.Item.Unit.Kind).ThenBy(o => o.Info.Title)], problems);
    }

    // 이 PC의 마켓 폴더에 등록한다. 외부 전송이나 사용자 인증은 없다.
    public LibraryResult ListLocally(LibraryItem item, Listing info)
    {
        try
        {
            ValidateListing(info);
            ContentUnit.RejectLink(_paths.LibraryDirectory);
            ContentUnit.RejectLink(Market);
            Directory.CreateDirectory(Market);
            if (File.Exists(Receipt(item.Id))) return new(null, "마켓에서 받은 자료는 다시 등록할 수 없습니다.");
            using var input = File.OpenRead(ContentUnit.Resolve(_paths.LibraryDirectory, item.FileName));
            ContentPackage.Read(input, true, expected: item);
            if (!SaveListing(input, item, info)) return new(null, "이미 등록한 패키지입니다.");
            return new(item, null);
        }
        catch (Exception e) when (ContentError(e)) { return new(null, e.Message); }
    }

    // 완성한 폴더만 노출하고 먼저 등록한 항목의 이용 조건을 보존한다.
    private bool SaveListing(Stream input, LibraryItem item, Listing info)
    {
        var target = ContentUnit.Resolve(Market, item.Id);
        if (Path.Exists(target)) return false;
        var tmp = Path.Combine(Market, "." + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        try
        {
            input.Position = 0;
            using (var output = File.Open(Path.Combine(tmp, "content.kedpack"), FileMode.CreateNew, FileAccess.Write))
                input.CopyTo(output);
            File.WriteAllBytes(Path.Combine(tmp, "listing.json"), CreditBytes(new(item, info)));
            Directory.Move(tmp, target);
            return true;
        }
        finally { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); }
    }

    public LibraryResult Collect(MarketOffer offer) => Register(output =>
    {
        ContentUnit.RejectLink(Market);
        var folder = ContentUnit.Resolve(Market, offer.Item.Id);
        if (ReadCredit(ContentUnit.Resolve(folder, "listing.json"), offer.Item.Id) != offer.Info)
            throw new InvalidDataException("이용 조건이나 등록 정보가 바뀌었습니다. 다시 확인하세요.");
        using var file = File.OpenRead(ContentUnit.Resolve(folder, "content.kedpack"));
        if (file.Length > ContentPackage.MaxArchive) throw new InvalidDataException("패키지가 너무 큽니다.");
        file.CopyTo(output);
    }, offer);

    private void SaveCollected(string temp, string target, MarketOffer offer)
    {
        string meta = Receipt(offer.Item.Id);
        if (Path.Exists(meta)) throw new InvalidDataException("기존 출처 정보를 확인하세요.");
        string pending = temp + ".json";
        try
        {
            File.WriteAllBytes(pending, CreditBytes(offer));
            File.Move(pending, meta);
            try { File.Move(temp, target); }
            catch { File.Delete(meta); throw; }
        }
        finally { File.Delete(pending); }
    }

    // 선택한 버전들을 임시 프로젝트에 복사한 다음 완성된 폴더를 한 번에 옮긴다.
    public ProjectRead Assemble(string parent, string name, IReadOnlyList<StudioPart> selection)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(name) || name.Length > 80 || name.Contains('/'))
                throw new InvalidDataException("작품 이름을 1~80자로 입력하세요.");
            ContentUnit.CheckPath(name);
            parent = Path.GetFullPath(parent);
            ContentUnit.RejectLink(parent);
            if (!Directory.Exists(parent) || KedProject.Find(parent) != null)
                throw new InvalidDataException("프로젝트 밖의 저장 위치를 선택하세요.");
            string dest = ContentUnit.Resolve(parent, name);
            if (Path.Exists(dest)) throw new InvalidDataException("같은 이름의 파일이나 폴더가 있습니다.");
            var parts = selection.ToArray();
            if (parts.Count(p => p.Item.Unit.IsStory) != 1)
                throw new InvalidDataException("시작할 원고 한 편을 선택하세요.");
            if (parts.DistinctBy(p => p.Item.Unit.Target, StringComparer.OrdinalIgnoreCase).Count() != parts.Length)
                throw new InvalidDataException("같은 이름의 에셋은 한 버전만 선택하세요.");
            if (parts.Count(p => p.Item.Unit.IsPlayer) > 1)
                throw new InvalidDataException("작품을 재생할 Player는 하나만 선택하세요.");
            var owned = StudioContents().Items.ToHashSet();
            if (!parts.All(owned.Contains)) throw new InvalidDataException("보관함이나 이용 조건이 바뀌었습니다. 다시 선택하세요.");
            string scratch = Path.Combine(parent, ".ked-" + Guid.NewGuid().ToString("N"));
            string stage = Path.Combine(scratch, name);
            var template = parts.FirstOrDefault(p => p.Item.Unit.IsPlayer)?.Item.Player;
            if (template != null) ResolvePlayer(template, null, true);
            string? player = template?.ProjectVersion ?? (InstalledPlayer is { } version ? PlayerMatch.Short(version) : null);
            try
            {
                if (KedProject.Create(stage, player) is { } problem) throw new InvalidDataException(problem);
                using (var batch = new CastingBatch(stage))
                {
                    foreach (var part in parts) StageContent(stage, part.Item, batch);
                    batch.Commit();
                }
                if (template != null)
                    File.WriteAllBytes(Path.Combine(stage, SelectionFile), SelectionBytes(template));
                var credits = parts.Select(p => new ProjectSource(p.Item.Id, p.Item.Unit.Target, p.Source));
                File.WriteAllBytes(Path.Combine(stage, "ked-sources.json"), SourceBytes(credits));
                if (KedProject.Read(stage).Project?.Stories.SingleOrDefault()?.Manuscript == null)
                    throw new InvalidDataException("원고를 열 수 없습니다.");
                Directory.Move(stage, dest);
            }
            finally { if (Directory.Exists(scratch)) Directory.Delete(scratch, true); }
            return KedProject.Read(dest);
        }
        catch (Exception e) when (ContentError(e)) { return new(null, e.Message); }
    }
}
