using Avalonia;
using Avalonia.Controls;
using Km.Ui.Work;
using VnHangul = Vn.Authoring.Text.Hangul;

namespace Km.Ui.Views;

/// <summary>
/// 화자 고르기 — 전체 화자. 「지문」을 맨 위에 고정하고 자음만 쳐서 찾는다 (화면 검토 R05).
/// 목록에 없는 이름도 그대로 쓸 수 있고, 그런 이름은 「대본에만 있는 이름」으로 모인다.
/// </summary>
public sealed class SpeakerPickView : UserControl
{
    readonly MainView? _main;
    readonly StorySession _session;
    readonly IReadOnlyList<string> _recent;
    readonly string _current;
    readonly Action<string> _pick;
    readonly TextBox _query = new() { PlaceholderText = "이름 — 자음만 쳐도 된다", FontSize = 16, Margin = new Thickness(12, 10) };
    readonly StackPanel _list = new();

    public SpeakerPickView(MainView? main, StorySession session, IReadOnlyList<string> recent, string current, string where, Action<string> pick)
    {
        _main = main; _session = session; _recent = recent; _current = current; _pick = pick;
        var close = Ui.Tap("✕", "닫기");
        close.Click += (_, _) => _main?.Back();
        var narration = Ui.Row(Ui.Bold("지문 — 화자 없음" + (current.Length == 0 ? "  · 지금" : "")));
        narration.Name = "SpeakerNarration";
        narration.Click += (_, _) => Pick("");
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*") };
        grid.Children.Add(Ui.TopBar(close, Ui.Title("화자 고르기", where)));
        Grid.SetRow(_query, 1); grid.Children.Add(_query);
        Grid.SetRow(narration, 2); grid.Children.Add(narration);
        var scroll = new ScrollViewer { Content = _list };
        Grid.SetRow(scroll, 3); grid.Children.Add(scroll);
        Content = new InputPaneAwareDecorator { Behavior = InputPaneAwareBehavior.Resize, Child = grid };
        _query.TextChanged += (_, _) => Build();
        Build();
    }

    internal void Search(string text) => _query.Text = text;

    void Pick(string name)
    {
        _main?.Back();
        _pick(name);
    }

    void Build()
    {
        var q = (_query.Text ?? "").Trim();
        _list.Children.Clear();
        var registered = _session.Speakers;
        var unlisted = _session.UnlistedSpeakerNames;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        void Add(string name, string? tag)
        {
            if (!seen.Add(name) || (q.Length > 0 && !VnHangul.Matches(name, q))) return;
            var note = name == _current ? "지금" : tag;
            var row = note is null ? Ui.Row(Ui.Bold(name)) : Ui.Row(Ui.Bold(name), Ui.Small(note));
            row.Name = "Speaker-" + name;
            row.Click += (_, _) => Pick(name);
            _list.Children.Add(row);
        }
        foreach (var name in _recent.Where(n => registered.Contains(n) || unlisted.Contains(n))) Add(name, "최근");
        foreach (var name in registered) Add(name, null);
        foreach (var name in unlisted) Add(name, "대본에만 있는 이름");
        if (q.Length > 0 && !registered.Contains(q) && !unlisted.Contains(q))
        {
            var free = Ui.Row(Ui.Bold($"「{q}」 그대로 쓰기"), Ui.Small("대본에만 있는 이름"));
            free.Name = "SpeakerFree";
            free.Click += (_, _) => Pick(q);
            _list.Children.Add(free);
        }
    }
}
