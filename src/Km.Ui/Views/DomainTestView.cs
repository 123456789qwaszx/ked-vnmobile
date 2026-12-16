using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Km.Ui.Domain;

namespace Km.Ui.Views;

/// <summary>
/// P3 — 들여온 도메인을 폰에서 돌려 본다. 견본의 대사가 목록으로 보이고, 한 줄을 고쳐 저장한 것이
/// 다시 열어도 남는지가 완료 기준이다. 걸린 시간을 같이 적는다(합치기를 언제 할지 정하는 데 쓴다).
/// </summary>
public sealed class DomainTestView : UserControl
{
    readonly MainView? _main;
    readonly DomainProbe _probe = new();
    readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, FontSize = 13, Margin = new Thickness(12, 8) };
    readonly ListBox _list = new();
    readonly TextBox _edit = new() { TextWrapping = TextWrapping.Wrap, AcceptsReturn = false, FontSize = 16, PlaceholderText = "목록에서 줄을 누른다" };
    readonly Button _save = new() { Content = "저장하고 합치기", Classes = { "tap" }, IsEnabled = false };
    readonly List<string> _log = [];
    IReadOnlyList<DomainLine> _lines = [];
    DomainLine? _picked;
    bool _busy;

    static string LastFile => Path.Combine(AppInfo.DataDir, "p3-last.txt");

    internal IReadOnlyList<DomainLine> Lines => _lines;
    internal IReadOnlyList<string> Log => _log;
    internal Task? Running { get; private set; }

    public DomainTestView() : this(null) { }

    public DomainTestView(MainView? main)
    {
        _main = main;
        var back = new Button { Content = "←", Classes = { "tap" } };
        back.Click += (_, _) => _main?.Back();
        var reopen = new Button { Content = "다시 열기", Classes = { "tap" } };
        reopen.Click += (_, _) => Run(() => OpenAsync(fresh: false, "다시 열기"));
        var copy = new Button { Content = "결과 복사", Classes = { "tap" } };
        copy.Click += async (_, _) => { await Clipboards.SetAsync(this, Report()); Note("결과를 복사했다. 채팅에 붙인다."); };
        var fresh = new Button { Content = "견본 처음으로", Classes = { "tap" } };
        fresh.Click += (_, _) => Run(async () => { try { File.Delete(LastFile); } catch { } await OpenAsync(fresh: true, "견본을 처음으로 돌림"); });
        _save.Click += (_, _) => Run(SaveAsync);
        _list.SelectionChanged += (_, _) =>
        {
            if (_list.SelectedIndex < 0 || _list.SelectedIndex >= _lines.Count) return;
            _picked = _lines[_list.SelectedIndex];
            _edit.Text = _picked.Text;
            _save.IsEnabled = !_busy;
        };

        var top = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"), ColumnSpacing = 4, Margin = new Thickness(4, 2) };
        top.Children.Add(back);
        var title = new TextBlock { Text = "P3 도메인", FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0) };
        Grid.SetColumn(title, 1); top.Children.Add(title);
        Grid.SetColumn(reopen, 2); top.Children.Add(reopen);
        Grid.SetColumn(copy, 3); top.Children.Add(copy);

        var bottom = new StackPanel { Spacing = 6, Margin = new Thickness(10, 6) };
        bottom.Children.Add(_edit);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        buttons.Children.Add(_save);
        buttons.Children.Add(fresh);
        bottom.Children.Add(buttons);

        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto") };
        grid.Children.Add(top);
        Grid.SetRow(_status, 1); grid.Children.Add(_status);
        Grid.SetRow(_list, 2); grid.Children.Add(_list);
        Grid.SetRow(bottom, 3); grid.Children.Add(bottom);
        Content = new InputPaneAwareDecorator { Behavior = InputPaneAwareBehavior.Resize, Child = grid };

        Run(() => OpenAsync(fresh: false, "열기"));
    }

    void Run(Func<Task> work)
    {
        if (_busy) return;
        _busy = true;
        _save.IsEnabled = false;
        Running = Guarded(work);
    }

    async Task Guarded(Func<Task> work)
    {
        try { await work(); }
        catch (Exception e)
        {
            Note("실패: " + e.GetType().Name + " — " + e.Message);
            CrashLog.Write("P3", e);
        }
        finally
        {
            _busy = false;
            _save.IsEnabled = _picked is not null;
        }
    }

    async Task OpenAsync(bool fresh, string what)
    {
        _status.Text = "여는 중…";
        var extractMs = await Task.Run(() => DomainProbe.ExtractSample(fresh));
        var open = await Task.Run(_probe.Open);
        _lines = open.Lines;
        _picked = null;
        _edit.Text = "";
        _list.ItemsSource = _lines.Select(Row).ToList();
        var badges = _lines.Count(l => l.Badge is not null);
        Note($"{what}: 「{open.Name}」 · 장 {open.Chapters} · 에피소드 {open.Episodes} · 줄 {_lines.Count} · 다시 볼 것 {badges}" +
             $" · 풀기 {extractMs}ms · 읽기 {open.LoadMs}ms · 연출 읽고 합치기 {open.ReviewMs}ms" +
             (open.ReviewProblem is { } p ? " · 연출 쪽 문제: " + p : ""));
        CheckLast();
    }

    async Task SaveAsync()
    {
        if (_picked is not { } line) return;
        var text = _edit.Text ?? "";
        if (text == line.Text) { Note("바뀐 것이 없다."); return; }
        _status.Text = "저장하는 중…";
        var saved = await Task.Run(() => _probe.SaveLine(line, text));
        File.WriteAllText(LastFile, line.LineId + "\n" + text);
        Note($"저장: {line.EpisodeTitle} {line.Number}번째 줄({line.LineId}) · 저장 {saved.SaveMs}ms · 내보내기 {saved.ExportMs}ms · 게임 폴더로 {saved.DeliverMs}ms · 합치기 {saved.ComposeMs}ms" +
             $" · 합치기: {(saved.ComposeMessage ?? "연출 층이 없다")}" + (saved.ExportNotice is { } n ? " · 내보내기 알림: " + n : ""));
        await OpenAsync(fresh: false, "저장 뒤 다시 열기");
    }

    /// <summary>마지막으로 고친 줄이 디스크에서 다시 읽은 것과 같은지. 앱을 껐다 켠 뒤에도 본다.</summary>
    void CheckLast()
    {
        try
        {
            if (!File.Exists(LastFile)) return;
            var parts = File.ReadAllText(LastFile).Split('\n', 2);
            if (parts.Length < 2) return;
            var now = _lines.FirstOrDefault(l => l.LineId == parts[0]);
            Note(now is null ? $"마지막으로 고친 줄({parts[0]})을 찾지 못했다."
                : now.Text == parts[1] ? $"마지막으로 고친 줄({parts[0]})이 다시 열어도 남아 있다: 「{now.Text}」" + (now.Badge is { } b ? $" · 딱지 {b}" : "")
                : $"마지막으로 고친 줄({parts[0]})이 남아 있지 않다. 지금: 「{now.Text}」");
        }
        catch (Exception e) { Note("마지막으로 고친 줄을 견주지 못했다: " + e.Message); }
    }

    static Control Row(DomainLine line)
    {
        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        head.Children.Add(new TextBlock { Text = $"{line.EpisodeTitle} · {line.Number}", Classes = { "small" } });
        if (line.Speaker.Length > 0) head.Children.Add(new TextBlock { Text = line.Speaker, FontSize = 12, FontWeight = FontWeight.Bold });
        if (line.Badge is { } badge) head.Children.Add(new TextBlock { Text = badge, FontSize = 11, Foreground = Brush.Parse("#B5431C") });
        var panel = new StackPanel { Spacing = 2 };
        panel.Children.Add(head);
        panel.Children.Add(new TextBlock { Text = line.Text, TextWrapping = TextWrapping.Wrap, FontSize = 15 });
        return panel;
    }

    void Note(string text)
    {
        _log.Add($"{DateTime.Now:HH:mm:ss} {text}");
        _status.Text = text;
    }

    internal string Report()
    {
        var sb = new StringBuilder();
        sb.AppendLine("KED 모바일 P3 도메인 — 결과");
        sb.AppendLine(AppInfo.Summary);
        sb.AppendLine("저장 자리: " + DomainProbe.SampleRoot);
        sb.AppendLine();
        foreach (var l in _log) sb.AppendLine(l);
        return sb.ToString();
    }
}
