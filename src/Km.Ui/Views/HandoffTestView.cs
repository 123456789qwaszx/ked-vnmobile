using System.Diagnostics;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Km.Ui.Domain;
using Km.Ui.Handoff;

namespace Km.Ui.Views;

/// <summary>
/// P4 — 편집 앱이 견본과 「이 줄의 이 시각」을 Player 앱에 넘긴다. Player가 Android용으로 지어지기 전에는
/// 받는 쪽 흉내 앱(Km.PlayerStub)에 넘겨 본다. 넘기고 돌아오기, 화면을 나눠 넘기기, 받는 앱을 끈 뒤 다시 넘기기.
/// </summary>
public sealed class HandoffTestView : UserControl
{
    const string LineId = "line:db01_024";
    readonly TextBox _target = new() { Text = Handoff.Handoff.DefaultTarget, FontSize = 14 };
    readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, FontSize = 13 };
    readonly List<string> _log = [];
    int _revision;
    bool _busy;

    internal IReadOnlyList<string> Log => _log;
    internal Task? Running { get; private set; }

    public HandoffTestView() : this(null) { }

    public HandoffTestView(MainView? main)
    {
        var back = new Button { Content = "← 첫 화면", Classes = { "tap" } };
        back.Click += (_, _) => main?.Back();
        var list = new StackPanel { Margin = new Thickness(14), Spacing = 10 };
        list.Children.Add(back);
        list.Children.Add(new TextBlock { Text = "P4 넘기기", FontSize = 20, FontWeight = FontWeight.Bold });
        list.Children.Add(new TextBlock
        {
            Classes = { "small" }, TextWrapping = TextWrapping.Wrap,
            Text = "견본에서 Player가 읽는 것(ked-project.json · game · assets)을 묶어 받는 앱에 넘긴다. 받는 앱의 이름을 아래에 적는다. " +
                   "Unity Player가 준비되기 전에는 같은 릴리스의 「Player 흉내」 앱을 깔아 그리로 넘긴다."
        });
        list.Children.Add(_target);
        foreach (var (label, preview, adjacent) in new[]
                 {
                     ("◉ 이 시각 확인으로 넘기기 (0.40초)", true, false),
                     ("▶ 이 줄부터 재생으로 넘기기", false, false),
                     ("◫ 옆에 띄워 넘기기 (화면을 나눴을 때)", true, true),
                 })
        {
            var button = new Button { Content = label, Classes = { "tap" }, HorizontalAlignment = HorizontalAlignment.Stretch };
            button.Click += (_, _) => { if (!_busy) Running = SendAsync(preview, adjacent); };
            list.Children.Add(button);
        }
        var copy = new Button { Content = "결과 복사", Classes = { "tap" } };
        copy.Click += async (_, _) => { await Clipboards.SetAsync(this, Report()); Note("결과를 복사했다. 채팅에 붙인다."); };
        list.Children.Add(copy);
        list.Children.Add(_status);
        Content = new ScrollViewer { Content = list };
        Note(Handoff.Handoff.Sender is null ? "이 기기에서는 넘길 수 없다 (PC 창). 묶기까지만 한다." : "넘길 준비가 됐다.");
    }

    async Task SendAsync(bool preview, bool adjacent)
    {
        _busy = true;
        try
        {
            var watch = Stopwatch.StartNew();
            var zip = Path.Combine(Path.GetTempPath(), "handoff", "sample-project.zip");
            var (bytes, files) = await Task.Run(() =>
            {
                DomainProbe.ExtractSample(fresh: false);
                return Handoff.Handoff.Pack(DomainProbe.SampleRoot, zip);
            });
            var packMs = watch.ElapsedMilliseconds;
            var request = new HandoffRequest { Project = "sample-project", Revision = ++_revision, Story = DomainProbe.StoryName };
            if (preview) { request.PreviewLine = LineId; request.AtUs = 400_000; }
            else request.Line = LineId;
            Note($"요청 {request.Revision}: {(adjacent ? "옆에 띄워 " : "")}{(preview ? "이 시각 확인" : "이 줄부터 재생")} · 묶음 {files}개 {bytes / 1024}KB · 묶기 {packMs}ms");

            if (Handoff.Handoff.Sender is not { } sender)
            {
                Note("넘기지 않았다: 이 기기에는 넘기는 길이 없다.");
                return;
            }
            watch.Restart();
            var outcome = await sender.SendAsync((_target.Text ?? "").Trim(), zip, request, adjacent);
            if (!outcome.Sent) { Note("넘기지 못했다: " + outcome.Problem); return; }
            if (adjacent) { Note("옆에 띄웠다. 답은 받지 않는다. 받는 앱의 화면에 요청이 보이는지 본다."); return; }
            if (outcome.Reply is not { } reply) { Note($"돌아왔다 ({watch.ElapsedMilliseconds}ms 뒤). {outcome.Problem}"); return; }
            var same = Handoff.Handoff.Matches(request, reply);
            Note($"돌아왔다 ({watch.ElapsedMilliseconds}ms 뒤). 답 {reply.Type} · 요청과 {(same ? "같다" : "다르다")} · revision {reply.Revision} · {reply.Line} · " +
                 $"{(reply.AtUs is { } at ? (at / 1_000_000.0).ToString("0.00") + "s" : "일반 재생")} · 받는 쪽이 푼 파일 {reply.Files}개 {reply.Ms}ms" +
                 (reply.Text is { } text ? $" · 「{text}」" : "") + (reply.Partial ? " · 일부만" : "") + (reply.Error is { } error ? " · " + error : ""));
        }
        catch (Exception e)
        {
            Note("실패: " + e.GetType().Name + " — " + e.Message);
            CrashLog.Write("P4", e);
        }
        finally { _busy = false; }
    }

    void Note(string text)
    {
        _log.Add($"{DateTime.Now:HH:mm:ss} {text}");
        _status.Text = string.Join("\n", _log.TakeLast(6));
    }

    internal string Report()
    {
        var sb = new StringBuilder();
        sb.AppendLine("KED 모바일 P4 넘기기 — 결과");
        sb.AppendLine(AppInfo.Summary);
        sb.AppendLine("받는 앱: " + _target.Text);
        sb.AppendLine();
        foreach (var l in _log) sb.AppendLine(l);
        return sb.ToString();
    }
}
