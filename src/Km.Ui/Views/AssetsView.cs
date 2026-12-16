using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Km.Ui.Work;
using Sa.Core;

namespace Km.Ui.Views;

/// <summary>
/// 재료 — 인물 · 그림 · 소리를 보고, 폰의 파일에서 가져오고, 뺀다 (PLAN M3). 규칙은 PC의 Story Assets와 같다(도메인이 같다):
/// 그림은 PNG, 소리는 WAV만 받고, 같은 이름이 있으면 바꿔 넣거나 건너뛰고, 빼는 것은 휴지통으로 간다(지우지 않는다).
/// 빼기 전에 대본이 그것을 부르는 곳을 센다. 「검사」는 대본이 부르는데 없는 재료, 읽히지 않는 파일을 모아 보인다.
/// </summary>
public sealed class AssetsView : UserControl, IChrome, IBackAware, ILeave
{
    enum Section { Characters, Pictures, Sounds, Checks }

    /// <summary>파일을 고르는 길. 고른 것을 임시 자리에 옮겨 적고 그 경로를 준다. 시험이 바꿔 끼운다.</summary>
    internal static Func<Visual, bool, Task<IReadOnlyList<string>>> PickFiles { get; set; } = PickFromDeviceAsync;

    readonly ProjectView _owner;
    readonly AssetDesk _desk;
    readonly StackPanel _chips = new() { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(8, 6) };
    readonly StackPanel _list = new();
    readonly ScrollViewer _scroll = new();
    readonly Border _notice = new() { IsVisible = false, Padding = new Thickness(12, 6), BorderThickness = new Thickness(3, 0, 0, 0), BorderBrush = Brush.Parse("#B5431C") };
    readonly StackPanel _title = Ui.Title("재료");
    Section _section = Section.Characters;
    string? _character;   // 인물 하나를 보고 있으면 그 키

    public Control ChromeTitle => _title;
    public IReadOnlyList<Control> ChromeActions => [];
    public string BackName => _character is null ? "프로젝트 홈으로" : "인물 목록으로";

    internal AssetDesk Desk => _desk;
    internal string? NoticeText => _notice.IsVisible ? (_notice.Child as TextBlock)?.Text : null;
    internal Task Working { get; private set; } = Task.CompletedTask;

    public AssetsView(ProjectView owner, ProjectEntry project)
    {
        _owner = owner;
        _desk = new AssetDesk(project);
        _scroll.Content = _list;
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*") };
        grid.Children.Add(_notice);
        var chips = new ScrollViewer { HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled, Content = _chips };
        Grid.SetRow(chips, 1); grid.Children.Add(chips);
        Grid.SetRow(_scroll, 2); grid.Children.Add(_scroll);
        Content = grid;
        Build();
    }

    void Build()
    {
        var library = _desk.Library;
        _chips.Children.Clear();
        foreach (var (section, label) in new[]
                 {
                     (Section.Characters, $"인물 {library.Characters.Count}"),
                     (Section.Pictures, $"그림 {library.PictureCount}"),
                     (Section.Sounds, $"소리 {library.Sounds.Count}"),
                     (Section.Checks, $"검사 {_desk.Findings.Count}"),
                 })
        {
            var on = section == _section;
            var chip = new Button
            {
                Name = "Assets-" + section, Focusable = false, Content = label, FontSize = 12.5, MinHeight = 36, Padding = new Thickness(10, 4),
                FontWeight = on ? FontWeight.Bold : FontWeight.Normal, BorderThickness = new Thickness(1, 1, 1, on ? 3 : 1), BorderBrush = Ui.Line, Background = Brushes.Transparent,
            };
            chip.Click += (_, _) => { _section = section; _character = null; Build(); _scroll.Offset = default; _owner.RefreshTop(); };
            _chips.Children.Add(chip);
        }

        _list.Children.Clear();
        if (!_desk.Match.Matched) _list.Children.Add(Ui.Placeholder("대본과 맞대지 못했다", _desk.Match.Describe()));
        foreach (var problem in library.Problems.Take(3)) _list.Children.Add(Ui.Placeholder("읽지 못한 것", problem));
        switch (_section)
        {
            case Section.Characters when _character is { } key && library.Characters.FirstOrDefault(c => c.Key == key) is { } character: BuildCharacter(character); break;
            case Section.Characters: _character = null; BuildCharacters(); break;
            case Section.Pictures: BuildPictures(); break;
            case Section.Sounds: BuildSounds(); break;
            default: BuildChecks(); break;
        }
    }

    Control Header(string title, string sub, string? addName, Action? add)
    {
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = title, FontWeight = FontWeight.Bold, FontSize = 13 });
        text.Children.Add(Ui.Small(sub));
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(14, 12, 8, 4) };
        grid.Children.Add(text);
        if (add is not null)
        {
            var button = Ui.Tap("＋ 가져오기", title + " 가져오기");
            button.Name = addName;
            button.Click += (_, _) => add();
            Grid.SetColumn(button, 1); grid.Children.Add(button);
        }
        return grid;
    }

    static Button Line(Control? thumb, string title, string sub)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 10 };
        if (thumb is not null) grid.Children.Add(thumb);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 2 };
        text.Children.Add(Ui.Bold(title));
        text.Children.Add(Ui.Small(sub));
        Grid.SetColumn(text, 1); grid.Children.Add(text);
        var row = Ui.Row(grid);
        row.Padding = new Thickness(14, 8);
        return row;
    }

    string Used(UseKind kind, string key) => _desk.UsedIn(kind, key) is { Length: > 0 } text ? " · " + text : "";

    // ── 인물 ──
    void BuildCharacters()
    {
        _list.Children.Add(Header("인물", "인물마다 옷, 옷마다 표정 그림이다.", "AddCharacter", OpenNewCharacter));
        foreach (var character in _desk.Library.Characters)
        {
            var first = character.Outfits.SelectMany(o => o.Expressions).FirstOrDefault();
            var row = Line(first is null ? null : Ui.Thumb(first.File, portrait: true), character.Key,
                $"옷 {character.Outfits.Count} · 표정 {character.ExpressionCount}{Used(UseKind.Character, character.Key)}");
            row.Name = "Character-" + character.Key;
            row.Click += (_, _) => { _character = character.Key; Build(); _scroll.Offset = default; _owner.RefreshTop(); };
            _list.Children.Add(row);
        }
        if (_desk.Library.Characters.Count == 0) _list.Children.Add(Ui.Placeholder("인물이 없다", "「＋ 가져오기」로 표정 그림(PNG)을 골라 첫 인물을 만든다."));
    }

    void BuildCharacter(Character character)
    {
        var back = Ui.Row(Ui.Bold("← 인물 목록"), Ui.Small($"{character.Key} · 옷 {character.Outfits.Count} · 표정 {character.ExpressionCount}"));
        back.Name = "CharacterBack";
        back.Click += (_, _) => { _character = null; Build(); _owner.RefreshTop(); };
        _list.Children.Add(back);
        foreach (var outfit in character.Outfits)
        {
            _list.Children.Add(Header($"옷 {outfit.Key}", $"표정 {outfit.Expressions.Count}개. 이름이 번호다.", "AddExpression-" + outfit.Key,
                () => Import(IntakeTarget.Outfit(character, outfit.Key), sound: false)));
            var wrap = new WrapPanel { Margin = new Thickness(10, 0) };
            foreach (var expression in outfit.Expressions)
            {
                var cell = new StackPanel { Spacing = 2 };
                if (Ui.Thumb(expression.File, portrait: true, size: 64) is { } thumb) cell.Children.Add(thumb);
                cell.Children.Add(new TextBlock { Text = expression.Code, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center });
                var button = new Button { Name = $"Expression-{outfit.Key}-{expression.Code}", Focusable = false, Content = cell, Classes = { "quiet" }, Padding = new Thickness(4), Margin = new Thickness(0, 0, 4, 4) };
                button.Click += (_, _) => OpenRemoval(AssetRemoval.ForExpression(character, outfit, expression), expression.File, portrait: true, $"{expression.Width}×{expression.Height}");
                wrap.Children.Add(button);
            }
            _list.Children.Add(wrap);
            var remove = Ui.Row(Ui.Small($"옷 {outfit.Key} 빼기"));
            remove.Name = "RemoveOutfit-" + outfit.Key;
            remove.MinHeight = 40;
            remove.Click += (_, _) => OpenRemoval(AssetRemoval.ForOutfit(character, outfit), null, true, null);
            _list.Children.Add(remove);
        }
        var next = AssetIntake.NextOutfit(character);
        var add = Ui.Row(Ui.Bold($"＋ 새 옷 {next}"), Ui.Small("표정 그림을 골라 새 옷을 만든다."));
        add.Name = "AddOutfit";
        add.Click += (_, _) => Import(IntakeTarget.Outfit(character, next), sound: false);
        _list.Children.Add(add);
        var drop = Ui.Row(Ui.Small($"인물 {character.Key} 빼기"));
        drop.Name = "RemoveCharacter";
        drop.Click += (_, _) => OpenRemoval(AssetRemoval.ForCharacter(character), null, true, null);
        _list.Children.Add(drop);
    }

    // ── 그림 ──
    void BuildPictures()
    {
        var library = _desk.Library;
        foreach (var (kind, label, pictures, use) in new (IntakeKind, string, IReadOnlyList<Picture>, UseKind?)[]
                 {
                     (IntakeKind.Background, "배경", library.Backgrounds, UseKind.Background),
                     (IntakeKind.CutInPanel, "컷인 판", library.CutInPanels, UseKind.CutInPanel),
                     (IntakeKind.Popup, "팝업", library.Popups, UseKind.Popup),
                     (IntakeKind.Emoji, "이모지", library.Emojis, null),
                 })
        {
            _list.Children.Add(Header(label, $"{pictures.Count}개 · PNG", "AddPicture-" + kind, () => Import(IntakeTarget.Pictures(_desk.Library, kind), sound: false)));
            foreach (var picture in pictures)
            {
                var row = Line(Ui.Thumb(picture.File, portrait: false), picture.Key, $"{picture.Width}×{picture.Height}{(use is { } u ? Used(u, picture.Key) : "")}");
                row.Name = $"Picture-{kind}-{picture.Key}";
                row.Click += (_, _) => OpenRemoval(AssetRemoval.ForPicture(_desk.Library, label, use, picture), picture.File, portrait: false, $"{picture.Width}×{picture.Height}");
                _list.Children.Add(row);
            }
        }
    }

    // ── 소리 ──
    void BuildSounds()
    {
        _list.Children.Add(Header("소리", "배경 음악 · 효과음 · 목소리. WAV만 받는다.", "AddSound", () => Import(IntakeTarget.Sounds(_desk.Library), sound: true)));
        foreach (var sound in _desk.Library.Sounds)
        {
            var row = Line(null, sound.Key, $"{sound.Info.LengthText} · {sound.Info.SampleRate}Hz · {sound.Info.Channels}채널{Used(UseKind.Sound, sound.Key)}");
            row.Name = "Sound-" + sound.Key;
            row.Click += (_, _) => OpenRemoval(AssetRemoval.ForSound(sound), null, false, sound.Info.LengthText);
            _list.Children.Add(row);
        }
        if (_desk.Library.Sounds.Count == 0) _list.Children.Add(Ui.Placeholder("소리가 없다", "「＋ 가져오기」로 WAV 파일을 고른다."));
    }

    // ── 검사 ──
    void BuildChecks()
    {
        _list.Children.Add(Header("검사", "대본이 부르는데 없는 재료, 읽히지 않는 파일, 이름이 겹치는 것.", null, null));
        foreach (var finding in _desk.Findings)
        {
            var head = new TextBlock { TextWrapping = TextWrapping.Wrap };
            head.Inlines!.Add(new Avalonia.Controls.Documents.Run(AssetChecks.Label(finding.Severity) + "  ") { FontSize = 12, Foreground = finding.Severity == Severity.Wrong ? Brush.Parse("#B5431C") : null });
            head.Inlines.Add(new Avalonia.Controls.Documents.Run($"{finding.What} {finding.Name}") { FontWeight = FontWeight.Bold });
            var cell = new StackPanel { Margin = new Thickness(14, 8), Spacing = 2 };
            cell.Children.Add(head);
            cell.Children.Add(Ui.Small(finding.Why));
            if (finding.Where.Length > 0) cell.Children.Add(Ui.Small(finding.Where));
            _list.Children.Add(new Border { BorderThickness = new Thickness(0, 0, 0, 1), BorderBrush = Ui.Line, Child = cell });
        }
        if (_desk.Findings.Count == 0) _list.Children.Add(Ui.Placeholder("걸리는 것이 없다", _desk.Match.Matched ? "대본이 부르는 재료가 모두 있다." : "대본과는 맞대지 못했다. 폴더만 봤다."));
    }

    // ── 가져오기 ──
    void Import(IntakeTarget target, bool sound) => Working = ImportAsync(target, sound);

    async Task ImportAsync(IntakeTarget target, bool sound)
    {
        IReadOnlyList<string> sources;
        try
        {
            sources = await PickFiles(this, sound);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException)
        {
            ShowNotice("파일을 가져오지 못했다. " + e.Message);
            return;
        }
        if (sources.Count == 0) return;
        OpenIntake(target, sources, replace: false);
    }

    /// <summary>넣기 전의 한 장. 파일마다 들어갈 이름과 막힌 까닭을 보이고, 「넣기」를 눌러야 넣는다.</summary>
    void OpenIntake(IntakeTarget target, IReadOnlyList<string> sources, bool replace)
    {
        var plan = AssetDesk.Plan(target, sources, replace);
        var panel = new StackPanel { Margin = new Thickness(14, 4, 14, 14), Spacing = 8 };
        if (plan.Notice is { } notice) panel.Children.Add(Ui.Small(notice));
        foreach (var item in plan.Items)
        {
            var state = item.State switch
            {
                IntakeState.Add => "넣는다",
                IntakeState.Exists => item.Replace ? "같은 이름이 있다 — 옛것을 휴지통으로 보내고 넣는다" : "같은 이름이 있다 — 건너뛴다",
                _ => "넣지 않는다 — " + item.Why,
            };
            var cell = new StackPanel { Spacing = 2 };
            cell.Children.Add(Ui.Bold($"{item.SourceName} → {item.Name}"));
            var text = Ui.Small(state + (item.Note is { } note ? " · " + note : ""));
            if (item.State == IntakeState.Blocked) text.Foreground = Brush.Parse("#B5431C");
            cell.Children.Add(text);
            panel.Children.Add(cell);
        }
        if (plan.Items.Any(i => i.State == IntakeState.Exists))
        {
            var toggle = new CheckBox { Content = "같은 이름은 바꿔 넣는다", IsChecked = replace, Name = "IntakeReplace" };
            toggle.IsCheckedChanged += (_, _) => OpenIntake(target, sources, toggle.IsChecked == true);
            panel.Children.Add(toggle);
        }
        var ok = Ui.Tap($"넣기 {plan.PlaceCount}개");
        ok.Name = "IntakeOk";
        ok.IsEnabled = plan.PlaceCount > 0;
        ok.HorizontalAlignment = HorizontalAlignment.Stretch;
        ok.FontWeight = FontWeight.Bold;
        ok.Click += (_, _) =>
        {
            _owner.CloseSheet();
            ShowNotice(_desk.Intake(plan));
            Build();
        };
        panel.Children.Add(ok);
        _owner.OpenSheet(plan.Title, panel);
    }

    void OpenNewCharacter()
    {
        var name = new TextBox { PlaceholderText = "인물의 이름 (영문 소문자 · 숫자 — 대본의 cast에 적는 이름)", FontSize = 15, Name = "NewCharacterName" };
        var outfit = new TextBox { Text = "a", PlaceholderText = "첫 옷의 이름", FontSize = 15, Name = "NewCharacterOutfit" };
        var pick = Ui.Tap("표정 그림 고르기");
        pick.Name = "NewCharacterPick";
        pick.HorizontalAlignment = HorizontalAlignment.Stretch;
        pick.Click += (_, _) => Working = NewCharacterAsync((name.Text ?? "").Trim(), (outfit.Text ?? "").Trim());
        var panel = new StackPanel { Margin = new Thickness(14, 4, 14, 14), Spacing = 8 };
        panel.Children.Add(name);
        panel.Children.Add(outfit);
        panel.Children.Add(Ui.Small("그림의 이름이 한두 자리 숫자면 그 번호의 표정이 된다. 아니면 이름 차례로 번호가 붙는다."));
        panel.Children.Add(pick);
        _owner.OpenSheet("새 인물", panel);
    }

    async Task NewCharacterAsync(string name, string outfit)
    {
        var sources = await PickFiles(this, false);
        if (sources.Count == 0) return;
        var plan = _desk.PlanCharacter(name, outfit.Length == 0 ? "a" : outfit, sources);
        if (!plan.CanCreate)
        {
            _owner.CloseSheet();
            ShowNotice("인물을 만들지 못했다. " + (plan.Problem ?? "넣을 수 있는 그림이 없다(PNG만 받는다)."));
            return;
        }
        var (problem, text) = _desk.CreateCharacter(plan);
        _owner.CloseSheet();
        ShowNotice(problem is null ? text : "인물을 만들지 못했다. " + problem);
        if (problem is null) _character = plan.Name;
        Build();
        _owner.RefreshTop();
    }

    // ── 빼기 ──
    /// <summary>빼기 전에 대본이 그것을 부르는 곳을 새로 세어 보인다. 빼는 것은 휴지통으로 간다.</summary>
    void OpenRemoval(RemovalTarget target, string? file, bool portrait, string? detail)
    {
        var (uses, text) = _desk.UsesOf(target);
        var panel = new StackPanel { Margin = new Thickness(14, 4, 14, 14), Spacing = 8 };
        if (file is not null && Ui.Thumb(file, portrait, size: 160) is { } preview) panel.Children.Add(new Border { HorizontalAlignment = HorizontalAlignment.Left, Child = preview });
        if (detail is not null) panel.Children.Add(Ui.Small(detail));
        var use = Ui.Small(text);
        if (uses.Count > 0) use.Foreground = Brush.Parse("#B5431C");
        panel.Children.Add(use);
        foreach (var where in uses.Take(5)) panel.Children.Add(Ui.Small("· " + AssetRemoval.Where(where)));
        if (uses.Count > 5) panel.Children.Add(Ui.Small($"· 그 밖에 {uses.Count - 5}곳"));
        var remove = Ui.Tap(uses.Count > 0 ? "그래도 뺀다 — 휴지통으로" : "뺀다 — 휴지통으로");
        remove.Name = "RemoveOk";
        remove.HorizontalAlignment = HorizontalAlignment.Stretch;
        remove.Click += (_, _) =>
        {
            _owner.CloseSheet();
            var problem = _desk.Remove(target);
            ShowNotice(problem ?? $"{target.Title}을(를) 휴지통으로 보냈다. 지우지는 않았다.");
            Build();
            _owner.RefreshTop();
        };
        panel.Children.Add(remove);
        _owner.OpenSheet(target.Title, panel);
    }

    // ── 폰의 파일 ──
    /// <summary>기기의 파일 고르기를 띄우고, 고른 것을 앱의 임시 자리에 옮겨 적는다. 도메인은 파일의 경로를 받는다.</summary>
    static async Task<IReadOnlyList<string>> PickFromDeviceAsync(Visual from, bool sound)
    {
        if (TopLevel.GetTopLevel(from)?.StorageProvider is not { CanOpen: true } provider) return [];
        var picked = await provider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            AllowMultiple = true,
            Title = sound ? "소리(WAV) 고르기" : "그림(PNG) 고르기",
            FileTypeFilter = [sound ? new FilePickerFileType("WAV") { Patterns = ["*.wav"], MimeTypes = ["audio/wav", "audio/x-wav", "audio/vnd.wave"] } : FilePickerFileTypes.ImagePng],
        });
        if (picked.Count == 0) return [];
        var folder = Path.Combine(Path.GetTempPath(), "intake", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var paths = new List<string>();
        foreach (var file in picked)
        {
            var path = Path.Combine(folder, Path.GetFileName(file.Name));
            await using (var input = await file.OpenReadAsync())
            await using (var output = File.Create(path))
                await input.CopyToAsync(output);
            paths.Add(path);
            file.Dispose();
        }
        return paths;
    }

    void ShowNotice(string text)
    {
        _notice.Child = new TextBlock { Text = text, FontSize = 13, TextWrapping = TextWrapping.Wrap };
        _notice.IsVisible = true;
    }

    public bool HandleBack()
    {
        if (_character is null) return false;
        _character = null;
        Build();
        return true;
    }

    public void OnLeave() { }
}
