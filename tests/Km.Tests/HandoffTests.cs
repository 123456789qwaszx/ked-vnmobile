using System.IO.Compression;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Km.Ui.Domain;
using Km.Ui.Handoff;
using Km.Ui.Views;

namespace Km.Tests;

/// <summary>P4 — 넘길 묶음과 요청 · 답의 꼴. 실제로 넘기는 것은 폰에서만 된다.</summary>
public class HandoffTests
{
    [Fact]
    public void 묶음에는_Player가_읽는_것만_들어간다()
    {
        TestApp.FreshDataDir();
        DomainProbe.ExtractSample(fresh: true);
        var zip = Path.Combine(Path.GetTempPath(), "km-handoff-" + Guid.NewGuid().ToString("N"), "p.zip");
        var (bytes, files) = Handoff.Pack(DomainProbe.SampleRoot, zip);
        Assert.True(bytes > 0);
        using var archive = ZipFile.OpenRead(zip);
        var names = archive.Entries.Select(e => e.FullName).ToList();
        Assert.Equal(files, names.Count);
        Assert.Contains("ked-project.json", names);
        Assert.Contains("game/story/dune_bazaar/dune_bazaar_01_camp.yarn", names);
        Assert.Contains(names, n => n.StartsWith("assets/"));
        Assert.DoesNotContain(names, n => n.StartsWith("stories/") || n.StartsWith("motions/") || n.StartsWith("art-src/"));
    }

    [Fact]
    public void 요청의_칸은_PC의_player_request와_이름이_같다()
    {
        var json = Handoff.ToJson(new HandoffRequest { Project = "p", Revision = 3, Story = "s", PreviewLine = "line:x", AtUs = 400000 });
        Assert.Equal("""{"v":1,"project":"p","revision":3,"story":"s","previewLine":"line:x","atUs":400000}""", json);
        var back = Handoff.ParseRequest(json)!;
        Assert.Equal((3, "line:x", 400000L), (back.Revision, back.PreviewLine, back.AtUs));
        Assert.Null(back.Line);
    }

    [Fact]
    public void 늦게_온_옛_답은_지금의_요청과_맞지_않는다()
    {
        var request = new HandoffRequest { Revision = 5, PreviewLine = "line:x", AtUs = 400000 };
        Assert.True(Handoff.Matches(request, new HandoffReply { Type = "applied", Revision = 5, Line = "line:x", AtUs = 400000 }));
        Assert.False(Handoff.Matches(request, new HandoffReply { Type = "applied", Revision = 4, Line = "line:x", AtUs = 400000 }));
        Assert.False(Handoff.Matches(request, new HandoffReply { Type = "applied", Revision = 5, Line = "line:x", AtUs = 0 }));
        var reply = Handoff.ParseReply(Handoff.ToJson(new HandoffReply { Type = "error", Revision = 5, Error = "없다" }))!;
        Assert.Equal(("error", "없다"), (reply.Type, reply.Error));
    }

    [AvaloniaFact]
    public async Task PC_창에서는_묶기까지만_하고_넘기지_않았다고_적는다()
    {
        TestApp.FreshDataDir();
        Handoff.Sender = null;
        var view = new HandoffTestView();
        var window = new Window { Width = 360, Height = 800, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var button = view.GetVisualDescendantsOf<Button>().First(b => (b.Content as string)?.StartsWith("◉") == true);
        button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await view.Running!;
        Assert.Contains(view.Log, l => l.Contains("묶음") && l.Contains("이 시각 확인"));
        Assert.Contains(view.Log, l => l.Contains("넘기지 않았다"));
    }
}
