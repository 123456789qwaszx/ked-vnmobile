using Kl.Core;

namespace Km.Ui.Work;

/// <summary>
/// 보관함과 새 작품 만들기의 화면을 모르는 쪽 (PLAN M6의 서버 없이 되는 반). 런처의 도메인(Kl.Core)을 그대로 부른다 —
/// 꾸러미(.kedpack)의 꼴과 검사는 PC의 런처와 같다. 그래서 PC의 런처가 낸 꾸러미 파일을 폰에 들일 수 있고, 폰에서 낸 것을 PC가 읽는다.
/// 둘러보고 담기와 등록하기는 서버가 있어야 한다. 여기 없다.
/// </summary>
public sealed class LibraryDesk
{
    static LauncherSession Launcher => PhoneLauncher.Session;

    /// <summary>보관함의 꾸러미들. 마켓에서 받은 것이면 출처(창작자 · 이용 조건)가 붙는다.</summary>
    public LibraryList<StudioPart> Parts() => Launcher.StudioContents();

    /// <summary>꾸러미 안의 그림 하나(PNG의 바이트). 없으면 null.</summary>
    public byte[]? Preview(LibraryItem item) => Launcher.PreviewPicture(item, fromMarket: false);

    public static bool IsStory(ContentUnit unit) => unit.Target.StartsWith("stories/", StringComparison.Ordinal);

    public static string SizeText(long bytes) => bytes >= 1024 * 1024 ? $"{bytes / (1024.0 * 1024.0):0.#}MB" : $"{Math.Max(1, bytes / 1024)}KB";

    // ── 프로젝트와 보관함 사이 ──
    /// <summary>그 프로젝트에서 보관함에 담을 수 있는 것 — 원고 · 인물 · 그림 · 소리.</summary>
    public LibraryList<ContentUnit> In(ProjectEntry project) => Launcher.ProjectContents(project.Folder);

    /// <summary>프로젝트의 것 하나를 꾸러미로 묶어 보관함에 담는다. 같은 내용이 이미 있으면 까닭을 돌려준다.</summary>
    public LibraryResult Store(ProjectEntry project, ContentUnit unit) => Launcher.StoreContent(project.Folder, unit);

    /// <summary>보관함의 것을 프로젝트에 꺼낸다. 같은 이름의 것이 있으면 덮지 않는다.</summary>
    public LibraryResult Apply(ProjectEntry project, LibraryItem item) => Launcher.ApplyContent(project.Folder, item);

    // ── 꾸러미 파일 ──
    /// <summary>꾸러미 파일을 검사해 보관함에 들인다.</summary>
    public LibraryResult Import(string path) => Launcher.ImportPackage(path);

    /// <summary>보관함에 있는 그 꾸러미의 파일. 밖으로 내보낼 때 이것을 옮겨 적는다.</summary>
    public static string PackagePath(LibraryItem item) => Path.Combine(PhoneLauncher.Paths.LibraryDirectory, item.FileName);

    // ── 서버에서 받은 것 ──
    /// <summary>
    /// 서버에서 내려받은 꾸러미를 보관함에 들인다. 등록 정보(창작자 · 이용 조건)가 출처로 붙는다.
    /// 런처의 도메인이 「마켓 폴더의 것을 담기」로 하던 일 그대로다 — 내려받은 것을 그 폴더의 꼴로 놓고 도메인에게 담게 한다.
    /// 도메인이 꾸러미를 열어 번호와 모든 파일의 지문을 맞춘다. 등록된 번호와 다르면 버린다(서버는 꾸러미를 열지 않는다).
    /// </summary>
    public LibraryResult Receive(string downloadedFile, string packageId, Listing listing)
    {
        if (packageId.Length != 64 || !packageId.All(char.IsAsciiHexDigitLower)) return new(null, "꾸러미의 번호가 꼴에 맞지 않는다.");
        var folder = Path.Combine(PhoneLauncher.Root, "market", packageId);
        try
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
            Directory.CreateDirectory(folder);
            File.Move(downloadedFile, Path.Combine(folder, "content.kedpack"));
            using (var stream = File.Create(Path.Combine(folder, "listing.json")))
            using (var json = new System.Text.Json.Utf8JsonWriter(stream))
            {
                json.WriteStartObject();
                json.WriteString("format", "ked-listing/1");
                json.WriteString("id", packageId);
                json.WriteStartObject("info");
                json.WriteString("title", listing.Title);
                json.WriteString("creator", listing.Creator);
                json.WriteString("terms", listing.Terms);
                json.WriteEndObject();
                json.WriteEndObject();
            }
            var offers = Launcher.MarketContents();
            if (offers.Items.FirstOrDefault(o => o.Item.Id == packageId) is not { } offer)
                return new(null, "받은 꾸러미가 등록된 것과 다르다. 버렸다. " + string.Join(" · ", offers.Problems.Where(p => p.StartsWith(packageId[..8], StringComparison.Ordinal))));
            return Launcher.Collect(offer);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new(null, e.Message);
        }
        finally
        {
            try { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    // ── 새 작품 ──
    /// <summary>
    /// 보관함에서 고른 원고 한 편과 재료로 새 프로젝트를 짓는다. 이름이 폴더 이름이 된다.
    /// 원고가 하나가 아니거나, 같은 이름의 재료를 둘 골랐거나, 같은 이름의 작품이 있으면 짓지 않고 까닭을 돌려준다.
    /// </summary>
    public (ProjectEntry? Project, string? Problem) Create(string name, IReadOnlyList<StudioPart> parts)
    {
        var read = Launcher.Assemble(Workspace.Root, (name ?? "").Trim(), parts);
        if (read.Project is not { } made) return (null, read.Problem ?? "만들지 못했다");
        return Workspace.Read(made.Folder) is { } entry ? (entry, null) : (null, "만들었는데 프로젝트로 읽히지 않는다");
    }
}
