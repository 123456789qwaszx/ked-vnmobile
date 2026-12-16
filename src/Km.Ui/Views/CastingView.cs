using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Kl.Core;
using Km.Ui.Work;
using VnHangul = Vn.Authoring.Text.Hangul;

namespace Km.Ui.Views;

/// <summary>
/// 배정 — 화자마다 인물의 그림을, 장면마다 배경과 음악을 고른다 (PLAN M4). 배정표는 PC의 런처가 쓰는 것과 같은 파일이다(casting.json).
/// 「연출 초안 넣기」는 배정대로 첫 연출을 지어 연출 층과 게임 폴더에 합친다 — 화자가 바뀔 때 인물을 세우고, 장면의 첫 대사에 배경과 음악을 건다.
/// 손으로 지은 연출이 있는 작품에는 초안을 덮지 않는다(도메인이 지킨다). 그때는 배정만 저장한다.
/// </summary>
public sealed class CastingView : UserControl, IChrome, ILeave
{
    readonly ProjectView _owner;
    readonly ProjectEntry _project;
    readonly StoryEntry _story;
    readonly CastingDesk _desk = new();
    readonly StackPanel _list = new();
    readonly Border _notice = new() { IsVisible = false, Padding = new Thickness(12, 6), BorderThickness = new Thickness(3, 0, 0, 0), BorderBrush = Brush.Parse("#B5431C") };
    readonly Button _save = Ui.Tap("배정 저장"), _draft = Ui.Tap("저장하고 연출 초안 넣기");
    readonly CheckBox _reviewed = new() { Content = "앞의 배정에서 이어지지 않은 것을 확인했다", IsVisible = false, Margin = new Thickness(12, 4) };
    readonly StackPanel _title = Ui.Title("배정");
    CastingPlan? _plan;
    Dictionary<string, CastingOption> _picked = [];
    bool _changed;

    public Control ChromeTitle => _title;
    public IReadOnlyList<Control> ChromeActions => [];
    public string BackName => "프로젝트 홈으로";

    internal Task Loading { get; private set; }
    internal CastingPlan? Plan => _plan;
    internal IReadOnlyDictionary<string, CastingOption> Picked => _picked;
    internal string? NoticeText => _notice.IsVisible ? (_notice.Child as TextBlock)?.Text : null;
    internal void Pick(string key, CastingOption? option) => Choose(key, option);

    public CastingView(ProjectView owner, ProjectEntry project, StoryEntry story)
    {
        _owner = owner; _project = project; _story = story;
        (_save.Name, _draft.Name) = ("CastSave", "CastDraft");
        _save.Click += (_, _) => Save(draft: false);
        _draft.Click += (_, _) => Save(draft: true);
        var buttons = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 6, Margin = new Thickness(8, 6) };
        _save.HorizontalAlignment = _draft.HorizontalAlignment = HorizontalAlignment.Stretch;
        buttons.Children.Add(_save);
        Grid.SetColumn(_draft, 1); buttons.Children.Add(_draft);
        var bottom = new StackPanel();
        bottom.Children.Add(_reviewed);
        bottom.Children.Add(buttons);

        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        grid.Children.Add(_notice);
        var scroll = new ScrollViewer { Content = _list };
        Grid.SetRow(scroll, 1); grid.Children.Add(scroll);
        var foot = new Border { BorderThickness = new Thickness(0, 1, 0, 0), BorderBrush = Ui.Line, Child = bottom };
        Grid.SetRow(foot, 2); grid.Children.Add(foot);
        Content = grid;
        _list.Children.Add(Ui.Placeholder("배정을 읽는 중", "쓰던 글이 있으면 먼저 저장하고 내보낸다."));
        Loading = LoadAsync(keepPicks: false);
    }

    /// <summary>배정은 저장된 원고와 내보낸 대사를 본다. 쓰던 글이 있으면 먼저 내보낸다.</summary>
    async Task LoadAsync(bool keepPicks)
    {
        if (_owner.Session is { } session)
        {
            await session.SettleAsync();
            if (session.Dirty) await session.MergeAsync();
        }
        var (plan, problem) = _desk.Load(_project.Folder, _story.Name);
        _plan = plan;
        if (plan is null)
        {
            _list.Children.Clear();
            _list.Children.Add(Ui.Placeholder("배정을 열지 못했다", problem ?? "까닭을 알 수 없다."));
            _save.IsEnabled = _draft.IsEnabled = false;
            return;
        }
        if (!keepPicks)
        {
            _picked = CastingDesk.Rows(plan).Where(r => r.Picked is not null).ToDictionary(r => r.Field.Key, r => r.Picked!);
            _changed = false;
        }
        Build();
    }

    void Build()
    {
        if (_plan is not { } plan) return;
        _list.Children.Clear();

        var state = new StackPanel { Margin = new Thickness(14, 10), Spacing = 4 };
        state.Children.Add(Ui.Bold(CastingDesk.StateText(plan.State) + (_changed ? " · 고친 것을 아직 저장하지 않았다" : "")));
        if (!plan.HasDialogue) state.Children.Add(Ui.Small("내보낸 대사가 아직 없다. 대본에서 한 줄이라도 쓰면 생긴다. 그 전에는 배정만 저장한다."));
        foreach (var warning in plan.Warnings.Take(4)) state.Children.Add(Ui.Small("· " + warning));
        if (plan.Warnings.Count > 4) state.Children.Add(Ui.Small($"· 그 밖에 {plan.Warnings.Count - 4}개"));
        _list.Children.Add(state);

        var rows = CastingDesk.Rows(plan, _picked);
        var saved = CastingDesk.Rows(plan).ToDictionary(r => r.Field.Key);
        Section("인물", "화자마다 세울 그림. 표정은 연출에서 바꾼다.");
        foreach (var row in rows.Where(r => r.Field.Kind == CastingKind.Portrait)) _list.Children.Add(RowOf(row, row.Field.Label, saved));
        Section("장면", "장면마다의 배경과 음악. 그 장면의 첫 대사에 걸린다.");
        foreach (var row in rows.Where(r => r.Field.Kind != CastingKind.Portrait))
            _list.Children.Add(RowOf(row, $"{row.Field.Label} · {CastingDesk.KindText(row.Field.Kind)}", saved));

        _reviewed.IsVisible = plan.NeedsReview;
        _save.IsEnabled = true;
        _draft.IsEnabled = plan.HasDialogue && CastingDesk.CanCompose;
    }

    void Section(string title, string sub)
    {
        var head = new StackPanel { Margin = new Thickness(14, 14, 14, 4) };
        head.Children.Add(new TextBlock { Text = title, FontWeight = FontWeight.Bold, FontSize = 13 });
        head.Children.Add(Ui.Small(sub));
        _list.Children.Add(head);
    }

    Control RowOf(CastingRow row, string label, IReadOnlyDictionary<string, CastingRow> saved)
    {
        var missing = row.Picked is null && !_changed ? saved.GetValueOrDefault(row.Field.Key)?.Missing : null;
        var value = row.Picked is { } option ? _plan!.Describe(option)
            : missing is not null ? "재료가 없어졌다 · " + missing
            : "고르지 않았다";
        var text = Ui.Small(value);
        if (row.Picked is null) text.Opacity = 0.5;
        if (missing is not null) text.Foreground = Brush.Parse("#B5431C");
        var button = Ui.Row(Ui.Bold(label), text);
        button.Name = "Cast-" + row.Field.Key;
        button.Click += (_, _) => OpenPicker(row.Field, label);
        return button;
    }

    // ── 고르기 ──
    void OpenPicker(CastingField field, string label)
    {
        if (_plan is not { } plan) return;
        var options = CastingDesk.OptionsFor(plan, field);
        var query = new TextBox { PlaceholderText = "이름 찾기", FontSize = 15, Margin = new Thickness(12, 4), Name = "CastQuery", IsVisible = options.Count > 8 };
        var list = new StackPanel();
        void Fill()
        {
            list.Children.Clear();
            var none = Ui.Row(Ui.Bold("고르지 않는다"));
            none.Name = "CastNone";
            none.MinHeight = 48;
            none.Click += (_, _) => { _owner.CloseSheet(); Choose(field.Key, null); };
            list.Children.Add(none);
            var q = (query.Text ?? "").Trim();
            var index = 0;
            foreach (var option in options)
            {
                if (q.Length > 0 && !VnHangul.Matches(option.Label, q) && !option.Label.Contains(q, StringComparison.OrdinalIgnoreCase)) continue;
                var on = _picked.GetValueOrDefault(field.Key) == option;
                var line = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 10 };
                if (Thumb(option) is { } thumb) line.Children.Add(thumb);
                var name = new TextBlock { Text = plan.Describe(option) + (on ? "  · 지금" : ""), FontWeight = on ? FontWeight.Bold : FontWeight.Normal, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(name, 1); line.Children.Add(name);
                var pick = Ui.Row(line);
                pick.Name = "CastOption-" + index++;
                pick.MinHeight = 48;
                pick.Padding = new Thickness(14, 6);
                pick.Click += (_, _) => { _owner.CloseSheet(); Choose(field.Key, option); };
                list.Children.Add(pick);
            }
            if (options.Count == 0)
                list.Children.Add(Ui.Placeholder("고를 재료가 없다", field.Kind switch
                {
                    CastingKind.Portrait => "재료의 인물에 그림을 넣는다(assets/portraits/<인물>/<옷>/<표정>.png).",
                    CastingKind.Background => "재료의 배경에 그림을 넣는다(assets/backgrounds/<이름>.png).",
                    _ => "재료의 소리에 음악을 넣는다(assets/audio/<이름>.wav).",
                }));
        }
        query.TextChanged += (_, _) => Fill();
        Fill();
        var panel = new StackPanel();
        panel.Children.Add(query);
        panel.Children.Add(list);
        _owner.OpenSheet($"{label} — {CastingDesk.KindText(field.Kind)}", panel);
    }

    /// <summary>그림의 작은 보기. 음악에는 없다. 읽지 못하면 없이 간다.</summary>
    Control? Thumb(CastingOption option)
    {
        if (option.Kind == CastingKind.Music || option.Package is not null) return null;
        try
        {
            using var stream = File.OpenRead(Path.Combine(_project.Folder, option.Path.Replace('/', Path.DirectorySeparatorChar)));
            if (option.Kind == CastingKind.Background)
                return new Image { Source = Bitmap.DecodeToHeight(stream, 96), Width = 72, Height = 48, Stretch = Stretch.UniformToFill };
            // 인물의 그림은 길다. 위쪽(얼굴)만 보인다.
            var image = new Image { Source = Bitmap.DecodeToWidth(stream, 144), Width = 72, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Top };
            return new Border { Width = 48, Height = 48, ClipToBounds = true, Child = new Panel { Width = 72, Margin = new Thickness(-12, 0, 0, 0), Children = { image } } };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    void Choose(string key, CastingOption? option)
    {
        if (option is null) _picked.Remove(key);
        else _picked[key] = option;
        _changed = true;
        HideNotice();
        Build();
    }

    // ── 저장 ──
    void Save(bool draft)
    {
        if (_plan is not { } plan) return;
        if (plan.NeedsReview && _reviewed.IsChecked != true)
        {
            ShowNotice("앞의 배정에서 이어지지 않은 것이 있다. 위의 알림을 보고 아래의 확인을 누른 뒤 저장한다.");
            return;
        }
        var result = _desk.Save(plan, _picked, draft, confirmReview: plan.NeedsReview);
        if (result.Problem is { } problem)
        {
            ShowNotice((draft ? "연출 초안을 넣지 못했다. 배정도 저장하지 않았다. " : "배정을 저장하지 못했다. ") + problem);
            return;
        }
        _changed = false;
        if (draft) _owner.ReopenStory();   // 연출 원고가 통째로 바뀌었다
        Loading = LoadAsync(keepPicks: false);
        ShowNotice(draft ? $"배정을 저장하고 연출 초안을 넣었다 · 장면 {result.Scenes}개. 연출 메뉴에서 고친다." : "배정을 저장했다. 연출에는 아직 들어가지 않았다.");
    }

    void ShowNotice(string text)
    {
        _notice.Child = new TextBlock { Text = text, FontSize = 13, TextWrapping = TextWrapping.Wrap };
        _notice.IsVisible = true;
    }

    void HideNotice() => _notice.IsVisible = false;

    public void OnLeave() { }
}
