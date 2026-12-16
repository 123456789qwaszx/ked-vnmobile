using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Nodes;
using St.Authoring.Composing;

namespace St.Authoring.Reading;

/// <summary>도감의 한 칸 — 이름과 그 이름이 가리키는 파일.</summary>
/// <param name="Key">칸에 적을 글(대본에 적는 그대로).</param>
/// <param name="File">그 이름이 가리키는 파일의 절대 경로 — 그림이면 PNG, 소리면 WAV. 프로젝트에 없으면 null("파일 없음").</param>
/// <param name="Note">곁에 적을 짧은 글 — 표정의 이름 · "표정 12"(옷) · 소리의 길이. 없으면 null.</param>
/// <param name="Width">그림의 너비(px) — PNG의 머리에서 읽었다. 그림이 아니거나 읽지 못했으면 0.</param>
/// <param name="Height">그림의 높이(px).</param>
public sealed record BookItem(string Key, string? File, string? Note = null, int Width = 0, int Height = 0)
{
    /// <summary>프로젝트에 그 파일이 없다 — 대본에만 쓰였다.</summary>
    public bool Missing => File is null;
}

/// <summary>도감의 칸이 무엇을 보이는가 — 화면이 칸의 꼴을 고른다.</summary>
public enum BookShape
{
    /// <summary>넓은 그림 — 배경 · 컷인 판 · 팝업.</summary>
    Wide,

    /// <summary>초상 전체 — 인물 · 옷.</summary>
    Portrait,

    /// <summary>초상의 얼굴 쪽 — 표정.</summary>
    Face,

    /// <summary>이모지의 그림.</summary>
    Emoji,

    /// <summary>소리 — 그림이 없고 길이만.</summary>
    Sound,
}

/// <summary>
/// <b>도감</b>(docs/PLAN.md §2.15 — N1) — 프로젝트의 <c>assets/</c>를 훑어, 이름을 고르는 칸의 이름이 무엇을 가리키는지 안다.
/// 이름 칸의 후보(<see cref="ValueCandidates"/>)를 그림 · 소리와 맞대 보인다. 읽기만 한다 — 고른 값을 넣는 길은 지금의 딱지 누르기 그대로다.
///
/// <b>이름 → 파일의 규칙은 플레이어와 같다</b>(정본은 런타임 — ked-story-assets docs/PLAN.md §9.1):
///   그림은 종류 폴더 아래의 경로(확장자 없음 · 하위 폴더도 이름의 일부 · PNG만 · 대소문자를 가리지 않는다) ·
///   초상은 <c>portraits/&lt;인물&gt;/&lt;옷&gt;/&lt;번호&gt;.png</c>(인물 · 옷은 대소문자를 가리지 않는다 · 번호는 한두 자리 숫자를 두 자리로 — 런타임 <c>PortraitResolver.NormalizeEmotionCode</c>) ·
///   이모지는 이름(<c>game/emojis.json</c>의 <c>emojis[].name</c> — 대소문자를 가린다)의 첫 리그의 그림(<c>rigs[].sprite</c> → <c>assets/emojis/&lt;그림&gt;.png</c>) ·
///   소리는 <c>assets/</c>에서 본 경로(<c>audio/&lt;이름&gt;</c> — WAV만).
/// 프로젝트 밖의 대본이면 비어 있다(<see cref="InProject"/>가 거짓) — 칸은 지금처럼 이름 딱지만 보인다. 읽지 못한 폴더 · 파일은 건너뛴다.
/// 파일의 그림은 읽지 않는다 — 크기는 PNG의 머리만, 길이는 WAV의 머리만 본다. 그림을 푸는 것은 화면의 일이다.
/// </summary>
public sealed class ProjectBook
{
    /// <summary>이모지의 움직임 파일 — 프로젝트의 뿌리에서 본 자리.</summary>
    public static readonly string EmojiFile = Path.Combine("game", "emojis.json");

    /// <summary>이모지의 그림이 든 곳 — <c>assets/</c> 아래.</summary>
    public const string EmojisFolderName = "emojis";

    /// <summary>인물 파일 — 표정의 이름(<c>expressions</c> — Story Assets가 쓰는, 툴만 쓰는 칸)을 읽는다.</summary>
    public const string CharacterFileName = "character.json";

    /// <summary>옷을 적지 않으면 서는 옷 · 표정을 적지 않으면 서는 표정 — 명세 표의 생략값.</summary>
    public const string DefaultOutfit = "a";

    private const string DefaultFace = "01";

    // 명세 표의 목록(catalog) → assets/ 아래의 종류 폴더. ProjectPictures와 같은 표다.
    private static readonly (string Catalog, string Folder)[] PictureFolders =
    [
        ("background", "backgrounds"),
        ("cutin_panel", "cutin-panels"),
        ("popup", "popups"),
    ];

    private const string CharacterCatalog = "character";
    private const string EmojiCatalog = "emoji";
    private static readonly string[] SoundCatalogs = ["bgm", "sfx", "voice"];

    private readonly Dictionary<string, Dictionary<string, BookItem>> _pictures = new(StringComparer.Ordinal);
    private readonly Dictionary<string, BookItem> _sounds = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Person> _people = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, BookItem> _emojis = new(StringComparer.Ordinal);
    private readonly List<string> _emojiNames = [];

    private ProjectBook(string? project) => Project = project;

    /// <summary>프로젝트 밖 — 아무것도 모른다.</summary>
    public static ProjectBook Empty { get; } = new(null);

    /// <summary>그 대본이 든 프로젝트의 뿌리. 프로젝트 밖이면 null.</summary>
    public string? Project { get; }

    /// <summary>프로젝트 안의 대본이다 — 그림 칸을 보인다.</summary>
    public bool InProject => Project is not null;

    /// <summary>훑은 재료 폴더의 표지 — 자리와 고친 시각에서 셈한다(<see cref="StampOf"/>). 폴더가 바뀌었는지 견줄 때 쓴다.</summary>
    public long Stamp { get; private set; }

    /// <summary>그 대본이 든 프로젝트를 훑는다. 프로젝트 밖이면 <see cref="Empty"/>.</summary>
    public static ProjectBook For(string scriptPath)
    {
        ArgumentNullException.ThrowIfNull(scriptPath);

        if (Path.GetDirectoryName(Path.GetFullPath(scriptPath)) is not { Length: > 0 } folder || ProjectFolder.Find(folder) is not { } project)
        {
            return Empty;
        }

        ProjectBook book = new(project);
        book.Scan();
        return book;
    }

    /// <summary>
    /// 이름 칸의 후보에 더할 프로젝트의 이름 — 목록(catalog)마다, 이름 차례(<see cref="ValueCandidates.Collect"/>의 둘째 인자).
    /// 그림 · 인물 · 소리 · 이모지. 표정 · 옷은 인물마다 달라 넣지 않는다(<see cref="Faces"/> · <see cref="Outfits"/>).
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> Names()
    {
        Dictionary<string, IReadOnlyList<string>> names = new(StringComparer.Ordinal);

        foreach ((string catalog, Dictionary<string, BookItem> items) in _pictures)
        {
            if (items.Count > 0)
            {
                names[catalog] = [.. items.Values.Select(i => i.Key).Order(StringComparer.Ordinal)];
            }
        }

        if (_people.Count > 0)
        {
            names[CharacterCatalog] = [.. _people.Values.Select(p => p.Name).Order(StringComparer.Ordinal)];
        }

        if (_sounds.Count > 0)
        {
            List<string> keys = [.. _sounds.Values.Select(s => s.Key).Order(StringComparer.Ordinal)];

            foreach (string catalog in SoundCatalogs)
            {
                names[catalog] = keys;
            }
        }

        if (_emojiNames.Count > 0)
        {
            names[EmojiCatalog] = [.. _emojiNames];
        }

        return names;
    }

    /// <summary>그 목록의 칸이 도감으로 서는 꼴. 도감이 모르는 목록이거나 프로젝트 밖이면 null — 그 칸은 이름 딱지만이다.</summary>
    public BookShape? ShapeOf(string? catalog)
    {
        if (!InProject || catalog is null)
        {
            return null;
        }

        return catalog switch
        {
            "background" or "cutin_panel" or "popup" => BookShape.Wide,
            CharacterCatalog => BookShape.Portrait,
            EmojiCatalog => BookShape.Emoji,
            "bgm" or "sfx" or "voice" => BookShape.Sound,
            _ => null,
        };
    }

    /// <summary>
    /// 후보(대본에 쓰인 값 + 프로젝트의 이름)를 도감의 칸으로 — 차례는 후보 그대로. 파일이 없는 이름은 <see cref="BookItem.Missing"/>.
    /// 도감이 모르는 목록이거나 프로젝트 밖이면 빈 목록.
    /// </summary>
    public IReadOnlyList<BookItem> Items(string? catalog, IEnumerable<string> candidates)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        return ShapeOf(catalog) is null ? [] : [.. candidates.Select(c => Find(catalog!, c) ?? new BookItem(c, null))];
    }

    /// <summary>그 목록의 그 이름이 가리키는 것. 없으면 null. 표정 · 옷은 <see cref="Faces"/> · <see cref="Outfits"/>로 묻는다.</summary>
    public BookItem? Find(string catalog, string name)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(name);

        string key = name.Trim();

        if (_pictures.TryGetValue(catalog, out Dictionary<string, BookItem>? pictures))
        {
            return pictures.TryGetValue(NormalizeKey(key), out BookItem? picture) ? picture with { Key = key } : null;
        }

        return catalog switch
        {
            CharacterCatalog when _people.TryGetValue(key, out Person? person) && person.Cover() is { } cover
                => cover with { Key = key, Note = null },
            EmojiCatalog when _emojis.TryGetValue(key, out BookItem? emoji) => emoji,
            "bgm" or "sfx" or "voice" when _sounds.TryGetValue(NormalizeKey(key), out BookItem? sound) => sound with { Key = key },
            _ => null,
        };
    }

    /// <summary>
    /// 그 인물의 옷 — 이름 차례. 칸의 글은 옷 폴더의 이름, 그림은 그 옷의 첫 표정, 곁의 글은 "표정 12".
    /// 그 인물을 모르면 null — 칸은 대본에 쓰인 값의 이름 딱지로 남는다.
    /// <paramref name="current"/>(칸에 적힌 옷)이 그 인물에 없으면 끝에 "파일 없음"으로 선다.
    /// </summary>
    public IReadOnlyList<BookItem>? Outfits(string? character, string? current = null)
    {
        if (string.IsNullOrWhiteSpace(character) || !_people.TryGetValue(character.Trim(), out Person? person))
        {
            return null;
        }

        List<BookItem> items = [.. person.Outfits.Select(o => o.Faces[0] with { Key = o.Name, Note = $"표정 {o.Faces.Count}" })];

        if (current?.Trim() is { Length: > 0 } written && !items.Any(i => string.Equals(i.Key, written, StringComparison.OrdinalIgnoreCase)))
        {
            items.Add(new BookItem(written, null));
        }

        return items;
    }

    /// <summary>
    /// 그 인물 · 옷의 표정 — 번호 차례(두 자리). 곁의 글은 표정의 이름(인물 파일의 <c>expressions</c>). 옷을 비우면 <c>a</c>다.
    /// 그 인물 · 옷을 모르면 null — 칸은 대본에 쓰인 번호의 이름 딱지로 남는다.
    /// <paramref name="current"/>(칸에 적힌 번호)가 그 옷에 없으면 끝에 "파일 없음"으로 선다.
    /// </summary>
    public IReadOnlyList<BookItem>? Faces(string? character, string? outfit, string? current = null)
    {
        if (string.IsNullOrWhiteSpace(character) || !_people.TryGetValue(character.Trim(), out Person? person)
            || person.Outfit(string.IsNullOrWhiteSpace(outfit) ? DefaultOutfit : outfit.Trim()) is not { } found)
        {
            return null;
        }

        List<BookItem> items = [.. found.Faces];

        if (current?.Trim() is { Length: > 0 } written && !items.Any(i => i.Key == (NormalizeFace(written) ?? written)))
        {
            items.Add(new BookItem(written, null));
        }

        return items;
    }

    /// <summary>표정 번호를 그림의 이름과 같게 — 한두 자리 숫자를 두 자리로("1" → "01"). 번호로 읽히지 않으면 null(플레이어도 찾지 못한다).</summary>
    public static string? NormalizeFace(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        string trimmed = name.Trim();

        return trimmed.Length switch
        {
            2 when char.IsAsciiDigit(trimmed[0]) && char.IsAsciiDigit(trimmed[1]) => trimmed,
            1 when char.IsAsciiDigit(trimmed[0]) => "0" + trimmed,
            _ => null,
        };
    }

    // ── 훑기 ────────────────────────────────────────────────────────────────

    private sealed record OutfitPage(string Name, List<BookItem> Faces);

    private sealed record Person(string Name, List<OutfitPage> Outfits)
    {
        public OutfitPage? Outfit(string name) => Outfits.FirstOrDefault(o => string.Equals(o.Name, name, StringComparison.OrdinalIgnoreCase));

        // 인물의 얼굴 그림 — 옷 a의 표정 01, 없으면 첫 옷 · 첫 표정(플레이어의 세워 보기와 같다).
        public BookItem? Cover()
        {
            OutfitPage? outfit = Outfit(DefaultOutfit) ?? Outfits.FirstOrDefault();
            return outfit?.Faces.FirstOrDefault(f => f.Key == DefaultFace) ?? outfit?.Faces.FirstOrDefault();
        }
    }

    private void Scan()
    {
        string assets = Path.Combine(Project!, ProjectPictures.AssetsFolderName);

        foreach ((string catalog, string kind) in PictureFolders)
        {
            Dictionary<string, BookItem> items = new(StringComparer.OrdinalIgnoreCase);

            foreach ((string key, string file) in Files(Path.Combine(assets, kind), ProjectPictures.PictureExtension))
            {
                items.TryAdd(key, Picture(key, file));
            }

            _pictures[catalog] = items;
        }

        ScanPeople(Path.Combine(assets, ProjectPictures.PortraitsFolderName));

        foreach ((string key, string file) in Files(Path.Combine(assets, ProjectPictures.AudioFolderName), ProjectPictures.SoundExtension))
        {
            string name = ProjectPictures.AudioFolderName + "/" + key;
            _sounds.TryAdd(name, new BookItem(name, file, WavLength.Text(file)));
        }

        ScanEmojis(assets);
        Stamp = StampOf(Project!);
    }

    /// <summary>
    /// 프로젝트의 재료 폴더의 표지 — <c>assets/</c> 아래의 모든 파일과 이모지의 움직임 파일의 자리와 고친 시각. 파일을 열지 않는다(훑기보다 가볍다).
    /// 쥐고 있는 도감의 <see cref="Stamp"/>와 다르면 폴더가 바뀐 것이다 — 다시 훑는다.
    /// </summary>
    public static long StampOf(string project)
    {
        ArgumentNullException.ThrowIfNull(project);

        HashCode stamp = new();
        string assets = Path.Combine(project, ProjectPictures.AssetsFolderName);

        try
        {
            if (Directory.Exists(assets))
            {
                foreach (string file in Directory.EnumerateFiles(assets, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
                {
                    stamp.Add(file);
                    stamp.Add(File.GetLastWriteTimeUtc(file));
                }
            }

            string emojis = Path.Combine(project, EmojiFile);
            stamp.Add(File.Exists(emojis) ? File.GetLastWriteTimeUtc(emojis) : default);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // 읽지 못한 폴더 — 다음에 다시 본다.
        }

        return stamp.ToHashCode();
    }

    private void ScanPeople(string portraits)
    {
        foreach (string folder in Folders(portraits))
        {
            string character = Path.GetFileName(folder);
            Dictionary<string, OutfitPage> outfits = new(StringComparer.OrdinalIgnoreCase);
            IReadOnlyDictionary<string, string> names = ExpressionNames(Path.Combine(folder, CharacterFileName));

            foreach ((string key, string file) in Files(folder, ProjectPictures.PictureExtension))
            {
                // <옷>/<번호> — 인물 폴더에서 본 자리가 꼭 두 마디여야 플레이어가 찾는다.
                string[] parts = key.Split('/');

                if (parts.Length != 2 || NormalizeFace(parts[1]) is not { } code)
                {
                    continue;
                }

                if (!outfits.TryGetValue(parts[0], out OutfitPage? outfit))
                {
                    outfits.Add(parts[0], outfit = new OutfitPage(parts[0], []));
                }

                if (outfit.Faces.All(f => f.Key != code))
                {
                    outfit.Faces.Add(Picture(code, file) with { Note = names.GetValueOrDefault(code) });
                }
            }

            foreach (OutfitPage outfit in outfits.Values)
            {
                outfit.Faces.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
            }

            _people.TryAdd(character, new Person(character, [.. outfits.Values.OrderBy(o => o.Name, StringComparer.Ordinal)]));
        }
    }

    // 이모지의 이름(대소문자를 가린다)과 첫 리그의 그림. 파일이 없거나 깨졌으면 아무것도 모른다 — 점검은 Story Assets의 일이다.
    private void ScanEmojis(string assets)
    {
        string file = Path.Combine(Project!, EmojiFile);

        if (!File.Exists(file))
        {
            return;
        }

        Dictionary<string, BookItem> pictures = new(StringComparer.OrdinalIgnoreCase);

        foreach ((string key, string png) in Files(Path.Combine(assets, EmojisFolderName), ProjectPictures.PictureExtension))
        {
            pictures.TryAdd(key, Picture(key, png));
        }

        try
        {
            if (JsonNode.Parse(File.ReadAllText(file)) is not JsonObject root || root["emojis"] is not JsonArray emojis)
            {
                return;
            }

            foreach (JsonObject definition in emojis.OfType<JsonObject>())
            {
                if (definition["name"] is not JsonValue nameValue || !nameValue.TryGetValue(out string? name) || string.IsNullOrEmpty(name) || _emojis.ContainsKey(name))
                {
                    continue;
                }

                string? sprite = (definition["rigs"] as JsonArray)?.OfType<JsonObject>()
                    .Select(r => r["sprite"] is JsonValue v && v.TryGetValue(out string? s) ? s : null)
                    .FirstOrDefault(s => !string.IsNullOrWhiteSpace(s));

                _emojiNames.Add(name);
                _emojis[name] = sprite is not null && pictures.TryGetValue(NormalizeKey(sprite), out BookItem? picture)
                    ? picture with { Key = name, Note = null }
                    : new BookItem(name, null);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            // 읽지 못한 움직임 파일 — 이모지 칸은 이름 딱지만 선다.
        }
    }

    private static IReadOnlyDictionary<string, string> ExpressionNames(string file)
    {
        Dictionary<string, string> names = new(StringComparer.Ordinal);

        try
        {
            if (!File.Exists(file))
            {
                return names;
            }

            if (JsonNode.Parse(File.ReadAllText(file)) is JsonObject root && root["expressions"] is JsonObject expressions)
            {
                foreach ((string key, JsonNode? node) in expressions)
                {
                    if (NormalizeFace(key) is { } code && node is JsonValue value && value.TryGetValue(out string? name) && name.Trim() is { Length: > 0 } trimmed)
                    {
                        names[code] = trimmed;
                    }
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            // 표정의 이름은 툴만 쓰는 곁의 칸이다 — 읽지 못하면 번호만 보인다.
        }

        return names;
    }

    private static BookItem Picture(string key, string file)
        => PngSize.TryRead(file, out int width, out int height) ? new BookItem(key, file, null, width, height) : new BookItem(key, file);

    // 하위 폴더를 이름에 넣고 '\'를 '/'로 — 대소문자는 사전이 가린다.
    private static string NormalizeKey(string key) => key.Trim().Replace('\\', '/');

    // 그 폴더(하위 폴더까지)의 그 확장자 파일 — 폴더에서 본 경로(확장자 없음 · '/'), 이름 차례.
    private static List<(string Key, string File)> Files(string folder, string extension)
    {
        if (!Directory.Exists(folder))
        {
            return [];
        }

        try
        {
            return Directory.EnumerateFiles(folder, "*" + extension, SearchOption.AllDirectories)
                .Where(f => f.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
                .Select(f => (Path.GetRelativePath(folder, f)[..^extension.Length].Replace('\\', '/'), f))
                .OrderBy(k => k.Item1, StringComparer.Ordinal)
                .ToList();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static List<string> Folders(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return [];
        }

        try
        {
            return [.. Directory.EnumerateDirectories(folder).Order(StringComparer.Ordinal)];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}

/// <summary>PNG의 크기 — 머리(IHDR)만 읽는다.</summary>
public static class PngSize
{
    private static ReadOnlySpan<byte> Signature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>PNG면 그 너비 · 높이. 아니거나 읽지 못하면 false — 던지지 않는다.</summary>
    public static bool TryRead(string file, out int width, out int height)
    {
        width = height = 0;

        try
        {
            using FileStream stream = File.OpenRead(file);
            Span<byte> head = stackalloc byte[24];

            if (stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false) < head.Length
                || !head[..8].SequenceEqual(Signature) || !head.Slice(12, 4).SequenceEqual("IHDR"u8))
            {
                return false;
            }

            width = BinaryPrimitives.ReadInt32BigEndian(head.Slice(16, 4));
            height = BinaryPrimitives.ReadInt32BigEndian(head.Slice(20, 4));
            return width > 0 && height > 0;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}

/// <summary>WAV의 길이 — 머리(fmt · data 덩어리의 길이)만 읽는다. 소리를 풀지 않는다. 받는 형식의 점검은 Story Assets의 일이다.</summary>
public static class WavLength
{
    /// <summary>길이(초). WAV로 읽히지 않으면 null.</summary>
    public static double? Seconds(string file)
    {
        try
        {
            using FileStream stream = File.OpenRead(file);
            using BinaryReader read = new(stream);

            if (stream.Length < 12 || read.ReadUInt32() != 0x46464952 /* RIFF */)
            {
                return null;
            }

            read.ReadUInt32();

            if (read.ReadUInt32() != 0x45564157 /* WAVE */)
            {
                return null;
            }

            int byteRate = 0;

            while (stream.Position + 8 <= stream.Length)
            {
                uint id = read.ReadUInt32();
                uint size = read.ReadUInt32();
                long next = stream.Position + size + (size & 1);

                if (id == 0x20746D66 /* "fmt " */ && size >= 16)
                {
                    read.ReadUInt16();
                    read.ReadUInt16();
                    read.ReadInt32();
                    byteRate = read.ReadInt32();
                }
                else if (id == 0x61746164 /* data */)
                {
                    // 소리 덩어리의 길이가 파일보다 길게 적혀 있으면 있는 만큼만 센다.
                    long length = Math.Min(size, stream.Length - stream.Position);
                    return byteRate > 0 ? length / (double)byteRate : null;
                }

                stream.Position = next;
            }

            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>화면의 길이 — "0.4s" · "62.0s". 읽지 못하면 null.</summary>
    public static string? Text(string file)
        => Seconds(file) is { } seconds ? seconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "s" : null;
}
