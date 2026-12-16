using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Km.Ui.Domain;
using Km.Ui.Views;

namespace Km.Tests;

/// <summary>P3 — 들여온 도메인으로 견본을 열고 · 고쳐 저장하고 · 합친다. PC에서 도는 것까지만 본다.</summary>
public class DomainProbeTests
{
    static DomainProbe Fresh()
    {
        TestApp.FreshDataDir();
        DomainProbe.ExtractSample(fresh: true);
        return new DomainProbe();
    }

    [Fact]
    public void 견본을_풀고_대사를_목록으로_읽는다()
    {
        var open = Fresh().Open();
        Assert.Equal("견본 작품", open.Name);
        Assert.Equal(1, open.Chapters);
        Assert.Equal(8, open.Episodes);
        // 견본의 줄은 모두 92줄이다. 에피소드의 카드 여덟 장에 88줄, 분기 카드 두 장에 4줄. 목록은 에피소드의 카드만 읽는다.
        Assert.Equal(88, open.Lines.Count);
        Assert.Null(open.ReviewProblem);
        Assert.All(open.Lines, l => Assert.False(string.IsNullOrEmpty(l.LineId)));
        Assert.Equal(open.Lines.Count, open.Lines.Select(l => l.LineId).Distinct().Count());
        Assert.DoesNotContain(open.Lines, l => l.Badge is not null);
        Assert.True(File.Exists(Path.Combine(DomainProbe.SampleRoot, "game", "story", DomainProbe.StoryName, "dune_bazaar_01_bazaar.yarn")));
    }

    [Fact]
    public void 한_줄을_고쳐_저장하면_다시_열어도_남고_게임_Yarn에_들어간다()
    {
        var probe = Fresh();
        var line = probe.Open().Lines.First(l => l.LineId == "db01_024");
        const string text = "휴, 살았다… 천막 안은 따뜻해서 좋네요.";

        var saved = probe.SaveLine(line, text);
        Assert.True(saved.ComposeOk, saved.ComposeMessage);
        Assert.Contains("다시 썼습니다", saved.ComposeMessage);

        var again = new DomainProbe().Open();
        var now = again.Lines.First(l => l.LineId == "db01_024");
        Assert.Equal(text, now.Text);
        Assert.StartsWith("다시 볼 것", now.Badge);
        Assert.Single(again.Lines, l => l.Badge is not null);

        var game = File.ReadAllText(Path.Combine(DomainProbe.SampleRoot, "game", "story", DomainProbe.StoryName, "dune_bazaar_01_camp.yarn"));
        Assert.Contains(text, game);
        Assert.Contains("#line:db01_024", game);
    }

    [Fact]
    public void 견본을_처음으로_돌리면_고친_것이_사라진다()
    {
        var probe = Fresh();
        var line = probe.Open().Lines[5];
        probe.SaveLine(line, line.Text + " 덧붙임");
        DomainProbe.ExtractSample(fresh: true);
        Assert.Equal(line.Text, new DomainProbe().Open().Lines[5].Text);
    }

    [AvaloniaFact]
    public async Task 화면에서_줄을_골라_고치고_저장하면_남아_있다고_적는다()
    {
        TestApp.FreshDataDir();
        var view = new DomainTestView();
        var window = new Window { Width = 360, Height = 800, Content = view };
        window.Show();
        await view.Running!;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(88, view.Lines.Count);

        var list = view.GetVisualDescendantsOf<ListBox>().First();
        list.SelectedIndex = 3;
        var edit = view.GetVisualDescendantsOf<TextBox>().First();
        Assert.Equal(view.Lines[3].Text, edit.Text);
        edit.Text = view.Lines[3].Text + " (고침)";
        var save = view.GetVisualDescendantsOf<Button>().First(b => (b.Content as string) == "저장하고 합치기");
        save.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await view.Running!;
        Dispatcher.UIThread.RunJobs();

        Assert.EndsWith(" (고침)", view.Lines[3].Text);
        Assert.Contains(view.Log, l => l.Contains("다시 열어도 남아 있다"));
        Assert.Contains("합치기", view.Report());
        var dir = Environment.GetEnvironmentVariable("KM_SHOTS");
        if (!string.IsNullOrEmpty(dir))
        {
            using var file = File.Create(Path.Combine(dir, "p3-domain.png"));
            window.CaptureRenderedFrame()?.Save(file, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }
    }
}

static class VisualExtensions
{
    public static IEnumerable<T> GetVisualDescendantsOf<T>(this Control root) =>
        Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(root).OfType<T>();
}
