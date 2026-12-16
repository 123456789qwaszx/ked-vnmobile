namespace Sa.Core;

/// <summary>점검에 걸린 것의 무게.</summary>
public enum Severity
{
    /// <summary>잘못 — 틀면 빠져 보인다.</summary>
    Wrong,

    /// <summary>살펴볼 것 — 틀어지지는 않는다.</summary>
    Look,
}

/// <summary>점검의 규칙 — docs/PLAN.md §5의 표와 짝이 맞는다. 규칙을 더하면 그 표에도 적는다. 같은 무게 안에서는 이 차례로 선다.</summary>
public enum CheckRule
{
    /// <summary>대본이 부르는데 없다(§5의 1) — 대본과 맞대야 안다.</summary>
    CalledButMissing,

    /// <summary>읽지 못하는 파일 — PNG가 아니다 · 깨졌다.</summary>
    UnreadableFile,

    /// <summary>플레이어가 읽지 못하는 소리 — WAV가 아니다 · 받지 않는 WAV다 · 깨졌다(§5의 9).</summary>
    UnreadableSound,

    /// <summary>규칙 밖의 자리나 이름 — 초상이 제자리에 없다 · 표정 파일의 이름이 번호가 아니다.</summary>
    OutOfLayout,

    /// <summary>깨진 인물 파일.</summary>
    BrokenCharacterFile,

    /// <summary>이모지의 움직임이 부르는데 그림이 없다.</summary>
    MissingEmojiPicture,

    /// <summary>한 옷 안에서 표정마다 그림 크기가 다르다.</summary>
    ExpressionSizeMismatch,

    /// <summary>값을 맞추지 않은 인물 — 인물 파일이 없다.</summary>
    UntunedCharacter,

    /// <summary>있는데 아무 대본도 부르지 않는다(§5의 7) — 대본과 맞대야 안다.</summary>
    NotCalled,

    /// <summary>이모지의 그림은 있는데 어느 움직임도 쓰지 않는다.</summary>
    UnusedEmojiPicture,
}

/// <summary>
/// 점검에 걸린 것 하나 — 화면의 한 줄이다. 글은 여기서 정한다(화면 없이 시험한다).
/// 다음에 갈 곳(docs/PLAN.md §4.2)도 여기서 정한다 — 화면은 있는 것만 단추로 세운다.
/// </summary>
/// <param name="What">무엇의 종류 — "배경" · "표정" · "인물" · "파일".</param>
/// <param name="Name">그것의 이름.</param>
/// <param name="Why">왜 걸렸는가 — 그리고 틀면 어떻게 되는가.</param>
/// <param name="Where">어디 — 프로젝트에서 본 자리나 견줄 값.</param>
public sealed record Finding(CheckRule Rule, Severity Severity, string What, string Name, string Why, string Where)
{
    /// <summary>「폴더에서 보기」 — 탐색기에서 열 자리(절대 경로). 없으면 단추가 없다.</summary>
    public FolderSpot? Folder { get; init; }

    /// <summary>「인물 화면에서 보기」 — 그 인물의 키. 없으면 단추가 없다.</summary>
    public string? Character { get; init; }

    /// <summary>「Story Tools에서 열기」 — 이야기의 이름(<c>stories/&lt;이야기&gt;</c>). 줄 ID는 <see cref="Line"/>으로 넘긴다.</summary>
    public string? Story { get; init; }

    /// <summary>그 이야기에서 찾을 줄의 ID — 알릴 때 쓴다(Story Tools는 줄을 받지 못한다).</summary>
    public string? Line { get; init; }

    /// <summary>누락된 표정의 의상 및 번호를 표시 문자열에서 다시 해석하지 않는다.</summary>
    public ScriptUse? MissingUse { get; init; }
}

/// <summary>탐색기에서 열 자리 — <paramref name="Select"/>면 그 파일(이나 폴더)을 고른 채 그 부모를, 아니면 그 폴더를 연다.</summary>
/// <param name="Path">절대 경로. 고르지 않고 열 폴더는 아직 없을 수 있다 — 여는 쪽이 있는 위 폴더를 연다.</param>
public sealed record FolderSpot(string Path, bool Select);

/// <summary>
/// <b>재료의 점검</b> — 훑은 모습(<see cref="AssetLibrary"/>)을 보고 걸린 것을 낸다. 읽기만 한다 — 아무것도 고치지 않는다.
///
/// <b>폴더만 보고 아는 규칙</b>(docs/PLAN.md §5의 2 ~ 6 · 4b · 8 · 9)과 <b>대본과 맞대야 아는 규칙</b>(1 · 7)이 있다.
/// 대본이 무엇을 부르는지는 Story Tools(<c>st</c>)에게 물은 결과(<see cref="ScriptMatch"/>)로 안다 — 이 툴이 yarn을 직접 읽지 않는다.
/// 맞대지 못했으면 1 · 7은 내지 않는다 — 폴더만 보는 점검은 그대로 선다.
/// </summary>
public static class AssetChecks
{
    /// <summary>걸린 것 — 잘못이 먼저, 그 안에서는 규칙의 차례. <paramref name="scripts"/>가 맞댄 결과면 대본과 맞대는 규칙도 본다.</summary>
    public static IReadOnlyList<Finding> Run(AssetLibrary library, ScriptMatch? scripts = null)
    {
        List<Finding> findings = [];

        if (AssetUsage.Of(scripts) is { } usage)
        {
            CalledButMissing(library, scripts!, findings);
            NotCalled(library, usage, findings);
        }

        Strays(library, findings);
        BrokenCharacterFiles(library, findings);
        MissingEmojiPictures(library, findings);
        ExpressionSizes(library, findings);
        UntunedCharacters(library, findings);
        UnusedEmojiPictures(library, findings);

        return findings.OrderBy(finding => finding.Severity).ThenBy(finding => finding.Rule).ToList();
    }

    public static string Label(Severity severity) => severity == Severity.Wrong ? "잘못" : "살펴볼 것";

    private static void Strays(AssetLibrary library, List<Finding> findings)
    {
        string portraits = Path.Combine(library.Project, AssetProject.AssetsFolder, AssetProject.PortraitsFolder);

        foreach (Stray stray in library.Strays)
        {
            string where = AssetProject.Relative(library.Project, stray.File);
            string name = Path.GetFileName(stray.File);

            // 초상 폴더 안의 파일이면 그 인물 — 인물 화면에서 볼 수 있다.
            string[] parts = Path.GetRelativePath(portraits, stray.File).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string? character = parts.Length > 1 && parts[0] != ".." ? parts[0].Trim().ToLowerInvariant() : null;

            Finding finding = stray.Kind switch
            {
                StrayKind.NotPng => new Finding(CheckRule.UnreadableFile, Severity.Wrong, "파일", name,
                    "PNG만 읽는다 — 이 파일은 없는 것으로 본다", where),
                StrayKind.BrokenPng => new Finding(CheckRule.UnreadableFile, Severity.Wrong, "파일", name,
                    "PNG로 읽지 못했다 — 깨졌거나 PNG가 아니다", where),
                StrayKind.OutsidePortraitLayout => new Finding(CheckRule.OutOfLayout, Severity.Wrong, "초상", name,
                    "초상은 portraits/<인물>/<옷>/<표정 번호>.png 자리에 둔다 — 이 파일은 읽지 않는다", where),
                StrayKind.NotWav => new Finding(CheckRule.UnreadableSound, Severity.Wrong, "소리", name,
                    "WAV만 읽는다 — 이 파일은 없는 것으로 본다(ogg · mp3는 아직 읽지 않는다)", where),
                StrayKind.UnreadableWav => new Finding(CheckRule.UnreadableSound, Severity.Wrong, "소리", name,
                    $"플레이어가 읽지 못하는 WAV다 — {stray.Reason}. 틀면 소리 없이 넘어간다", where),
                _ => new Finding(CheckRule.OutOfLayout, Severity.Wrong, "표정", name,
                    "표정 파일의 이름은 번호다(01.png) — 이 파일은 읽지 않는다", where),
            };

            findings.Add(finding with
            {
                Folder = new FolderSpot(stray.File, true),
                Character = character is not null && library.Characters.Any(known => known.Key == character) ? character : null,
            });
        }
    }

    // §5의 1 — 대본이 부르는데 폴더에 없다. 같은 재료를 여러 곳에서 부르면 한 줄로 — 어디서는 처음 부른 곳과 그 밖의 수.
    private static void CalledButMissing(AssetLibrary library, ScriptMatch scripts, List<Finding> findings)
    {
        Dictionary<(string What, string Name, string Why), List<ScriptUse>> missing = [];
        List<(string What, string Name, string Why)> order = [];

        foreach (ScriptUse use in scripts.Uses)
        {
            if (Miss(library, use) is not { } miss)
            {
                continue;
            }

            if (!missing.TryGetValue(miss, out List<ScriptUse>? uses))
            {
                missing[miss] = uses = [];
                order.Add(miss);
            }

            uses.Add(use);
        }

        foreach ((string what, string name, string why) in order)
        {
            List<ScriptUse> uses = missing[(what, name, why)];
            string more = uses.Count > 1 ? $" 외 {uses.Count - 1}곳" : string.Empty;
            findings.Add(WithPlace(library, new Finding(CheckRule.CalledButMissing, Severity.Wrong, what, name, why, uses[0].Where + more), uses[0]));
        }
    }

    // 빠진 재료가 들어갈 자리 · 볼 인물 — 1번 줄의 다음에 갈 곳. 이모지는 움직임 파일을 고른다(이름은 그 파일이 짓는다).
    private static Finding WithPlace(AssetLibrary library, Finding finding, ScriptUse use)
    {
        string assets = Path.Combine(library.Project, AssetProject.AssetsFolder);
        UseKind? kind = AssetUsage.KindOf(use.Catalog);
        string key = kind is { } k ? AssetUsage.KeyOf(k, use.Name) : use.Name;

        FolderSpot? folder = kind switch
        {
            UseKind.Background => new FolderSpot(Path.Combine(assets, AssetProject.BackgroundsFolder), false),
            UseKind.CutInPanel => new FolderSpot(Path.Combine(assets, AssetProject.CutInPanelsFolder), false),
            UseKind.Popup => new FolderSpot(Path.Combine(assets, AssetProject.PopupsFolder), false),
            UseKind.Character => new FolderSpot(Path.Combine(assets, AssetProject.PortraitsFolder), false),
            UseKind.Face when use.Character is { } character
                => new FolderSpot(Path.Combine(assets, AssetProject.PortraitsFolder, character.Trim().ToLowerInvariant(), (use.Pose ?? "a").Trim().ToLowerInvariant()), false),
            UseKind.Sound when key.StartsWith(AssetProject.AudioFolder + "/", StringComparison.Ordinal)
                => new FolderSpot(Path.GetDirectoryName(Path.Combine(assets, key.Replace('/', Path.DirectorySeparatorChar)))!, false),
            UseKind.Sound => new FolderSpot(Path.Combine(assets, AssetProject.AudioFolder), false),
            UseKind.Emoji when library.EmojiMotions.Exists
                => new FolderSpot(Path.Combine(library.Project, AssetProject.GameFolder, AssetProject.EmojisFileName), true),
            _ => null,
        };

        string? shown = kind == UseKind.Face && use.Character is { } who ? who.Trim().ToLowerInvariant() : null;

        return finding with { Folder = folder, Character = shown, Story = use.Story, Line = use.Line, MissingUse = use };
    }

    // 대본의 한 곳이 폴더에서 빠졌으면 (무엇 · 이름 · 왜) — 있으면 null. 모르는 목록 · 인물을 모르는 표정은 넘어간다.
    private static (string What, string Name, string Why)? Miss(AssetLibrary library, ScriptUse use)
    {
        if (AssetUsage.KindOf(use.Catalog) is not { } kind)
        {
            return null;
        }

        string key = AssetUsage.KeyOf(kind, use.Name);
        const string assets = AssetProject.AssetsFolder;

        switch (kind)
        {
            case UseKind.Background:
                return MissingPicture(library, "배경", AssetProject.BackgroundsFolder, library.Backgrounds, key);

            case UseKind.CutInPanel:
                return MissingPicture(library, "컷인 판", AssetProject.CutInPanelsFolder, library.CutInPanels, key);

            case UseKind.Popup:
                return MissingPicture(library, "팝업", AssetProject.PopupsFolder, library.Popups, key);

            case UseKind.Character:
                return library.Characters.Any(character => character.Key == key)
                    ? null
                    : ("인물", key, $"대본이 부르는데 없다 — {assets}/{AssetProject.PortraitsFolder}/{key}/ 폴더가 없다. 틀면 인물이 서지 않는다");

            case UseKind.Face:
                return MissingFace(library, use);

            case UseKind.Sound:
                string what = use.Catalog switch { "bgm" => "배경 음악", "sfx" => "효과음", _ => "목소리" };

                if (!key.StartsWith(AssetProject.AudioFolder + "/", StringComparison.Ordinal))
                {
                    return (what, key, $"대본이 부르는데 없다 — 소리의 키는 {AssetProject.AudioFolder}/로 시작해야 한다(소리는 {assets}/{AssetProject.AudioFolder}/ 아래에 둔다)");
                }

                if (library.Sounds.Any(sound => sound.Key == key))
                {
                    return null;
                }

                return (what, key, StrayOf(library, key) is { } stray
                    ? $"대본이 부르는데 플레이어가 읽지 못한다 — {Path.GetFileName(stray.File)}은 있지만 읽을 수 있는 소리가 아니다(아래 '소리' 줄)"
                    : $"대본이 부르는데 없다 — {assets}/{key}{AssetProject.SoundExtension}가 없다. 틀면 소리 없이 넘어간다");

            default:   // 이모지 — 움직임 파일의 이름. 파일을 못 읽었으면 견줄 것이 없다.
                if (library.EmojiMotions.Problem is not null)
                {
                    return null;
                }

                string emojis = $"{AssetProject.GameFolder}/{AssetProject.EmojisFileName}";

                if (!library.EmojiMotions.Exists)
                {
                    return ("이모지", key, $"대본이 부르는데 없다 — 이모지의 움직임 파일({emojis})이 없다. 틀면 이모지가 뜨지 않는다");
                }

                return library.EmojiMotions.Names.Contains(key, StringComparer.Ordinal)
                    ? null
                    : ("이모지", key, $"대본이 부르는데 없다 — {emojis}에 이 이름의 이모지가 없다(이모지의 이름은 대소문자를 가린다). 틀면 이모지가 뜨지 않는다");
        }
    }

    private static (string What, string Name, string Why)? MissingPicture(
        AssetLibrary library, string what, string folder, IReadOnlyList<Picture> pictures, string key)
    {
        if (pictures.Any(picture => picture.Key == key))
        {
            return null;
        }

        string relative = $"{folder}/{key}";

        return (what, key, StrayOf(library, relative) is { } stray
            ? $"대본이 부르는데 플레이어가 읽지 못한다 — {Path.GetFileName(stray.File)}은 있지만 읽을 수 있는 PNG가 아니다(아래 '파일' 줄)"
            : $"대본이 부르는데 없다 — {AssetProject.AssetsFolder}/{relative}{AssetProject.PictureExtension}가 없다. 틀면 그림이 꺼진다");
    }

    // 표정 — st가 그 슬롯의 인물을 알 때만 본다. 인물이 없으면 인물 줄이 이미 말한다(그 인물을 세운 캐스팅이 부른다).
    private static (string What, string Name, string Why)? MissingFace(AssetLibrary library, ScriptUse use)
    {
        if (use.Character is not { Length: > 0 } written
            || library.Characters.FirstOrDefault(character => character.Key == written.Trim().ToLowerInvariant()) is not { } character)
        {
            return null;
        }

        string outfit = (use.Pose ?? "a").Trim().ToLowerInvariant();
        string code = AssetLibrary.NormalizeExpressionCode(use.Name);
        string name = $"{character.Key} · 옷 {outfit} · {use.Name.Trim()}";
        string folder = $"{AssetProject.AssetsFolder}/{AssetProject.PortraitsFolder}/{character.Key}/{outfit}";

        if (code.Length == 0)
        {
            return ("표정", name, "표정 번호가 아니다 — 표정은 번호(01)로 부른다. 틀면 그 표정이 서지 않는다");
        }

        if (character.Outfits.FirstOrDefault(candidate => candidate.Key == outfit) is not { } found)
        {
            return ("표정", name, $"대본이 부르는데 없다 — 인물 {character.Key}에게 옷 {outfit}가 없다({folder}/). 틀면 그 표정이 서지 않는다");
        }

        return found.Expressions.Any(expression => expression.Code == code)
            ? null
            : ("표정", name, $"대본이 부르는데 없다 — {folder}/{code}{AssetProject.PictureExtension}가 없다. 틀면 그 표정이 서지 않는다");
    }

    // 읽지 않는 파일 가운데 그 키의 것 — assets/에서 본 자리에서 확장자를 뗀 글(소문자)이 같다.
    private static Stray? StrayOf(AssetLibrary library, string key)
    {
        string assets = Path.Combine(library.Project, AssetProject.AssetsFolder);

        return library.Strays.FirstOrDefault(stray =>
            Path.ChangeExtension(Path.GetRelativePath(assets, stray.File), null).Replace('\\', '/').ToLowerInvariant() == key);
    }

    // §5의 7 — 있는데 아무 대본도 부르지 않는다. 배경 · 컷인 판 · 팝업 · 소리 · 인물(이모지 그림은 8번이 맡는다).
    private static void NotCalled(AssetLibrary library, AssetUsage usage, List<Finding> findings)
    {
        const string why = "있는데 아무 대본도 부르지 않는다";

        foreach ((string what, UseKind kind, IReadOnlyList<Picture> pictures) in new[]
                 {
                     ("배경", UseKind.Background, library.Backgrounds),
                     ("컷인 판", UseKind.CutInPanel, library.CutInPanels),
                     ("팝업", UseKind.Popup, library.Popups),
                 })
        {
            foreach (Picture picture in pictures.Where(picture => usage.UsesOf(kind, picture.Key).Count == 0))
            {
                findings.Add(new Finding(CheckRule.NotCalled, Severity.Look, what, picture.Key, why, AssetProject.Relative(library.Project, picture.File))
                {
                    Folder = new FolderSpot(picture.File, true),
                });
            }
        }

        foreach (Sound sound in library.Sounds.Where(sound => usage.UsesOf(UseKind.Sound, sound.Key).Count == 0))
        {
            findings.Add(new Finding(CheckRule.NotCalled, Severity.Look, "소리", sound.Key, why, AssetProject.Relative(library.Project, sound.File))
            {
                Folder = new FolderSpot(sound.File, true),
            });
        }

        foreach (Character character in library.Characters.Where(character => usage.UsesOf(UseKind.Character, character.Key).Count == 0))
        {
            findings.Add(new Finding(CheckRule.NotCalled, Severity.Look, "인물", character.Key, why, AssetProject.Relative(library.Project, character.Folder) + "/")
            {
                Folder = new FolderSpot(character.Folder, true),
                Character = character.Key,
            });
        }
    }

    private static void BrokenCharacterFiles(AssetLibrary library, List<Finding> findings)
    {
        foreach (Character character in library.Characters)
        {
            if (character.File.Problem is { } problem)
            {
                string file = Path.Combine(character.Folder, AssetProject.CharacterFileName);
                findings.Add(new Finding(CheckRule.BrokenCharacterFile, Severity.Wrong, "인물", character.Key,
                    $"인물 파일을 읽지 못했다 — 기본값(배율 1 · 자리 0)으로 선다. {problem}",
                    AssetProject.Relative(library.Project, file))
                {
                    Folder = new FolderSpot(file, true),
                    Character = character.Key,
                });
            }
        }
    }

    private static void MissingEmojiPictures(AssetLibrary library, List<Finding> findings)
    {
        HashSet<string> pictures = library.Emojis.Select(picture => picture.Key).ToHashSet(StringComparer.Ordinal);

        foreach (string sprite in library.EmojiMotions.SpriteKeys)
        {
            if (!pictures.Contains(sprite))
            {
                findings.Add(new Finding(CheckRule.MissingEmojiPicture, Severity.Wrong, "이모지 그림", sprite,
                    "이모지의 움직임이 부르는데 그림이 없다",
                    $"{AssetProject.AssetsFolder}/{AssetProject.EmojisFolder}/{sprite}{AssetProject.PictureExtension}")
                {
                    Folder = new FolderSpot(Path.Combine(library.Project, AssetProject.AssetsFolder, AssetProject.EmojisFolder), false),
                });
            }
        }
    }

    private static void ExpressionSizes(AssetLibrary library, List<Finding> findings)
    {
        foreach (Character character in library.Characters)
        {
            foreach (Outfit outfit in character.Outfits)
            {
                // 가장 많은 크기가 그 옷의 크기다(같으면 번호가 앞선 쪽). 거기서 벗어난 표정을 적는다.
                List<IGrouping<(int Width, int Height), Expression>> sizes = outfit.Expressions
                    .GroupBy(expression => (expression.Width, expression.Height))
                    .OrderByDescending(group => group.Count())
                    .ThenBy(group => group.First().Code, StringComparer.Ordinal)
                    .ToList();

                if (sizes.Count < 2)
                {
                    continue;
                }

                List<Expression> odd = sizes.Skip(1).SelectMany(group => group).OrderBy(expression => expression.Code, StringComparer.Ordinal).ToList();
                string shown = string.Join(" · ", odd.Take(3).Select(expression => $"{expression.Code}는 {expression.Width}×{expression.Height}"));
                string more = odd.Count > 3 ? $" 외 {odd.Count - 3}" : string.Empty;

                findings.Add(new Finding(CheckRule.ExpressionSizeMismatch, Severity.Look, "인물", $"{character.Key} · 옷 {outfit.Key}",
                    "표정마다 그림 크기가 다르다 — 표정이 바뀔 때 인물이 튄다",
                    $"대부분 {sizes[0].Key.Width}×{sizes[0].Key.Height} · {shown}{more}")
                {
                    Folder = new FolderSpot(odd[0].File, true),
                    Character = character.Key,
                });
            }
        }
    }

    private static void UntunedCharacters(AssetLibrary library, List<Finding> findings)
    {
        foreach (Character character in library.Characters)
        {
            if (!character.File.Exists && character.ExpressionCount > 0)
            {
                findings.Add(new Finding(CheckRule.UntunedCharacter, Severity.Look, "인물", character.Key,
                    "인물 설정 파일 없음 · 기본 배율 1과 위치 (0, 0)을 사용합니다.",
                    AssetProject.Relative(library.Project, character.Folder) + "/")
                {
                    Folder = new FolderSpot(character.Folder, false),
                    Character = character.Key,
                });
            }
        }
    }

    private static void UnusedEmojiPictures(AssetLibrary library, List<Finding> findings)
    {
        // 움직임 파일이 없거나 못 읽었으면 견줄 것이 없다 — 모든 그림을 "안 쓴다"고 하지 않는다.
        if (!library.EmojiMotions.Exists || library.EmojiMotions.Problem is not null)
        {
            return;
        }

        HashSet<string> used = library.EmojiMotions.SpriteKeys.ToHashSet(StringComparer.Ordinal);

        foreach (Picture picture in library.Emojis)
        {
            if (!used.Contains(picture.Key))
            {
                findings.Add(new Finding(CheckRule.UnusedEmojiPicture, Severity.Look, "이모지 그림", picture.Key,
                    "그림은 있는데 어느 이모지의 움직임도 쓰지 않는다",
                    AssetProject.Relative(library.Project, picture.File))
                {
                    Folder = new FolderSpot(picture.File, true),
                });
            }
        }
    }
}
