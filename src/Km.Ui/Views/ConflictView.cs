using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Ked.Server.Client;
using Km.Ui.Work;

namespace Km.Ui.Views;

/// <summary>
/// 고르기 — 두 기기에서 다르게 고친 파일 (PLATFORM S5: 덮지 않는다. 둘 다 두고 사람이 고른다).
/// 폴더의 파일은 이 기기의 것 그대로이고 다른 기기의 것은 폴더 밖에 받아 두었다. 어느 쪽을 골라도 버려지는 것이 없다 —
/// 다른 기기의 것은 서버의 지난 시점에, 밀려난 이 기기의 것은 맞춤 기록의 자리에 남는다.
/// 원고 한 줄을 두 기기에서 고치면 거기서 나온 파일까지 여럿이 걸린다. 그래서 한꺼번에 고르기를 먼저 내민다.
/// </summary>
public sealed class ConflictView : UserControl
{
    readonly MainView? _main;
    readonly ProjectEntry _project;
    readonly SyncDesk _sync = SyncDesk.Current;
    readonly StackPanel _list = new();
    string? _notice;
    bool _busy;

    internal string? NoticeText => _notice;
    internal Task Working { get; private set; } = Task.CompletedTask;

    public ConflictView(MainView? main, ProjectEntry project)
    {
        _main = main;
        _project = project;
        var back = Ui.Tap("←", "프로젝트 홈으로");
        back.Click += (_, _) => Leave();
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        grid.Children.Add(Ui.TopBar(back, Ui.Title("고르기", project.Name)));
        var scroll = new ScrollViewer { Content = _list };
        Grid.SetRow(scroll, 1); grid.Children.Add(scroll);
        Content = grid;
        Build();
    }

    /// <summary>자리가 작품의 무엇인지. 고를 때의 길잡이다.</summary>
    internal static string What(string path) => path.Split('/') switch
    {
        [.., var name] when name.StartsWith('.') => "툴의 기록 (원고와 연출에서 나온 것)",
        ["stories", _, "staging", ..] => "연출",
        ["stories", _, "exported", ..] => "내보낸 대사 (원고에서 나온 것)",
        ["stories", ..] => "원고",
        ["game", ..] => "게임 폴더 (원고와 연출에서 나온 것)",
        ["assets", ..] => "재료",
        _ => "작품의 파일",
    };

    void Build()
    {
        _list.Children.Clear();
        var conflicts = _sync.ConflictsOf(_project);
        if (_notice is not null) _list.Children.Add(Ui.Placeholder("고르기", _notice));
        if (conflicts.Count == 0)
        {
            if (_notice is null) _list.Children.Add(Ui.Placeholder("고를 것이 없다", "두 기기에서 다르게 고친 파일이 없다."));
            return;
        }
        _list.Children.Add(Ui.Placeholder($"두 기기에서 다르게 고친 파일 {conflicts.Count}개",
            "덮지 않고 둘 다 두었다. 지금 이 기기에서 보이는 것은 이 기기의 것이다. 어느 쪽을 골라도 다른 쪽은 버려지지 않는다. " +
            "원고와 거기서 나온 파일은 같은 쪽으로 고르는 것이 맞다 — 한꺼번에 고르기를 먼저 권한다."));
        var all = new StackPanel { Margin = new Thickness(14, 0, 14, 8), Spacing = 6 };
        all.Children.Add(Pick("ConflictAllMine", "모두 이 기기의 것으로", null, keepMine: true, bold: true));
        all.Children.Add(Pick("ConflictAllTheirs", $"모두 다른 기기({conflicts[0].Device})의 것으로", null, keepMine: false, bold: true));
        _list.Children.Add(all);

        for (var i = 0; i < conflicts.Count; i++)
        {
            var conflict = conflicts[i];
            var panel = new StackPanel { Margin = new Thickness(14, 8), Spacing = 4 };
            panel.Children.Add(Ui.Bold(What(conflict.Path)));
            panel.Children.Add(Ui.Small(conflict.Path));
            panel.Children.Add(Ui.Small(conflict.Theirs is null
                ? $"{conflict.Device}에서 {conflict.At.ToLocalTime():yyyy-MM-dd HH:mm}에 지웠다"
                : $"{conflict.Device}에서 {conflict.At.ToLocalTime():yyyy-MM-dd HH:mm}에 고쳤다"));
            var buttons = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 6 };
            buttons.Children.Add(Pick($"ConflictMine-{i}", "이 기기의 것", conflict.Path, keepMine: true));
            var theirs = Pick($"ConflictTheirs-{i}", "다른 기기의 것", conflict.Path, keepMine: false);
            Grid.SetColumn(theirs, 1); buttons.Children.Add(theirs);
            panel.Children.Add(buttons);
            _list.Children.Add(new Border { BorderThickness = new Thickness(0, 1, 0, 0), BorderBrush = Ui.Line, Child = panel });
        }
    }

    Button Pick(string name, string text, string? path, bool keepMine, bool bold = false)
    {
        var button = Ui.Tap(text);
        button.Name = name;
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        button.IsEnabled = !_busy;
        if (bold) button.FontWeight = FontWeight.Bold;
        button.Click += (_, _) => { if (!_busy) Working = PickAsync(path, keepMine); };
        return button;
    }

    async Task PickAsync(string? path, bool keepMine)
    {
        _busy = true;
        _notice = _sync.Resolve(_project, path, keepMine) is { } problem ? "고르지 못했다. " + problem : null;
        // 다 골랐으면 바로 맞춘다 — 고른 것이 서버의 머리가 된다.
        if (_notice is null && _sync.ConflictsOf(_project).Count == 0)
        {
            _notice = "고른 대로 맞추는 중이다…";
            Build();
            var result = await _sync.SyncAsync(_project);
            _notice = result switch
            {
                { Outcome: SyncOutcome.Synced } => "고른 대로 맞췄다.",
                { Outcome: SyncOutcome.Conflicts } => "그 사이에 다른 기기가 또 고쳤다. 다시 고른다.",
                null => "골랐다. 로그인하면 맞춘다.",
                _ => "골랐다. 아직 올리지 못했다 — " + SyncDesk.Say(result),
            };
        }
        _busy = false;
        Build();
    }

    /// <summary>프로젝트 홈으로. 고르면서 파일이 바뀌었을 수 있으므로 작품을 다시 읽어 연다.</summary>
    void Leave()
    {
        if (_main is null) return;
        _main.Back();
        if (_main.Current is ProjectView && Workspace.Read(_project.Folder) is { } fresh)
            _main.Replace(new ProjectView(_main, fresh, ProjectTab.Home));
    }
}
