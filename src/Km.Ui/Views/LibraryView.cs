using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Kl.Core;
using Km.Ui.Work;

namespace Km.Ui.Views;

/// <summary>
/// 보관함 — 담아 둔 원고와 재료 (PLAN M6). 꾸러미 하나가 한 줄이다. 누르면 그것으로 할 일이 아래에 펴진다:
/// 작품에 꺼내기 · 파일로 내보내기. 꾸러미 파일을 들이면 PC의 런처가 낸 것도 여기 선다(꼴과 검사가 같다).
/// 마켓에서 받은 것이면 창작자와 이용 조건이 붙는다. 이 기기에서 담은 것은 마켓에 등록할 수 있다 (<see cref="RegisterView"/>).
/// </summary>
public sealed class LibraryView : UserControl
{
    readonly MainView? _main;
    readonly LibraryDesk _desk = new();
    readonly StackPanel _list = new();
    readonly Border _notice = new() { IsVisible = false, Padding = new Thickness(12, 6), BorderThickness = new Thickness(3, 0, 0, 0), BorderBrush = Brush.Parse("#B5431C") };
    string? _open;   // 펴 둔 꾸러미의 번호

    internal IReadOnlyList<StudioPart> Parts { get; private set; } = [];
    internal string? NoticeText => _notice.IsVisible ? (_notice.Child as TextBlock)?.Text : null;
    internal Task Working { get; private set; } = Task.CompletedTask;

    public LibraryView(MainView? main)
    {
        _main = main;
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        grid.Children.Add(_notice);
        var scroll = new ScrollViewer { Content = _list };
        Grid.SetRow(scroll, 1); grid.Children.Add(scroll);
        Content = grid;
        Build();
    }

    void Build()
    {
        var read = _desk.Parts();
        Parts = read.Items;
        _list.Children.Clear();

        var import = Ui.Tap("＋ 꾸러미 파일 들이기", "기기의 꾸러미 파일(.kedpack)을 보관함에 들인다");
        import.Name = "LibraryImport";
        var create = Ui.Tap("＋ 새 작품", "보관함의 원고와 재료로 새 작품을 만든다");
        create.Name = "LibraryNew";
        import.Click += (_, _) => Working = ImportAsync();
        create.Click += (_, _) => _main?.Go(new NewProjectView(_main));
        var top = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(8, 8) };
        top.Children.Add(import);
        top.Children.Add(create);
        _list.Children.Add(top);

        foreach (var problem in read.Problems.Take(3)) _list.Children.Add(Ui.Placeholder("읽지 못한 꾸러미", problem));
        if (Parts.Count == 0)
        {
            _list.Children.Add(Ui.Placeholder("보관함이 비어 있다",
                "프로젝트 홈의 「보관함에 담기」로 그 작품의 원고와 재료를 담는다. PC의 런처가 낸 꾸러미 파일(.kedpack)을 들여도 된다. " +
                "남이 올린 것은 아래 메뉴의 「마켓」에서 받는다."));
            return;
        }

        string? kind = null;
        foreach (var part in Parts)
        {
            var unit = part.Item.Unit;
            if (unit.Kind != kind)
            {
                kind = unit.Kind;
                _list.Children.Add(new TextBlock { Text = kind, FontWeight = FontWeight.Bold, FontSize = 13, Margin = new Thickness(14, 12, 14, 4) });
            }
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 10 };
            if (Thumb(part.Item) is { } thumb) grid.Children.Add(thumb);
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 2 };
            text.Children.Add(Ui.Bold(unit.Name));
            text.Children.Add(Ui.Small($"파일 {part.Item.Count}개 · {LibraryDesk.SizeText(part.Item.Bytes)} · {part.Item.Id[..8]}"));
            text.Children.Add(Ui.Small(part.Source is { } source ? $"{source.Creator} · {source.Terms}" : "이 기기에서 담았다"));
            Grid.SetColumn(text, 1); grid.Children.Add(text);
            var row = Ui.Row(grid);
            row.Name = "Pack-" + unit.Target;
            row.Padding = new Thickness(14, 8);
            row.Click += (_, _) => { _open = _open == part.Item.Id ? null : part.Item.Id; Build(); };
            _list.Children.Add(row);
            if (_open == part.Item.Id) _list.Children.Add(Actions(part));
        }
    }

    /// <summary>펴 둔 꾸러미로 할 일. 꺼낼 작품을 고르거나 파일로 내보낸다.</summary>
    Control Actions(StudioPart part)
    {
        var panel = new StackPanel { Margin = new Thickness(14, 4, 14, 12), Spacing = 6 };
        var story = LibraryDesk.IsStory(part.Item.Unit);
        panel.Children.Add(Ui.Small(story ? "원고는 새 작품을 만들 때 고른다. 있는 작품에 이야기를 하나 더 꺼낼 수도 있다." : "작품에 꺼내면 그 작품의 재료가 된다. 같은 이름의 것이 있으면 덮지 않는다."));
        foreach (var project in Workspace.List().Where(p => p.Problem is null))
        {
            var apply = Ui.Tap($"「{project.Name}」에 꺼내기");
            apply.Name = $"Apply-{project.Id}";
            apply.HorizontalAlignment = HorizontalAlignment.Stretch;
            apply.Click += (_, _) =>
            {
                var result = _desk.Apply(project, part.Item);
                ShowNotice(result.Problem is { } problem ? $"꺼내지 못했다. {problem}" : $"{part.Item.Unit.Kind} {part.Item.Unit.Name}을(를) 「{project.Name}」에 꺼냈다.");
            };
            panel.Children.Add(apply);
        }
        var export = Ui.Tap("파일로 내보내기");
        export.Name = "PackExport";
        export.HorizontalAlignment = HorizontalAlignment.Stretch;
        export.Click += (_, _) => Working = ExportAsync(part.Item);
        panel.Children.Add(export);
        // 마켓에서 받은 것은 다시 등록하지 않는다. 남의 것이다.
        if (part.Source is null)
        {
            var register = Ui.Tap("마켓에 등록하기");
            register.Name = "PackRegister";
            register.HorizontalAlignment = HorizontalAlignment.Stretch;
            register.Click += (_, _) =>
            {
                if (!ServerDesk.Current.SignedIn) ShowNotice("등록하려면 먼저 아래 메뉴의 「계정」에서 로그인한다.");
                else _main?.Go(new RegisterView(_main, part));
            };
            panel.Children.Add(register);
        }
        return new Border { BorderThickness = new Thickness(0, 0, 0, 1), BorderBrush = Ui.Line, Child = panel };
    }

    Control? Thumb(LibraryItem item)
    {
        if (_desk.Preview(item) is not { } bytes) return null;
        try
        {
            using var stream = new MemoryStream(bytes);
            var portrait = item.Unit.Kind == "인물";
            if (!portrait) return new Image { Source = Bitmap.DecodeToHeight(stream, 96), Width = 72, Height = 48, Stretch = Stretch.UniformToFill };
            var image = new Image { Source = Bitmap.DecodeToWidth(stream, 144), Width = 72, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Top };
            return new Border { Width = 48, Height = 48, ClipToBounds = true, Child = new Panel { Width = 72, Margin = new Thickness(-12, 0, 0, 0), Children = { image } } };
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    async Task ImportAsync()
    {
        try
        {
            var files = await DeviceFiles.PickPackages(this);
            if (files.Count == 0) return;
            var taken = 0;
            var problems = new List<string>();
            foreach (var file in files)
            {
                // 꾸러미는 이름이 .kedpack으로 끝난다. 아닌 것은 열어 보지 않고 알린다.
                var result = file.EndsWith(".kedpack", StringComparison.OrdinalIgnoreCase)
                    ? _desk.Import(file)
                    : new LibraryResult(null, "꾸러미 파일(.kedpack)이 아니다");
                if (result.Problem is { } problem) problems.Add($"{Path.GetFileName(file)} — {problem}");
                else taken++;
            }
            Build();
            ShowNotice($"꾸러미 {taken}개를 들였다." + (problems.Count > 0 ? " 들이지 못한 것: " + string.Join(" · ", problems) : ""));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException)
        {
            ShowNotice("꾸러미 파일을 가져오지 못했다. " + e.Message);
        }
    }

    async Task ExportAsync(LibraryItem item)
    {
        try
        {
            var saved = await DeviceFiles.Save(this, item.FileName, LibraryDesk.PackagePath(item));
            if (saved) ShowNotice($"{item.FileName}을 내보냈다. PC의 런처에서 「패키지 열기」로 들인다.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException)
        {
            ShowNotice("내보내지 못했다. " + e.Message);
        }
    }

    void ShowNotice(string text)
    {
        _notice.Child = new TextBlock { Text = text, FontSize = 13, TextWrapping = TextWrapping.Wrap };
        _notice.IsVisible = true;
    }
}

/// <summary>
/// 새 작품 만들기 (PLAN M6 · Q1-00의 이동 지도: 원고 한 편 + 재료 · 이름). 보관함에서 원고 하나를 꼭 고르고, 재료는 골라 담는다.
/// 만들면 그 작품의 프로젝트 홈으로 간다. 빈 원고로 시작하는 길은 없다 — 원고를 처음 짓는 것은 PC의 Story Director다.
/// </summary>
public sealed class NewProjectView : UserControl
{
    readonly MainView? _main;
    readonly LibraryDesk _desk = new();
    readonly TextBox _name = new() { PlaceholderText = "작품의 이름", FontSize = 16, Margin = new Thickness(12, 10), Name = "NewName" };
    readonly TextBlock _problem = new() { Classes = { "small" }, Foreground = Brush.Parse("#B5431C"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(14, 0, 14, 6), IsVisible = false };
    readonly IReadOnlyList<StudioPart> _parts;
    readonly HashSet<string> _picked = [];
    readonly StackPanel _list = new();
    string? _story;
    string _failedName = "";

    internal string? Problem => _problem.IsVisible ? _problem.Text : null;
    internal ProjectEntry? Made { get; private set; }

    public NewProjectView(MainView? main)
    {
        _main = main;
        _parts = _desk.Parts().Items;
        _story = _parts.Count(p => LibraryDesk.IsStory(p.Item.Unit)) == 1 ? _parts.First(p => LibraryDesk.IsStory(p.Item.Unit)).Item.Id : null;
        var back = Ui.Tap("←", "돌아가기");
        back.Click += (_, _) => _main?.Back();
        var make = Ui.Tap("만들기");
        make.Name = "NewMake";
        make.FontWeight = FontWeight.Bold;
        make.Click += (_, _) => Make();
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*") };
        grid.Children.Add(Ui.TopBar(back, Ui.Title("새 작품", "보관함의 원고 한 편과 재료로"), make));
        Grid.SetRow(_name, 1); grid.Children.Add(_name);
        Grid.SetRow(_problem, 2); grid.Children.Add(_problem);
        var scroll = new ScrollViewer { Content = _list };
        Grid.SetRow(scroll, 3); grid.Children.Add(scroll);
        Content = new InputPaneAwareDecorator { Behavior = InputPaneAwareBehavior.Resize, Child = grid };
        // 이름을 고치면 앞의 까닭은 지난 것이다. 글 칸의 알림은 늦게 오므로 까닭을 적을 때의 이름과 견준다.
        _name.TextChanged += (_, _) => { if ((_name.Text ?? "") != _failedName) _problem.IsVisible = false; };
        Build();
    }

    void Build()
    {
        _list.Children.Clear();
        var stories = _parts.Where(p => LibraryDesk.IsStory(p.Item.Unit)).ToList();
        _list.Children.Add(new TextBlock { Text = "원고 — 하나를 고른다", FontWeight = FontWeight.Bold, FontSize = 13, Margin = new Thickness(14, 8, 14, 4) });
        if (stories.Count == 0)
            _list.Children.Add(Ui.Placeholder("보관함에 원고가 없다", "작품의 프로젝트 홈에서 「보관함에 담기」로 원고를 담거나, 보관함에서 꾸러미 파일을 들인다."));
        foreach (var part in stories)
        {
            var on = _story == part.Item.Id;
            var row = Ui.Row(Ui.Bold((on ? "● " : "○ ") + part.Item.Unit.Name), Ui.Small(Describe(part)));
            row.Name = "NewStory-" + part.Item.Unit.Name;
            row.Click += (_, _) => { _story = part.Item.Id; Build(); };
            _list.Children.Add(row);
        }
        _list.Children.Add(new TextBlock { Text = "재료 — 넣을 것을 고른다", FontWeight = FontWeight.Bold, FontSize = 13, Margin = new Thickness(14, 14, 14, 4) });
        var assets = _parts.Where(p => !LibraryDesk.IsStory(p.Item.Unit) && !p.Item.Unit.IsPlayer).ToList();
        if (assets.Count == 0) _list.Children.Add(Ui.Placeholder("보관함에 재료가 없다", "재료 없이도 만들 수 있다. 재료는 뒤에 작품의 재료 메뉴에서 넣는다."));
        foreach (var part in assets)
        {
            var on = _picked.Contains(part.Item.Id);
            var row = Ui.Row(Ui.Bold((on ? "☑ " : "☐ ") + $"{part.Item.Unit.Kind} · {part.Item.Unit.Name}"), Ui.Small(Describe(part)));
            row.Name = "NewAsset-" + part.Item.Unit.Target;
            row.MinHeight = 48;
            row.Click += (_, _) => { if (!_picked.Remove(part.Item.Id)) _picked.Add(part.Item.Id); Build(); };
            _list.Children.Add(row);
        }
    }

    static string Describe(StudioPart part) =>
        $"파일 {part.Item.Count}개 · {LibraryDesk.SizeText(part.Item.Bytes)}" + (part.Source is { } source ? $" · {source.Creator} · {source.Terms}" : "");

    void Make()
    {
        var name = (_name.Text ?? "").Trim();
        if (name.Length == 0) { Fail("작품의 이름을 적는다."); return; }
        if (_story is null) { Fail("원고 하나를 고른다."); return; }
        var parts = _parts.Where(p => p.Item.Id == _story || _picked.Contains(p.Item.Id)).ToList();
        var (project, problem) = _desk.Create(name, parts);
        if (project is null) { Fail(problem ?? "만들지 못했다."); return; }
        Made = project;
        // 이 화면을 걷고 새 작품의 홈으로 간다. 뒤로 가면 목록이다.
        _main?.Back();
        _main?.Go(new ProjectView(_main, project, ProjectTab.Home));
    }

    void Fail(string text)
    {
        _failedName = _name.Text ?? "";
        _problem.Text = text;
        _problem.IsVisible = true;
    }
}

/// <summary>
/// 보관함에 담기 — 이 작품의 원고와 재료를 꾸러미로 묶어 보관함에 둔다. 담아 둔 것은 새 작품을 만들 때 고르거나 다른 작품에 꺼낸다.
/// 담는 것은 복사다. 작품의 것은 그대로다. 원고의 꾸러미에는 원고만 든다 — 연출과 내보낸 대사는 들지 않는다(도메인이 그렇게 묶는다).
/// </summary>
public sealed class StoreView : UserControl
{
    readonly LibraryDesk _desk = new();
    readonly ProjectEntry _project;
    readonly StackPanel _list = new();
    readonly Dictionary<string, string> _results = [];

    internal IReadOnlyDictionary<string, string> Results => _results;

    public StoreView(MainView? main, ProjectEntry project)
    {
        _project = project;
        var back = Ui.Tap("←", "프로젝트 홈으로");
        back.Click += (_, _) => main?.Back();
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        grid.Children.Add(Ui.TopBar(back, Ui.Title("보관함에 담기", project.Name)));
        var scroll = new ScrollViewer { Content = _list };
        Grid.SetRow(scroll, 1); grid.Children.Add(scroll);
        Content = grid;
        Build();
    }

    void Build()
    {
        _list.Children.Clear();
        var read = _desk.In(_project);
        foreach (var problem in read.Problems) _list.Children.Add(Ui.Placeholder("읽지 못했다", problem));
        _list.Children.Add(Ui.Placeholder("담을 것을 누른다", "원고의 꾸러미에는 원고만 든다. 연출은 새 작품에서 배정으로 다시 짓는다."));
        string? kind = null;
        foreach (var unit in read.Items.Where(u => !u.IsPlayer).OrderBy(u => u.Kind == "원고" ? 0 : 1).ThenBy(u => u.Kind, StringComparer.Ordinal).ThenBy(u => u.Name, StringComparer.OrdinalIgnoreCase))
        {
            if (unit.Kind != kind)
            {
                kind = unit.Kind;
                _list.Children.Add(new TextBlock { Text = kind, FontWeight = FontWeight.Bold, FontSize = 13, Margin = new Thickness(14, 12, 14, 4) });
            }
            var result = _results.GetValueOrDefault(unit.Target);
            var row = result is null ? Ui.Row(Ui.Bold(unit.Name)) : Ui.Row(Ui.Bold(unit.Name), Ui.Small(result));
            row.Name = "Store-" + unit.Target;
            row.MinHeight = 48;
            row.Padding = new Thickness(14, 8);
            row.Click += (_, _) =>
            {
                var stored = _desk.Store(_project, unit);
                _results[unit.Target] = stored.Problem ?? "보관함에 담았다";
                Build();
            };
            _list.Children.Add(row);
        }
    }
}
