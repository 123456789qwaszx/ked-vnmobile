namespace Sa.Core;

/// <summary>넣을 재료의 갈래 — 어느 폴더에 어떤 꼴의 이름으로 가는가.</summary>
public enum IntakeKind
{
    Background,
    CutInPanel,
    Popup,
    Emoji,
    Sound,

    /// <summary>표정 — <c>portraits/&lt;인물&gt;/&lt;옷&gt;/&lt;번호&gt;.png</c>.</summary>
    Expression,
}

/// <summary>
/// 넣을 곳 — 재료가 들어갈 폴더와 그 꼴. 탭이 정한다(그림 탭의 종류 칸 · 인물 탭의 옷 칸 · 소리 탭).
/// </summary>
/// <param name="Folder">들어갈 폴더(절대 경로) — 이 폴더 <b>안</b>만 가리킨다. 없으면 넣을 때 만든다.</param>
/// <param name="Label">사람이 읽는 이름 — "배경" · "소리" · "maru의 옷 b".</param>
/// <param name="Existing">이미 있는 이름(이 꼴의 키 — 그림 · 소리는 폴더에서 본 경로, 표정은 두 자리 번호)과 그 파일. 대소문자를 가리지 않는다.</param>
public sealed record IntakeTarget(IntakeKind Kind, string Folder, string Label, IReadOnlyDictionary<string, string> Existing)
{
    /// <summary>그림 탭의 종류 하나 — <c>assets/&lt;종류&gt;/</c>.</summary>
    public static IntakeTarget Pictures(AssetLibrary library, IntakeKind kind)
    {
        (string folder, string label, IReadOnlyList<Picture> pictures) = kind switch
        {
            IntakeKind.Background => (AssetProject.BackgroundsFolder, "배경", library.Backgrounds),
            IntakeKind.CutInPanel => (AssetProject.CutInPanelsFolder, "컷인 판", library.CutInPanels),
            IntakeKind.Popup => (AssetProject.PopupsFolder, "팝업", library.Popups),
            IntakeKind.Emoji => (AssetProject.EmojisFolder, "이모지", library.Emojis),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "그림의 종류가 아니다"),
        };

        return new IntakeTarget(kind, Path.Combine(library.Project, AssetProject.AssetsFolder, folder), label, Keys(pictures.Select(p => (p.Key, p.File))));
    }

    /// <summary>소리 탭 — <c>assets/audio/</c> 바로 아래. 쓰임(배경 음악 · 효과음 · 목소리)은 폴더가 가르지 않는다(C8).</summary>
    public static IntakeTarget Sounds(AssetLibrary library)
    {
        string prefix = AssetProject.AudioFolder + "/";
        return new IntakeTarget(
            IntakeKind.Sound,
            Path.Combine(library.Project, AssetProject.AssetsFolder, AssetProject.AudioFolder),
            "오디오",
            Keys(library.Sounds.Select(s => (s.Key.StartsWith(prefix, StringComparison.Ordinal) ? s.Key[prefix.Length..] : s.Key, s.File))));
    }

    /// <summary>
    /// 인물의 옷 하나 — 있는 옷이면 그 폴더(이름의 대소문자 그대로), 없는 옷이면 새 폴더(소문자 — 플레이어가 소문자로 맞춘다).
    /// </summary>
    public static IntakeTarget Outfit(Character character, string outfit)
    {
        string key = outfit.Trim().ToLowerInvariant();

        if (character.Outfits.FirstOrDefault(o => o.Key == key) is { Expressions.Count: > 0 } found)
        {
            string folder = Path.GetDirectoryName(found.Expressions[0].File)!;
            return new IntakeTarget(IntakeKind.Expression, folder, $"{character.Key}의 의상 {key}", Keys(found.Expressions.Select(e => (e.Code, e.File))));
        }

        return New(character.Folder, character.Key, key);
    }

    /// <summary>아직 없는 인물 · 옷의 폴더 — 새 인물을 만들 때.</summary>
    public static IntakeTarget New(string characterFolder, string character, string outfit)
        => new(IntakeKind.Expression, Path.Combine(characterFolder, outfit), $"{character}의 의상 {outfit}", new Dictionary<string, string>());

    /// <summary>파일의 확장자 — 그림은 PNG, 소리는 WAV.</summary>
    public string Extension => Kind == IntakeKind.Sound ? AssetProject.SoundExtension : AssetProject.PictureExtension;

    private static Dictionary<string, string> Keys(IEnumerable<(string Key, string File)> items)
    {
        Dictionary<string, string> keys = new(StringComparer.OrdinalIgnoreCase);

        foreach ((string key, string file) in items)
        {
            keys.TryAdd(key, file);
        }

        return keys;
    }
}

/// <summary>넣을 파일 하나의 갈래.</summary>
public enum IntakeState
{
    /// <summary>넣는다.</summary>
    Add,

    /// <summary>같은 이름이 있다 — 「바꿔 넣기」를 고르면 옛 파일을 휴지통으로 보내고 넣는다. 아니면 건너뛴다.</summary>
    Exists,

    /// <summary>넣지 않는다 — 까닭이 있다.</summary>
    Blocked,
}

/// <summary>
/// 넣을 파일 하나 — 원본 · 들어갈 이름(그림 · 소리는 폴더에서 본 경로 · 확장자 없음, 표정은 두 자리 번호) · 갈래 · 까닭.
/// </summary>
/// <param name="Destination">들어갈 파일의 절대 경로. 막혔으면 <c>null</c>일 수 있다.</param>
/// <param name="Existing">같은 이름의 옛 파일 — <see cref="IntakeState.Exists"/>일 때.</param>
/// <param name="Note">덧붙이는 말 — "빈칸을 _로 바꿨다" · "이름이 번호가 아니라 31번으로".</param>
public sealed record IntakeItem(
    string Source, string Name, IntakeState State, string? Why, string? Destination, string? Existing = null, string? Note = null,
    bool Replace = false, int Width = 0, int Height = 0)
{
    /// <summary>넣는가 — 넣을 것이거나, 같은 이름이 있는데 바꿔 넣기로 골랐다.</summary>
    public bool WillPlace => State == IntakeState.Add || (State == IntakeState.Exists && Replace);

    /// <summary>원본의 파일 이름.</summary>
    public string SourceName => Path.GetFileName(Source);
}

/// <summary>
/// <b>넣기 전의 한 장</b>(N2 — docs/PLAN.md §6) — 파일마다 갈 자리 · 이름 · 막힌 까닭. 이름을 고치거나 「바꿔 넣기」를 고르면 다시 셈한 새 장이다.
/// 셈만 한다 — 파일을 건드리지 않는다. 넣는 일은 <see cref="AssetIntake.Apply"/>.
/// </summary>
public sealed class IntakePlan
{
    private readonly IReadOnlyDictionary<int, string> _names;
    private readonly IReadOnlySet<int> _replaces;

    internal IntakePlan(IntakeTarget target, IReadOnlyList<string> sources, IReadOnlyDictionary<int, string> names, IReadOnlySet<int> replaces)
    {
        Target = target;
        Sources = sources;
        _names = names;
        _replaces = replaces;
        Items = AssetIntake.Compute(target, sources, names, replaces);
    }

    public IntakeTarget Target { get; }

    /// <summary>원본 — 파일 이름 차례(대소문자를 가리지 않는다).</summary>
    public IReadOnlyList<string> Sources { get; }

    /// <summary>파일마다 — <see cref="Sources"/>의 차례.</summary>
    public IReadOnlyList<IntakeItem> Items { get; }

    /// <summary>넣을 수.</summary>
    public int PlaceCount => Items.Count(item => item.WillPlace);

    /// <summary>확인의 머리 — "배경으로 넣기 — 4개 중 2개".</summary>
    public string Title => $"{Target.Label} 가져오기 · {Items.Count}개 중 {PlaceCount}개";

    /// <summary>확인에 덧붙이는 말 — 이모지 그림이면 움직임은 Character Rig에서 붙인다. 없으면 <c>null</c>.</summary>
    public string? Notice => Target.Kind == IntakeKind.Emoji
        ? $"그림만으로는 이모지가 생기지 않는다 — 이모지의 이름과 움직임은 {AssetProject.GameFolder}/{AssetProject.EmojisFileName}(Character Rig에서 붙인다)에 있다. 이 툴은 그 파일을 쓰지 않는다"
        : null;

    /// <summary>그 파일의 이름을 고친 새 장.</summary>
    public IntakePlan WithName(int index, string name)
    {
        Dictionary<int, string> names = new(_names) { [index] = name };
        return new IntakePlan(Target, Sources, names, _replaces);
    }

    /// <summary>그 파일을 바꿔 넣을지(같은 이름이 있을 때) 고친 새 장.</summary>
    public IntakePlan WithReplace(int index, bool replace)
    {
        HashSet<int> replaces = [.. _replaces];

        if (replace)
        {
            replaces.Add(index);
        }
        else
        {
            replaces.Remove(index);
        }

        return new IntakePlan(Target, Sources, _names, replaces);
    }
}

/// <summary>넣은 결과 — 넣은 것 · 건너뛴 것 · 막힌 것(까닭과 함께).</summary>
public sealed record IntakeResult(IReadOnlyList<IntakeItem> Placed, IReadOnlyList<IntakeItem> Skipped, IReadOnlyList<(IntakeItem Item, string Why)> Failed)
{
    /// <summary>알림 줄의 글 — "배경 2개 가져옴 · 1개 건너뜀 · 1개 실패 (old_well.jpg — PNG가 아니다)".</summary>
    public string Describe(string label)
    {
        List<string> parts = [$"{label} {Placed.Count}개 가져옴"];

        if (Skipped.Count > 0)
        {
            parts.Add($"{Skipped.Count}개 건너뜀");
        }

        if (Failed.Count > 0)
        {
            parts.Add($"{Failed.Count}개 실패 ({string.Join(" · ", Failed.Select(f => $"{f.Item.SourceName} — {f.Why}"))})");
        }

        return string.Join(" · ", parts);
    }
}

/// <summary>새 인물 — 이름 · 첫 옷 · 표정 그림들. <see cref="Problem"/>이 있으면 만들지 않는다.</summary>
public sealed record NewCharacterPlan(string Name, string Outfit, string? Problem, IntakePlan Pictures, string Folder)
{
    public bool CanCreate => Problem is null && Pictures.PlaceCount > 0;
}

/// <summary>
/// <b>재료를 넣는 셈과 일</b>(N2) — 무엇을 어디에 어떤 이름으로 넣는가. 규칙은 플레이어와 같다(docs/PLAN.md §9.1) — 넣었다고 하면 플레이어도 읽는다.
///   · 그림은 PNG만(머리가 읽히는 것) · 소리는 플레이어가 읽는 WAV만(<see cref="WavHeader"/>의 까닭 그대로) — 바꿔 주지 않는다.
///   · 이름은 대소문자를 가리지 않는다 — 같은 이름이 있으면 「바꿔 넣기」(옛 파일을 휴지통으로 먼저)나 건너뛰기.
///   · 표정은 한두 자리 숫자의 이름이면 그 번호, 아니면 그 옷의 마지막 번호 다음부터 파일 이름 차례로.
///   · 이름에 빈칸 · 따옴표가 들면 대본(<c>&lt;&lt;bg 이름&gt;&gt;</c>)에 적을 수 없다 — 빈칸은 <c>_</c>로, 따옴표는 걷은 이름을 권한다.
///   · 갈 자리는 그 종류 폴더 <b>안</b>만이다 — <c>..</c> · 절대 경로를 막는다.
/// 넣기는 복사다 — 원본은 그대로. 한 파일씩 <c>&lt;이름&gt;.png.tmp</c>로 복사한 뒤 이름을 바꿔 넣는다(플레이어 · 도감이 반쯤 쓴 파일을 읽지 않게).
/// 한 파일의 잘못이 다른 파일을 막지 않는다.
/// </summary>
public static class AssetIntake
{
    /// <summary>임시 파일의 끝 — 플레이어는 <c>.png</c> · <c>.wav</c>만 읽는다.</summary>
    public const string TemporarySuffix = ".tmp";

    // 그림인데 PNG가 아닌 것 · 소리인데 WAV가 아닌 것 — 까닭을 바로 말한다.
    private static readonly HashSet<string> OtherPictures = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".webp", ".bmp", ".gif", ".tga", ".tif", ".tiff", ".psd",
    };

    private static readonly HashSet<string> OtherSounds = new(StringComparer.OrdinalIgnoreCase)
    {
        ".ogg", ".mp3", ".flac", ".m4a", ".aac", ".wma", ".aif", ".aiff", ".opus",
    };

    // 파일 이름에 쓸 수 없는 글자(Windows) — 어느 운영체제에서 셈해도 같은 답이 되게 손으로 적는다.
    private static readonly char[] Forbidden = ['<', '>', ':', '|', '?', '*', '\\'];

    /// <summary>넣기 전의 한 장을 셈한다. 파일을 건드리지 않는다.</summary>
    public static IntakePlan Plan(IntakeTarget target, IEnumerable<string> sources)
        => new(target, [.. sources.Distinct(StringComparer.Ordinal).OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase)], new Dictionary<int, string>(), new HashSet<int>());

    /// <summary>그 옷 다음에 지을 옷의 이름 — <c>a</c>가 있으면 <c>b</c>(알파벳 차례로 비어 있는 첫 것).</summary>
    public static string NextOutfit(Character character)
    {
        for (char letter = 'a'; letter <= 'z'; letter++)
        {
            if (character.Outfits.All(outfit => outfit.Key != letter.ToString()))
            {
                return letter.ToString();
            }
        }

        return "new";
    }

    /// <summary>
    /// 새 인물의 한 장 — 이름 · 첫 옷은 소문자로(플레이어가 소문자로 맞춘다). 같은 이름의 인물이 있거나 이름이 폴더 이름이 될 수 없으면 <see cref="NewCharacterPlan.Problem"/>.
    /// </summary>
    public static NewCharacterPlan PlanCharacter(AssetLibrary library, string name, string outfit, IEnumerable<string> sources)
    {
        string key = name.Trim().ToLowerInvariant();
        string outfitKey = outfit.Trim().ToLowerInvariant();
        string portraits = Path.Combine(library.Project, AssetProject.AssetsFolder, AssetProject.PortraitsFolder);
        string folder = Path.Combine(portraits, key);
        IntakePlan pictures = Plan(IntakeTarget.New(folder, key, outfitKey.Length > 0 ? outfitKey : "?"), sources);

        string? problem =
            FolderNameProblem(key, "인물의 이름") ??
            FolderNameProblem(outfitKey, "옷의 이름") ??
            (library.Characters.Any(c => c.Key == key) || Directory.Exists(folder) ? $"같은 이름의 인물이 있다 — {key}" : null) ??
            (pictures.PlaceCount == 0 ? "넣을 표정 그림이 없다 — PNG를 끌어 놓거나 고른다" : null);

        return new NewCharacterPlan(key, outfitKey, problem, pictures, folder);
    }

    /// <summary>
    /// 넣는다 — 한 장 그대로. 「바꿔 넣기」는 옛 파일을 휴지통으로 먼저 보낸다(보내지 못하면 넣지 않는다). 던지지 않는다.
    /// </summary>
    public static IntakeResult Apply(IntakePlan plan, IOutside outside)
    {
        List<IntakeItem> placed = [];
        List<IntakeItem> skipped = [];
        List<(IntakeItem, string)> failed = [];

        foreach (IntakeItem item in plan.Items)
        {
            if (item.State == IntakeState.Blocked)
            {
                failed.Add((item, item.Why ?? "막혔다"));
                continue;
            }

            if (!item.WillPlace)
            {
                skipped.Add(item);
                continue;
            }

            if (Place(item, outside) is { } why)
            {
                failed.Add((item, why));
            }
            else
            {
                placed.Add(item);
            }
        }

        return new IntakeResult(placed, skipped, failed);
    }

    /// <summary>
    /// 새 인물을 만든다 — 표정 그림을 넣고, 첫 표정의 높이로 「화면 높이에 맞추기」를 한 인물 파일을 쓴다(쓰는 길은 <see cref="CharacterFile.Write"/> 하나 —
    /// 이미 있으면 덮지 않는다). 만들 수 없으면 넣지 않고 까닭을 돌려준다.
    /// </summary>
    public static (IntakeResult? Pictures, CharacterWrite? File, string? Problem) CreateCharacter(NewCharacterPlan plan, IOutside outside)
    {
        if (!plan.CanCreate)
        {
            return (null, null, plan.Problem ?? "넣을 표정 그림이 없다");
        }

        IntakeResult result = Apply(plan.Pictures, outside);

        if (result.Placed.Count == 0)
        {
            return (result, null, "표정 그림을 하나도 넣지 못했다");
        }

        IntakeItem first = result.Placed.OrderBy(item => item.Name, StringComparer.Ordinal).First();
        Character made = new(plan.Name, plan.Folder,
            [new Outfit(plan.Outfit, [new Expression(first.Name, first.Destination!, first.Width, first.Height)])],
            CharacterFile.Read(Path.Combine(plan.Folder, AssetProject.CharacterFileName)));
        ScreenFit? fit = CharacterFit.ToScreenHeight(made);
        CharacterValues values = fit is null ? CharacterValues.Default : CharacterValues.Default with { Scale = fit.Scale, Offset = new Point2(0, fit.OffsetY) };
        CharacterWrite write = CharacterFile.Write(Path.Combine(plan.Folder, AssetProject.CharacterFileName), null, values);
        return (result, write, null);
    }

    /// <summary>
    /// 그림 · 소리의 이름이 대본에 적을 수 있고 그 폴더 안을 가리키는가 — 막히면 까닭. <c>/</c>는 하위 폴더다(이름의 일부).
    /// </summary>
    public static string? NameProblem(string name)
    {
        if (name.Length == 0)
        {
            return "이름이 비었다";
        }

        if (name.Any(char.IsWhiteSpace) || name.Contains('"') || name.Contains('\''))
        {
            return "빈칸 · 따옴표는 대본에 적을 수 없다 — _로 바꾼다";
        }

        if (name.IndexOfAny(Forbidden) >= 0 || name.Any(char.IsControl))
        {
            return "파일 이름에 쓸 수 없는 글자가 있다(< > : | ? * \\)";
        }

        if (name.StartsWith('/') || name.EndsWith('/'))
        {
            return "이름은 /로 시작하거나 끝나지 않는다";
        }

        if (name.Split('/').Any(part => part is "" or "." or ".."))
        {
            return "폴더를 거슬러 오르거나 빈 폴더를 쓸 수 없다";
        }

        return null;
    }

    /// <summary>원본의 이름에서 권할 이름 — 빈칸은 <c>_</c>로, 따옴표와 쓸 수 없는 글자는 걷거나 <c>_</c>로.</summary>
    public static string SuggestName(string stem)
    {
        System.Text.StringBuilder name = new();
        bool space = false;

        foreach (char c in stem.Trim())
        {
            if (char.IsWhiteSpace(c))
            {
                if (!space)
                {
                    name.Append('_');
                }

                space = true;
                continue;
            }

            space = false;

            if (c is '"' or '\'')
            {
                continue;
            }

            name.Append(c == '/' || Forbidden.Contains(c) || char.IsControl(c) ? '_' : c);
        }

        return name.ToString();
    }

    // ── 셈 ──────────────────────────────────────────────────────────────────

    internal static IReadOnlyList<IntakeItem> Compute(IntakeTarget target, IReadOnlyList<string> sources, IReadOnlyDictionary<int, string> names, IReadOnlySet<int> replaces)
    {
        List<IntakeItem> items = [];
        HashSet<string> claimed = new(StringComparer.OrdinalIgnoreCase);

        // 표정 — 숫자가 아닌 이름에 매길 번호는 그 옷의 마지막 번호와 이 장에서 숫자로 든 번호 다음부터.
        int next = target.Kind == IntakeKind.Expression
            ? target.Existing.Keys.Concat(sources.Select((s, i) => names.GetValueOrDefault(i) ?? Path.GetFileNameWithoutExtension(s)))
                .Select(code => AssetLibrary.NormalizeExpressionCode(code))
                .Where(code => code.Length > 0)
                .Select(int.Parse)
                .DefaultIfEmpty(0)
                .Max() + 1
            : 0;

        for (int i = 0; i < sources.Count; i++)
        {
            string source = sources[i];
            IntakeItem item = Check(target, source, out int width, out int height) is { } blocked
                ? new IntakeItem(source, names.GetValueOrDefault(i) ?? Path.GetFileNameWithoutExtension(source), IntakeState.Blocked, blocked, null)
                : Name(target, source, names.GetValueOrDefault(i), ref next, width, height);

            if (item.State != IntakeState.Blocked && !claimed.Add(item.Name))
            {
                item = item with { State = IntakeState.Blocked, Why = "파일 이름 중복 · 다른 이름을 입력하세요." };
            }

            if (item.State != IntakeState.Blocked && target.Existing.TryGetValue(item.Name, out string? existing))
            {
                item = item with { State = IntakeState.Exists, Existing = existing, Why = "파일 이름 중복", Replace = replaces.Contains(i) };
            }

            items.Add(item);
        }

        return items;
    }

    // 파일 자체가 넣을 수 있는 것인가 — 아니면 까닭. 그림이면 크기를 읽어 둔다.
    private static string? Check(IntakeTarget target, string source, out int width, out int height)
    {
        width = height = 0;

        if (Directory.Exists(source))
        {
            return "폴더다 — 파일을 넣는다";
        }

        if (!File.Exists(source))
        {
            return "파일이 없다";
        }

        string extension = Path.GetExtension(source);

        if (target.Kind == IntakeKind.Sound)
        {
            if (!extension.Equals(AssetProject.SoundExtension, StringComparison.OrdinalIgnoreCase))
            {
                return OtherSounds.Contains(extension) ? "WAV가 아니다 — 플레이어는 WAV만 읽는다" : "소리가 아니다 — WAV만 넣는다";
            }

            return WavHeader.TryRead(source, out _, out string? problem) ? null : $"플레이어가 읽지 못하는 WAV다 — {problem}";
        }

        if (!extension.Equals(AssetProject.PictureExtension, StringComparison.OrdinalIgnoreCase))
        {
            return OtherPictures.Contains(extension) ? "PNG가 아니다 — 플레이어는 PNG만 읽는다" : "그림이 아니다 — PNG만 넣는다";
        }

        return PngHeader.TryReadSize(source, out width, out height) ? null : "PNG로 읽히지 않는다 — 깨졌다";
    }

    // 들어갈 이름과 자리.
    private static IntakeItem Name(IntakeTarget target, string source, string? written, ref int next, int width, int height)
    {
        string stem = Path.GetFileNameWithoutExtension(source);

        if (target.Kind == IntakeKind.Expression)
        {
            string? note = null;
            string code;

            if (written is not null)
            {
                code = AssetLibrary.NormalizeExpressionCode(written);

                if (code.Length == 0)
                {
                    return new IntakeItem(source, written, IntakeState.Blocked, "표정의 이름은 한두 자리 숫자다(01)", null, Width: width, Height: height);
                }
            }
            else if ((code = AssetLibrary.NormalizeExpressionCode(stem)).Length == 0)
            {
                if (next > 99)
                {
                    return new IntakeItem(source, stem, IntakeState.Blocked, "표정 번호가 99를 넘는다", null, Width: width, Height: height);
                }

                code = next.ToString("00", System.Globalization.CultureInfo.InvariantCulture);
                next++;
                note = $"이름이 번호가 아니라 {code}번으로";
            }

            return new IntakeItem(source, code, IntakeState.Add, null, Inside(target, code), Note: note, Width: width, Height: height);
        }

        string name = written ?? SuggestName(stem);
        string? changed = written is null && name != stem ? "대본에 적을 수 없는 글자(빈칸 · 따옴표)를 바꿨다" : null;

        if (NameProblem(name) is { } problem)
        {
            return new IntakeItem(source, name, IntakeState.Blocked, problem, null, Width: width, Height: height);
        }

        return Inside(target, name) is { } destination
            ? new IntakeItem(source, name, IntakeState.Add, null, destination, Note: changed, Width: width, Height: height)
            : new IntakeItem(source, name, IntakeState.Blocked, "그 폴더 밖을 가리킨다", null, Width: width, Height: height);
    }

    // 그 폴더 안의 파일 — 밖을 가리키면 null(런처의 "받은 것을 믿지 않는다"와 같은 뜻).
    private static string? Inside(IntakeTarget target, string name)
    {
        string folder = Path.GetFullPath(target.Folder);
        string file = Path.GetFullPath(Path.Combine(folder, name.Replace('/', Path.DirectorySeparatorChar) + target.Extension));
        return file.StartsWith(Path.TrimEndingDirectorySeparator(folder) + Path.DirectorySeparatorChar, StringComparison.Ordinal) ? file : null;
    }

    // 한 파일을 넣는다 — 바꿔 넣기면 옛 파일을 휴지통으로 먼저. 못 하면 까닭.
    private static string? Place(IntakeItem item, IOutside outside)
    {
        string destination = item.Destination!;

        // 원본이 없어지거나 잠겨 있어도 기존 파일을 잃지 않도록 복사부터 마친다.
        string temporary = destination + "." + Guid.NewGuid().ToString("N") + TemporarySuffix;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(item.Source, temporary, overwrite: false);
            if (item.State == IntakeState.Exists && item.Existing is { } old && File.Exists(old)
                && outside.Trash(old) is { } why)
                return $"옛 파일을 휴지통으로 보내지 못해 넣지 않았다 — {why}";

            File.Move(temporary, destination, overwrite: false);
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return File.Exists(destination) ? "같은 이름의 파일이 그 사이에 생겼다 — 덮지 않았다" : $"넣지 못했다 — {exception.Message}";
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
            {
                // 남은 .tmp는 플레이어가 읽지 않는다.
            }
        }
    }

    // 인물 · 옷의 이름 — 폴더 하나의 이름이어야 한다.
    private static string? FolderNameProblem(string name, string what)
        => name.Length == 0 ? $"{what}이 비었다"
            : name.Contains('/') ? $"{what}에 /를 쓸 수 없다"
            : NameProblem(name) is { } problem ? $"{what} — {problem}"
            : null;
}
