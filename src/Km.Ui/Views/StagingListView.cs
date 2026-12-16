using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Ked.Presentation.Core;
using Km.Ui.Work;

namespace Km.Ui.Views;

/// <summary>
/// 연출 — 줄 목록. 에피소드의 줄을 차례로 보이고 줄마다 종류별 연출의 수와 할 일(다시 볼 것 · 연출 없음)을 단다.
/// 연속 보기를 따로 두지 않고 여기 합쳤다 (결정 D12). 거르거나 찾아도 줄의 번호는 바뀌지 않는다.
/// </summary>
public sealed class StagingListView : UserControl, IChrome, IBackAware, ILeave
{
    readonly ProjectView _owner;
    readonly StorySession _story;
    readonly StagingDesk _desk;
    readonly StagingPlace _state;
    readonly Button _title = new() { Focusable = false, Background = Brushes.Transparent, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(8, 2), MinHeight = 44, Name = "StageListTitle" };
    readonly TextBox _query = new() { PlaceholderText = "글 · 화자에서 찾기", FontSize = 15, Margin = new Thickness(8, 6, 8, 0) };
    readonly StackPanel _filters = new() { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(8, 6) };
    readonly StackPanel _list = new();
    readonly ScrollViewer _scroll = new();
    string? _episode;
    bool _episodes;

    public Control ChromeTitle => _title;
    public IReadOnlyList<Control> ChromeActions => [];
    public string BackName => _episodes ? "줄 목록으로" : "프로젝트 홈으로";

    internal string? Episode => _episode;

    /// <summary>옆에서 다른 줄을 열었다. 그 줄이 든 에피소드로 맞추고 표시를 옮긴다.</summary>
    public void Refresh()
    {
        if (_state.LineId is { } line && _desk.EpisodeOf(line) is { } episode) _episode = episode;
        Build();
    }
    internal IReadOnlyList<string> ShownLines => [.. _list.Children.OfType<Button>().Select(b => b.Name ?? "").Where(n => n.StartsWith("Line-")).Select(n => n[5..])];
    internal void Search(string text) => _query.Text = text;

    public StagingListView(ProjectView owner, StorySession story, StagingDesk desk, StagingPlace state, string? nearLine)
    {
        _owner = owner; _story = story; _desk = desk; _state = state;
        _episode = (nearLine is not null ? desk.EpisodeOf(nearLine) : null) ?? (state.EpisodeId is { } saved && desk.Rows(saved).Count > 0 ? saved : null) ?? desk.FirstEpisodeId;
        _scroll.Content = _list;
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*") };
        grid.Children.Add(_query);
        var filters = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = _filters };
        Grid.SetRow(filters, 1); grid.Children.Add(filters);
        Grid.SetRow(_scroll, 2); grid.Children.Add(_scroll);
        Content = grid;
        _title.Click += (_, _) => { _episodes = !_episodes; Build(); _owner.RefreshTop(); };
        _query.TextChanged += (_, _) => Build();
        _story.Merged += Build;
        Build();
    }

    void Build()
    {
        _list.Children.Clear();
        _filters.Children.Clear();
        if (!_desk.Available || _episode is null)
        {
            _title.Content = Ui.Title("연출", "줄 목록");
            _query.IsVisible = false;
            _list.Children.Add(Ui.Placeholder("연출이 아직 없다", _desk.Problem ?? "이 이야기에는 연출 층이 없다. 연출 층은 PC의 Story Tools에서 처음 만든다."));
            return;
        }
        _title.Content = Ui.Title(_desk.EpisodeTitle(_episode) + (_episodes ? " ▴" : " ▾"), "연출 · 줄 목록");
        _query.IsVisible = !_episodes;
        if (_episodes) { BuildEpisodes(); return; }

        var rows = _desk.Rows(_episode);
        var q = (_query.Text ?? "").Trim();
        foreach (var (key, label, count) in new[]
                 {
                     ("all", "전체", rows.Count),
                     ("review", "다시 볼 것", rows.Count(r => r.Badge is not null)),
                     ("none", "연출 없음", rows.Count(r => r.NoStaging)),
                 })
        {
            var on = _state.Filter == key;
            var chip = new Button
            {
                Name = "Filter-" + key, Focusable = false, Content = $"{label} {count}", FontSize = 12.5, MinHeight = 36, Padding = new Thickness(10, 4),
                FontWeight = on ? FontWeight.Bold : FontWeight.Normal, BorderThickness = new Thickness(1, 1, 1, on ? 3 : 1), BorderBrush = Ui.Line, Background = Brushes.Transparent,
            };
            chip.Click += (_, _) => { _state.Filter = key; Build(); };
            _filters.Children.Add(chip);
        }

        foreach (var row in rows)
        {
            if (_state.Filter == "review" && row.Badge is null) continue;
            if (_state.Filter == "none" && !row.NoStaging) continue;
            if (q.Length > 0 && !row.Body.Contains(q, StringComparison.OrdinalIgnoreCase) && !row.Speaker.Contains(q, StringComparison.OrdinalIgnoreCase)) continue;
            _list.Children.Add(RowOf(row));
        }
        if (_list.Children.Count == 0) _list.Children.Add(Ui.Placeholder("맞는 줄이 없다", "거르기나 찾는 말을 바꾼다."));
    }

    Control RowOf(StagingRow row)
    {
        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        head.Children.Add(new TextBlock { Text = row.Number.ToString(), FontSize = 12, Opacity = 0.6, Width = 22, VerticalAlignment = VerticalAlignment.Center });
        head.Children.Add(new TextBlock { Text = row.Speaker.Length > 0 ? row.Speaker : "지문", FontSize = 12.5, Opacity = 0.75, VerticalAlignment = VerticalAlignment.Center });
        if (row.Badge is { } badge)
            head.Children.Add(new Border
            {
                BorderBrush = Brush.Parse("#B5431C"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(5, 0),
                Child = new TextBlock { Text = badge, FontSize = 11, Foreground = Brush.Parse("#B5431C") },
            });
        var body = new TextBlock { Text = row.Body, FontSize = 15, TextWrapping = TextWrapping.Wrap, MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(30, 0, 0, 0) };
        var counts = new WrapPanel { Margin = new Thickness(30, 0, 0, 0) };
        foreach (var (kind, count) in row.Counts)
            counts.Children.Add(new TextBlock { Text = $"{StagingDesk.KindShort(kind)} {count}", FontSize = 11.5, Foreground = KindPaint.Brush(kind), Margin = new Thickness(0, 0, 10, 0), FontWeight = FontWeight.Bold });
        if (row.NoStaging) counts.Children.Add(new TextBlock { Text = "연출 없음", FontSize = 11.5, Opacity = 0.55 });
        var button = Ui.Row(head, body, counts);
        button.Name = "Line-" + row.LineId;
        button.Padding = new Thickness(10, 8);
        if (row.LineId == _state.LineId) button.BorderThickness = new Thickness(3, 0, 0, 1);
        button.Click += (_, _) => _owner.OpenStagingLine(row.LineId, fromScript: false);
        return button;
    }

    void BuildEpisodes()
    {
        foreach (var scene in _desk.Scenes())
        {
            _list.Children.Add(new TextBlock { Text = $"{scene.Chapter} › {scene.Scene}", Classes = { "small" }, Margin = new Thickness(14, 12, 14, 4) });
            foreach (var episode in scene.Episodes)
            {
                var title = Ui.Bold(episode.Title + (episode.EpisodeId == _episode ? "  · 지금" : ""));
                var row = Ui.Row(title, Ui.Small($"{episode.Lines}줄" + (episode.Review > 0 ? $" · 다시 볼 것 {episode.Review}" : "")));
                row.Name = "StageEp-" + episode.EpisodeId;
                row.Click += (_, _) => { _episode = episode.EpisodeId; _state.EpisodeId = _episode; _episodes = false; Build(); _owner.RefreshTop(); _scroll.Offset = default; };
                _list.Children.Add(row);
            }
        }
    }

    public bool HandleBack()
    {
        if (!_episodes) return false;
        _episodes = false;
        Build();
        return true;
    }

    public void OnLeave()
    {
        _story.Merged -= Build;
        _state.EpisodeId = _episode;
        AppState.Save();
    }
}
