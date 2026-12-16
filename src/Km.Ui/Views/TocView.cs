using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Km.Ui.Work;
using VnHangul = Vn.Authoring.Text.Hangul;

namespace Km.Ui.Views;

/// <summary>
/// 목차 — 화면 가득 연다 (결정 D11). 맨 위에 「쓰던 곳」을 고정하고, 이름은 자음만 쳐도 찾는다.
/// 장이나 장면의 이름이 맞으면 그 아래를 모두 보인다 (화면 검토 R06). 펴고 접는 단추와 이름은 따로 눌린다.
/// </summary>
public sealed class TocView : UserControl
{
    readonly MainView? _main;
    readonly StorySession _session;
    readonly ProjectPlace _place;
    readonly string? _hereLabel;
    readonly (string Chapter, string Episode)? _here;
    readonly bool _embedded;
    (string Chapter, string Episode) _now;
    readonly Action<string, string> _pick;
    readonly TextBox _query = new() { PlaceholderText = "이름 찾기 — 자음만 쳐도 된다", FontSize = 16, Margin = new Thickness(12, 10) };
    readonly StackPanel _list = new();

    public TocView(MainView? main, StorySession session, ProjectPlace place, (string Chapter, string Episode) now,
        (string Chapter, string Episode)? here, string? hereLabel, Action<string, string> pick, bool embedded = false)
    {
        _main = main; _session = session; _place = place; _now = now; _here = here; _hereLabel = hereLabel; _pick = pick; _embedded = embedded;
        var close = Ui.Tap("✕", "목차 닫기");
        close.Name = "TocClose";
        close.Click += (_, _) => _main?.Back();
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*") };
        // 넓은 화면에서는 대본 옆에 늘 서 있다 — 닫는 단추가 없다.
        grid.Children.Add(embedded ? new Border { Padding = new Thickness(12, 10, 12, 0), Child = Ui.Bold("목차") } : Ui.TopBar(close, Ui.Title("목차", session.Title)));
        Grid.SetRow(_query, 1); grid.Children.Add(_query);
        var scroll = new ScrollViewer { Content = _list };
        Grid.SetRow(scroll, 2); grid.Children.Add(scroll);
        Content = new InputPaneAwareDecorator { Behavior = InputPaneAwareBehavior.Resize, Child = grid };
        _query.TextChanged += (_, _) => Build();
        Build();
    }

    internal void Search(string text) => _query.Text = text;
    internal IReadOnlyList<string> Shown => [.. _list.Children.OfType<Control>().Select(c => c.Tag as string).OfType<string>()];

    void Pick(string chapter, string episode)
    {
        if (!_embedded) _main?.Back();
        _pick(chapter, episode);
    }

    /// <summary>옆의 대본이 다른 에피소드로 갔다. 「지금」 표시를 옮긴다.</summary>
    public void SetNow((string Chapter, string Episode) now)
    {
        _now = now;
        Build();
    }

    void Build()
    {
        var q = (_query.Text ?? "").Trim();
        _list.Children.Clear();
        if (q.Length == 0 && _here is { } here && _hereLabel is not null)
        {
            var pin = Ui.Row(Ui.Bold("↩ 쓰던 곳"), Ui.Small(_hereLabel));
            pin.Name = "TocHere";
            pin.Tag = "here";
            pin.Click += (_, _) => Pick(here.Chapter, here.Episode);
            _list.Children.Add(pin);
        }
        foreach (var chapter in _session.Toc())
        {
            var chapterHit = q.Length > 0 && VnHangul.Matches(chapter.Name, q);
            var scenes = chapter.Scenes.Select(scene =>
            {
                var sceneHit = chapterHit || (q.Length > 0 && VnHangul.Matches(scene.Name, q));
                var episodes = q.Length == 0 || sceneHit ? scene.Episodes : [.. scene.Episodes.Where(e => VnHangul.Matches(e.Title, q) || e.BranchTitles.Any(b => VnHangul.Matches(b, q)))];
                return (scene, episodes, show: q.Length == 0 || sceneHit || episodes.Count > 0);
            }).Where(x => x.show).ToList();
            if (q.Length > 0 && scenes.Count == 0 && !chapterHit) continue;

            var chapterOpen = q.Length > 0 || !_place.Folded.Contains(chapter.ChapterId);
            _list.Children.Add(Header(chapter.Name, chapterOpen, 0, "ch:" + chapter.ChapterId, bold: true, () => Toggle(chapter.ChapterId)));
            if (!chapterOpen) continue;
            foreach (var (scene, episodes, _) in scenes)
            {
                var key = chapter.ChapterId + "/" + scene.SceneId;
                var sceneOpen = q.Length > 0 || !_place.Folded.Contains(key);
                _list.Children.Add(Header(scene.Name, sceneOpen, 18, "sc:" + scene.SceneId, bold: false, () => Toggle(key)));
                if (!sceneOpen) continue;
                foreach (var episode in episodes)
                {
                    var now = episode.ChapterId == _now.Chapter && episode.EpisodeId == _now.Episode;
                    var title = Ui.Bold((episode.Home ? "⌂ " : "") + episode.Title + (now ? "  · 지금" : ""));
                    var row = episode.BranchTitles.Count > 0 ? Ui.Row(title, Ui.Small(string.Join(" · ", episode.BranchTitles.Select(b => "⑂ " + b)))) : Ui.Row(title);
                    row.Padding = new Thickness(62, 12, 14, 12);
                    row.Name = "Ep-" + episode.EpisodeId;
                    row.Tag = "ep:" + episode.EpisodeId;
                    row.Click += (_, _) => Pick(episode.ChapterId, episode.EpisodeId);
                    _list.Children.Add(row);
                }
            }
        }
        if (_list.Children.Count == 0) _list.Children.Add(Ui.Placeholder("맞는 이름이 없다", "장 · 장면 · 에피소드의 이름에서 찾는다."));
    }

    void Toggle(string key)
    {
        if (!_place.Folded.Remove(key)) _place.Folded.Add(key);
        AppState.Save();
        Build();
    }

    static Control Header(string name, bool open, double indent, string tag, bool bold, Action toggle)
    {
        var fold = Ui.Tap(open ? "▼" : "▶", name + (open ? " 접기" : " 펴기"));
        fold.Click += (_, _) => toggle();
        var text = new TextBlock { Text = name, FontWeight = bold ? Avalonia.Media.FontWeight.Bold : Avalonia.Media.FontWeight.Normal, VerticalAlignment = VerticalAlignment.Center, TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(indent, 0, 12, 0) };
        grid.Children.Add(fold);
        Grid.SetColumn(text, 1); grid.Children.Add(text);
        return new Border { BorderThickness = new Thickness(0, 0, 0, 1), BorderBrush = Ui.Line, Child = grid, Tag = tag };
    }
}
