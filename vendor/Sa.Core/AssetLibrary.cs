using System.Text.Json;
using System.Text.Json.Nodes;

namespace Sa.Core;

/// <summary>그림 하나 — 배경 · 컷인 판 · 팝업 · 이모지.</summary>
/// <param name="Key">대본이 부르는 이름 — 종류의 폴더 아래 경로(확장자 없음 · <c>/</c>로 잇는다 · 소문자).</param>
public sealed record Picture(string Key, string File, int Width, int Height);

/// <summary>소리 하나 — 배경 음악 · 효과음 · 목소리. 폴더는 셋을 가르지 않는다(대본이 어느 커맨드로 부르는지가 가른다).</summary>
/// <param name="Key">대본이 부르는 이름 — <c>assets/</c>에서 본 경로(<c>audio/&lt;이름&gt;</c> · 확장자 없음 · <c>/</c>로 잇는다 · 소문자).</param>
public sealed record Sound(string Key, string File, WavInfo Info);

/// <summary>표정 하나 — <c>&lt;표정 번호&gt;.png</c>.</summary>
/// <param name="Code">두 자리 번호("02") — <c>2.png</c>도 "02"다.</param>
public sealed record Expression(string Code, string File, int Width, int Height);

/// <summary>옷 하나 — 인물 폴더 아래의 폴더. 표정은 번호 순.</summary>
public sealed record Outfit(string Key, IReadOnlyList<Expression> Expressions);

/// <summary>인물 하나 — <c>assets/portraits/&lt;인물&gt;/</c>. 이름은 폴더 이름(소문자), 옷은 이름 순.</summary>
public sealed record Character(string Key, string Folder, IReadOnlyList<Outfit> Outfits, CharacterFileRead File)
{
    public int ExpressionCount => Outfits.Sum(outfit => outfit.Expressions.Count);
}

/// <summary>재료의 폴더에서 플레이어가 읽지 않는 파일의 종류.</summary>
public enum StrayKind
{
    /// <summary>그림인데 PNG가 아니다(jpg 등).</summary>
    NotPng,

    /// <summary>확장자는 PNG인데 PNG로 읽히지 않는다.</summary>
    BrokenPng,

    /// <summary>초상 폴더의 PNG인데 <c>&lt;인물&gt;/&lt;옷&gt;/</c> 바로 아래가 아니다.</summary>
    OutsidePortraitLayout,

    /// <summary>제자리에 있는 초상인데 파일의 이름이 표정 번호가 아니다.</summary>
    BadExpressionName,

    /// <summary>소리인데 WAV가 아니다(ogg · mp3 등).</summary>
    NotWav,

    /// <summary>확장자는 WAV인데 플레이어가 읽지 못한다 — 받지 않는 형식(압축된 WAV 등)이거나 깨졌다. 까닭은 <see cref="Stray.Reason"/>.</summary>
    UnreadableWav,
}

/// <summary>플레이어가 읽지 않는 파일 하나.</summary>
/// <param name="Reason">읽지 못한 까닭 — 아는 것만(WAV의 머리에서 본 것).</param>
public sealed record Stray(StrayKind Kind, string File, string? Reason = null);

/// <summary>이모지의 움직임(<c>game/emojis.json</c>)이 부르는 그림의 이름들.</summary>
/// <param name="Exists">파일이 있다.</param>
/// <param name="SpriteKeys">
/// 쓰는 그림의 이름 — 리그의 기본 그림(<c>rigs[].sprite</c>)과 클립이 바꿔 끼우는 그림(<c>sprite</c> 채널의 키 <c>s</c>) 모두.
/// 소문자 · 겹치지 않게 · 이름 순. 꼴의 정본은 런타임 docs/emoji-format.md다.
/// </param>
/// <param name="Problem">읽지 못한 까닭. 읽었거나 파일이 없으면 <c>null</c>.</param>
/// <param name="Names">이모지의 이름(<c>emojis[].name</c>) — 대본이 <c>emoji</c>로 부르는 이름. 적힌 그대로(플레이어는 대소문자를 가린다) · 이름 순.</param>
public sealed record EmojiMotions(bool Exists, IReadOnlyList<string> SpriteKeys, string? Problem, IReadOnlyList<string> Names)
{
    private static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> NoSprites = new Dictionary<string, IReadOnlyList<string>>();

    /// <summary>이모지의 이름마다 쓰는 그림의 이름(소문자 · 이름 순) — 그림을 뺄 때 어느 이모지가 그 그림을 쓰는지 본다(N2).</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> SpritesByName { get; init; } = NoSprites;

    /// <summary>그 그림(소문자 키)을 쓰는 이모지의 이름 — 적힌 그대로 · 이름 순.</summary>
    public IReadOnlyList<string> NamesUsing(string spriteKey)
        => SpritesByName.Where(pair => pair.Value.Contains(spriteKey)).Select(pair => pair.Key).Order(StringComparer.Ordinal).ToList();
}

/// <summary>
/// <b>프로젝트의 재료를 훑은 모습</b> — 화면은 이것을 그리고, 점검(<see cref="AssetChecks"/>)은 이것을 본다.
///
/// 폴더가 진실이다 — 따로 적어 두는 목록이 없다. <see cref="Read"/>를 다시 부르면 지금의 폴더가 나온다.
/// 읽기만 한다. 아무것도 고치지 않는다.
///
/// 무엇을 그림으로 치는지는 플레이어(런타임 <c>ProjectPictures</c> · <c>PortraitResolver</c>)와 같아야 한다:
///   · PNG만 읽는다. 이름은 대소문자를 가리지 않는다. 종류의 폴더 아래 하위 폴더는 이름의 일부다.
///   · 초상은 <c>portraits/&lt;인물&gt;/&lt;옷&gt;/&lt;표정 번호&gt;.png</c>만이다. 번호는 한두 자리 숫자다.
/// </summary>
/// <param name="HasAssetsFolder"><c>assets/</c>가 있다. 없으면 재료가 하나도 없는 프로젝트다(옛 0.1의 프로젝트이거나 새 프로젝트).</param>
/// <param name="Problems">폴더를 읽다가 막힌 곳(권한 · 입출력) — 화면이 알림 줄에 적는다.</param>
public sealed record AssetLibrary(
    string Project,
    string Name,
    bool HasAssetsFolder,
    IReadOnlyList<Character> Characters,
    IReadOnlyList<Picture> Backgrounds,
    IReadOnlyList<Picture> CutInPanels,
    IReadOnlyList<Picture> Popups,
    IReadOnlyList<Picture> Emojis,
    IReadOnlyList<Sound> Sounds,
    EmojiMotions EmojiMotions,
    IReadOnlyList<Stray> Strays,
    IReadOnlyList<string> Problems)
{
    // PNG는 아니지만 그림으로 넣었을 법한 것 — "PNG만 읽는다"고 알린다. 그 밖의 파일(글 · 메모)은 조용히 넘어간다.
    private static readonly HashSet<string> OtherPictureExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".webp", ".bmp", ".gif", ".tga", ".tif", ".tiff", ".psd",
    };

    // WAV는 아니지만 소리로 넣었을 법한 것 — "WAV만 읽는다"고 알린다. 그 밖의 파일은 조용히 넘어간다.
    private static readonly HashSet<string> OtherSoundExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".ogg", ".mp3", ".flac", ".m4a", ".aac", ".wma", ".aif", ".aiff", ".opus",
    };

    public int PictureCount => Backgrounds.Count + CutInPanels.Count + Popups.Count + Emojis.Count;

    /// <summary>프로젝트 폴더(뿌리)의 재료를 훑는다. 던지지 않는다 — 막힌 곳은 <see cref="Problems"/>에 적는다.</summary>
    public static AssetLibrary Read(string project)
    {
        string assets = Path.Combine(project, AssetProject.AssetsFolder);
        List<Stray> strays = [];
        List<string> problems = [];

        return new AssetLibrary(
            project,
            AssetProject.ReadName(project),
            Directory.Exists(assets),
            ReadCharacters(Path.Combine(assets, AssetProject.PortraitsFolder), project, strays, problems),
            ReadPictures(Path.Combine(assets, AssetProject.BackgroundsFolder), project, strays, problems),
            ReadPictures(Path.Combine(assets, AssetProject.CutInPanelsFolder), project, strays, problems),
            ReadPictures(Path.Combine(assets, AssetProject.PopupsFolder), project, strays, problems),
            ReadPictures(Path.Combine(assets, AssetProject.EmojisFolder), project, strays, problems),
            ReadSounds(assets, project, strays, problems),
            ReadEmojiMotions(Path.Combine(project, AssetProject.GameFolder, AssetProject.EmojisFileName)),
            strays.OrderBy(stray => stray.File, StringComparer.Ordinal).ToList(),
            problems);
    }

    /// <summary>
    /// 재료의 표식 — 파일의 자리 · 크기 · 고친 시각을 이은 글. 같으면 바뀐 것이 없다.
    /// 화면이 창으로 돌아올 때 견주어, 달라졌을 때만 다시 훑는다(다시 훑으면 대본과도 다시 맞댄다).
    /// 보는 것은 <c>assets/</c> 전부 · <c>game/emojis.json</c> · 플레이어가 트는 대본(<c>game/story/</c> 아래의 <c>*.yarn</c>) — 대본이 바뀌어도 다시 맞댄다.
    /// </summary>
    public static string StampOf(string project)
    {
        System.Text.StringBuilder stamp = new();

        foreach ((string root, string pattern) in new[]
                 {
                     (Path.Combine(project, AssetProject.AssetsFolder), "*"),
                     (Path.Combine(project, AssetProject.GameFolder, AssetProject.EmojisFileName), "*"),
                     (Path.Combine(project, AssetProject.GameFolder, AssetProject.GameStoryFolder), "*" + AssetProject.ScriptExtension),
                 })
        {
            try
            {
                List<string> files = [];

                if (File.Exists(root))
                {
                    files.Add(root);
                }
                else if (Directory.Exists(root))
                {
                    files.AddRange(Directory.EnumerateFiles(root, pattern, SearchOption.AllDirectories));
                }

                foreach (string file in files.OrderBy(file => file, StringComparer.Ordinal))
                {
                    FileInfo info = new(file);
                    stamp.Append(file).Append('|').Append(info.Length).Append('|').Append(info.LastWriteTimeUtc.Ticks).Append('\n');
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // 그 사이에 지워졌거나 막혔다 — 표식이 달라지니 다음에 다시 훑는다.
                stamp.Append(root).Append("|?\n");
            }
        }

        return stamp.ToString();
    }

    // 다른 파일의 외부 변경은 다음 활성화 시 감지하도록 인물 파일의 표식만 바꾼다.
    public static string AfterWrite(string stamp, string file)
    {
        string prefix = file + "|";
        int start = stamp.IndexOf(prefix, StringComparison.Ordinal);
        if (start < 0) return stamp; // 새 파일은 다음 활성화 시 전체 목록에 반영한다.
        int end = stamp.IndexOf('\n', start);
        if (end < 0) return stamp;
        try
        {
            FileInfo info = new(file);
            string line = info.Exists ? $"{prefix}{info.Length}|{info.LastWriteTimeUtc.Ticks}\n" : "";
            return stamp[..start] + line + stamp[(end + 1)..];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return stamp; }
    }

    /// <summary>표정 번호를 두 자리로 — "2" → "02", "02" → "02". 그 밖은 빈 글(표정 번호가 아니다). 런타임 <c>PortraitResolver.NormalizeEmotionCode</c>와 같다.</summary>
    public static string NormalizeExpressionCode(string name)
    {
        string trimmed = name.Trim();

        return trimmed.Length switch
        {
            2 when char.IsAsciiDigit(trimmed[0]) && char.IsAsciiDigit(trimmed[1]) => trimmed,
            1 when char.IsAsciiDigit(trimmed[0]) => "0" + trimmed,
            _ => string.Empty,
        };
    }

    private static List<Picture> ReadPictures(string folder, string project, List<Stray> strays, List<string> problems)
    {
        List<Picture> pictures = [];

        foreach (string file in FilesUnder(folder, project, problems))
        {
            if (!IsPicture(file, strays))
            {
                continue;
            }

            if (!PngHeader.TryReadSize(file, out int width, out int height))
            {
                strays.Add(new Stray(StrayKind.BrokenPng, file));
                continue;
            }

            pictures.Add(new Picture(KeyOf(folder, file), file, width, height));
        }

        return pictures.OrderBy(picture => picture.Key, StringComparer.Ordinal).ToList();
    }

    // assets/audio/ 아래(하위 폴더까지)의 WAV — 키는 assets/에서 본 경로(audio/<이름>). 런타임 ProjectSounds와 같다.
    private static List<Sound> ReadSounds(string assets, string project, List<Stray> strays, List<string> problems)
    {
        List<Sound> sounds = [];

        foreach (string file in FilesUnder(Path.Combine(assets, AssetProject.AudioFolder), project, problems))
        {
            string extension = Path.GetExtension(file);

            if (!extension.Equals(AssetProject.SoundExtension, StringComparison.OrdinalIgnoreCase))
            {
                if (OtherSoundExtensions.Contains(extension))
                {
                    strays.Add(new Stray(StrayKind.NotWav, file));
                }

                continue;
            }

            if (!WavHeader.TryRead(file, out WavInfo? info, out string? problem))
            {
                strays.Add(new Stray(StrayKind.UnreadableWav, file, problem));
                continue;
            }

            sounds.Add(new Sound(KeyOf(assets, file), file, info!));
        }

        return sounds.OrderBy(sound => sound.Key, StringComparer.Ordinal).ToList();
    }

    private static List<Character> ReadCharacters(string portraits, string project, List<Stray> strays, List<string> problems)
    {
        List<Character> characters = [];

        if (!Directory.Exists(portraits))
        {
            return characters;
        }

        try
        {
            // 초상 폴더 바로 아래의 파일은 어느 인물의 것도 아니다.
            foreach (string file in Directory.EnumerateFiles(portraits))
            {
                if (IsPicture(file, strays))
                {
                    strays.Add(new Stray(StrayKind.OutsidePortraitLayout, file));
                }
            }

            foreach (string folder in Directory.EnumerateDirectories(portraits))
            {
                characters.Add(ReadCharacter(folder, project, strays, problems));
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            problems.Add($"{AssetProject.Relative(project, portraits)}를 읽지 못했다 — {exception.Message}");
        }

        return characters.OrderBy(character => character.Key, StringComparer.Ordinal).ToList();
    }

    private static Character ReadCharacter(string folder, string project, List<Stray> strays, List<string> problems)
    {
        Dictionary<string, List<Expression>> outfits = new(StringComparer.Ordinal);

        foreach (string file in FilesUnder(folder, project, problems))
        {
            if (!IsPicture(file, strays))
            {
                continue;
            }

            // <옷>/<표정 번호>.png — 인물 폴더에서 본 자리가 꼭 두 마디여야 한다.
            string[] parts = Path.GetRelativePath(folder, file).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            if (parts.Length != 2)
            {
                strays.Add(new Stray(StrayKind.OutsidePortraitLayout, file));
                continue;
            }

            string code = NormalizeExpressionCode(Path.GetFileNameWithoutExtension(parts[1]));

            if (code.Length == 0)
            {
                strays.Add(new Stray(StrayKind.BadExpressionName, file));
                continue;
            }

            if (!PngHeader.TryReadSize(file, out int width, out int height))
            {
                strays.Add(new Stray(StrayKind.BrokenPng, file));
                continue;
            }

            string outfit = parts[0].Trim().ToLowerInvariant();

            if (!outfits.TryGetValue(outfit, out List<Expression>? expressions))
            {
                outfits[outfit] = expressions = [];
            }

            expressions.Add(new Expression(code, file, width, height));
        }

        return new Character(
            Path.GetFileName(folder).Trim().ToLowerInvariant(),
            folder,
            outfits
                .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => new Outfit(pair.Key, pair.Value.OrderBy(expression => expression.Code, StringComparer.Ordinal).ToList()))
                .ToList(),
            CharacterFile.Read(Path.Combine(folder, AssetProject.CharacterFileName)));
    }

    private static EmojiMotions ReadEmojiMotions(string file)
    {
        try
        {
            if (!File.Exists(file))
            {
                return new EmojiMotions(false, [], null, []);
            }

            SortedSet<string> sprites = new(StringComparer.Ordinal);
            SortedSet<string> names = new(StringComparer.Ordinal);
            Dictionary<string, IReadOnlyList<string>> byName = new(StringComparer.Ordinal);

            if (JsonNode.Parse(File.ReadAllText(file)) is JsonObject root && root["emojis"] is JsonArray emojis)
            {
                foreach (JsonObject definition in emojis.OfType<JsonObject>())
                {
                    SortedSet<string> own = new(StringComparer.Ordinal);
                    string? named = null;

                    if (definition["name"] is JsonValue nameValue && nameValue.TryGetValue(out string? emojiName) && !string.IsNullOrEmpty(emojiName))
                    {
                        names.Add(emojiName);
                        named = emojiName;
                    }

                    // 리그의 기본 그림.
                    foreach (JsonObject rig in Objects(definition["rigs"]))
                    {
                        AddSprite(own, rig["sprite"]);
                    }

                    // 클립이 바꿔 끼우는 그림 — sprite 채널의 키마다 s. 이것을 빼면 바꿔 끼우는 그림을 "안 쓴다"고 잘못 말한다.
                    foreach (JsonObject clip in Objects(definition["clips"]))
                    {
                        foreach (JsonObject track in Objects(clip["tracks"]))
                        {
                            if (track["channel"] is JsonValue channel && channel.TryGetValue(out string? name) && name == "sprite")
                            {
                                foreach (JsonObject key in Objects(track["keys"]))
                                {
                                    AddSprite(own, key["s"]);
                                }
                            }
                        }
                    }

                    sprites.UnionWith(own);

                    if (named is not null)
                    {
                        byName.TryAdd(named, own.ToList());
                    }
                }
            }

            return new EmojiMotions(true, sprites.ToList(), null, names.ToList()) { SpritesByName = byName };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return new EmojiMotions(true, [], exception.Message, []);
        }
    }

    private static IEnumerable<JsonObject> Objects(JsonNode? node) => node is JsonArray array ? array.OfType<JsonObject>() : [];

    private static void AddSprite(SortedSet<string> sprites, JsonNode? node)
    {
        if (node is JsonValue value && value.TryGetValue(out string? sprite) && !string.IsNullOrWhiteSpace(sprite))
        {
            sprites.Add(sprite.Trim().Replace('\\', '/').ToLowerInvariant());
        }
    }

    // PNG면 참. 다른 그림 형식이면 "PNG가 아니다"로 적고 거짓. 그 밖의 파일은 조용히 거짓.
    private static bool IsPicture(string file, List<Stray> strays)
    {
        string extension = Path.GetExtension(file);

        if (extension.Equals(AssetProject.PictureExtension, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (OtherPictureExtensions.Contains(extension))
        {
            strays.Add(new Stray(StrayKind.NotPng, file));
        }

        return false;
    }

    private static string KeyOf(string folder, string file)
        => Path.ChangeExtension(Path.GetRelativePath(folder, file), null).Replace('\\', '/').ToLowerInvariant();

    private static List<string> FilesUnder(string folder, string project, List<string> problems)
    {
        try
        {
            return Directory.Exists(folder)
                ? Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).OrderBy(file => file, StringComparer.Ordinal).ToList()
                : [];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            problems.Add($"{AssetProject.Relative(project, folder)}를 읽지 못했다 — {exception.Message}");
            return [];
        }
    }
}
