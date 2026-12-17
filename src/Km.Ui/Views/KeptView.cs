using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Ked.Server.Client;
using Km.Ui.Work;

namespace Km.Ui.Views;

/// <summary>
/// 밀려난 것 — 두 기기에서 다르게 고친 파일을 고를 때 고르지 않은 쪽 (PLATFORM S5: 덮지 않는다). 내용을 보고 되찾는다.
/// 되찾기는 바꿔 놓기다: 폴더의 지금 것이 밀려난 것이 되고, 밀려나 있던 것이 폴더에 선다. 그래서 되찾기도 되돌릴 수 있다.
/// 한꺼번에 고른 것은 한 묶음으로 선다. 원고와 거기서 나온 파일을 따로 되찾으면 서로 맞지 않으므로 묶음째 되찾기를 먼저 내민다.
/// </summary>
public sealed class KeptView : UserControl
{
    readonly MainView? _main;
    readonly ProjectEntry _project;
    readonly SyncDesk _sync = SyncDesk.Current;
    readonly StackPanel _list = new();
    readonly HashSet<KeptFile> _peeked = [];
    string? _notice;
    bool _changed;
    bool _confirming;

    internal string? NoticeText => _notice;

    public KeptView(MainView? main, ProjectEntry project)
    {
        _main = main;
        _project = project;
        var back = Ui.Tap("←", "프로젝트 홈으로");
        back.Name = "KeptBack";
        back.Click += (_, _) => Leave();
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        grid.Children.Add(Ui.TopBar(back, Ui.Title("밀려난 것", project.Name)));
        var scroll = new ScrollViewer { Content = _list };
        Grid.SetRow(scroll, 1); grid.Children.Add(scroll);
        Content = grid;
        Build();
    }

    static string Whose(KeptFile kept) => kept.Device is null ? "이 기기에 있던 것" : $"{kept.Device}의 것";

    void Build()
    {
        _list.Children.Clear();
        var kept = _sync.KeptOf(_project);
        if (_notice is not null) _list.Children.Add(Ui.Placeholder("밀려난 것", _notice));
        if (kept.Count == 0)
        {
            _list.Children.Add(Ui.Placeholder("밀려난 것이 없다", "두 기기에서 다르게 고친 파일을 고르면, 고르지 않은 쪽이 여기에 남는다."));
            return;
        }
        _list.Children.Add(Ui.Placeholder($"고르지 않은 쪽 {kept.Count}개",
            "되찾으면 지금 있는 것과 바꿔 놓는다 — 지금 것이 밀려난 것이 되므로 다시 되돌릴 수 있다. 되찾은 것은 다음에 서버에 올라간다. " +
            "함께 고른 것은 묶음째 되찾는 것이 맞다."));

        var groups = kept.GroupBy(file => file.At).ToList();
        for (var g = 0; g < groups.Count; g++)
        {
            var group = groups[g].OrderBy(file => ConflictView.Rank(file.Path)).ThenBy(file => file.Path, StringComparer.Ordinal).ToList();
            var head = new StackPanel { Margin = new Thickness(14, 12, 14, 4), Spacing = 6 };
            head.Children.Add(Ui.Bold($"{groups[g].Key.ToLocalTime():yyyy-MM-dd HH:mm}에 밀려난 것 {group.Count}개"));
            if (group.Count > 1) head.Children.Add(Act($"KeptRestoreGroup-{g}", "이 묶음 모두 되찾기", () => Restore(group), bold: true));
            _list.Children.Add(new Border { BorderThickness = new Thickness(0, 1, 0, 0), BorderBrush = Ui.Line, Child = head });

            for (var i = 0; i < group.Count; i++)
            {
                var file = group[i];
                var panel = new StackPanel { Margin = new Thickness(14, 6), Spacing = 4 };
                panel.Children.Add(Ui.Bold(ConflictView.What(file.Path)));
                panel.Children.Add(Ui.Small(file.Path));
                panel.Children.Add(Ui.Small($"{Whose(file)} · {LibraryDesk.SizeText(file.Size)}"));
                var buttons = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 6 };
                buttons.Children.Add(Act($"KeptPeek-{g}-{i}", _peeked.Contains(file) ? "내용 접기" : "내용 보기", () => { if (!_peeked.Remove(file)) _peeked.Add(file); Build(); }));
                var restore = Act($"KeptRestore-{g}-{i}", "되찾기", () => Restore([file]));
                Grid.SetColumn(restore, 1); buttons.Children.Add(restore);
                panel.Children.Add(buttons);
                if (_peeked.Contains(file)) panel.Children.Add(PeekPanel.Build(_sync.PeekKept(_project, file), "지금 폴더의 것", "밀려난 것"));
                _list.Children.Add(panel);
            }
        }

        var forget = Act("KeptForget", _confirming ? "정말 비운다 — 비운 것은 되찾지 못한다" : "모두 비우기", () =>
        {
            if (!_confirming) { _confirming = true; Build(); return; }
            _sync.ForgetKept(_project);
            (_confirming, _notice) = (false, "밀려난 것을 모두 비웠다.");
            Build();
        });
        forget.Margin = new Thickness(14, 16, 14, 16);
        _list.Children.Add(forget);
    }

    void Restore(IReadOnlyList<KeptFile> files)
    {
        var problem = _sync.Restore(_project, files);
        _changed = true;
        _confirming = false;
        _notice = problem is null
            ? $"{files.Count}개를 되찾았다. 그 자리에 있던 것은 밀려난 것으로 바꿔 놓았다. 조금 뒤에 서버에 올라간다."
            : "되찾지 못한 것이 있다. " + problem;
        Build();
    }

    Button Act(string name, string text, Action act, bool bold = false)
    {
        var button = Ui.Tap(text);
        button.Name = name;
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        if (bold) button.FontWeight = FontWeight.Bold;
        button.Click += (_, _) => act();
        return button;
    }

    /// <summary>프로젝트 홈으로. 되찾으면서 파일이 바뀌었으면 작품을 다시 읽어 연다.</summary>
    void Leave()
    {
        if (_main is null) return;
        _main.Back();
        if (_changed && _main.Current is ProjectView && Workspace.Read(_project.Folder) is { } fresh)
            _main.Replace(new ProjectView(_main, fresh, ProjectTab.Home));
    }
}
