using System.IO.Compression;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Km.Ui.Handoff;
using Km.Ui.Views;
using Km.Ui.Work;

namespace Km.Tests;

/// <summary>받는 앱의 자리에 서는 것. 받은 요청을 적어 두고 정해 준 답을 돌려준다.</summary>
sealed class FakeSender : IHandoffSender, IDisposable
{
    public sealed record Call(string Target, string Zip, HandoffRequest Request, bool Adjacent);

    public List<Call> Sent { get; } = [];
    public bool SplitScreen { get; set; }
    /// <summary>답을 짓는다. 없으면 「받았다」고 답한다.</summary>
    public Func<HandoffRequest, HandoffOutcome>? Answer { get; set; }
    /// <summary>이 기기에 깔려 있는 받는 앱. null이면 무엇이든 깔려 있다.</summary>
    public HashSet<string>? Installed { get; set; }
    /// <summary>있으면 이것이 끝날 때까지 답하지 않는다.</summary>
    public TaskCompletionSource? Hold { get; set; }

    public FakeSender() => Handoff.Sender = this;
    public void Dispose() => Handoff.Sender = null;

    public static HandoffReply Applied(HandoffRequest r) => new() { Type = "applied", Revision = r.Revision, Line = r.PreviewLine ?? r.Line, AtUs = r.AtUs };

    public async Task<HandoffOutcome> SendAsync(string targetPackage, string packedProject, HandoffRequest request, bool adjacent)
    {
        if (Installed is not null && !Installed.Contains(targetPackage)) return new HandoffOutcome(false, "받는 앱이 없다", null, 0, 0, NoTarget: true);
        Sent.Add(new Call(targetPackage, packedProject, request, adjacent));
        if (Hold is { } hold) await hold.Task;
        if (Answer is { } answer) return answer(request);
        return new HandoffOutcome(true, null, adjacent ? null : Applied(request), 0, 0);
    }
}

/// <summary>본 제작 4단계 — Player로 넘기기. 받는 앱은 흉내다. 진짜 앱 전환은 여기 없다.</summary>
public class PlayerLinkTests
{
    const string Line = "db01_005";

    static (ProjectEntry Project, StorySession Story, PlayerLink Link) Open()
    {
        TestApp.FreshDataDir();
        var project = Workspace.AddSample();
        return (project, StorySession.Open(project, project.Stories[0]), new PlayerLink(project));
    }

    static string ZipText(string zip, string contains)
    {
        using var archive = ZipFile.OpenRead(zip);
        foreach (var entry in archive.Entries.Where(e => e.FullName.EndsWith(".yarn")))
        {
            using var reader = new StreamReader(entry.Open());
            var text = reader.ReadToEnd();
            if (text.Contains(contains)) return entry.FullName;
        }
        return "";
    }

    [Fact]
    public async Task 넘기기_전에_고친_것을_합치고_묶음에_싣는다()
    {
        using var sender = new FakeSender();
        var (_, story, link) = Open();
        var card = story.Cards("dune_bazaar_01", "dune_bazaar_01_bazaar_01")[0].CardId;
        Assert.Null(story.SetLine(card, Line, "마루", "모래 시장 제일의 흥정꾼이 납셨다!"));
        Assert.True(story.Dirty);

        var result = await link.SendAsync(story, new PlayerAsk(PlayKind.AtTime, Line, 400_000), adjacent: false);

        Assert.Equal(PlayerState.Applied, result.State);
        Assert.Contains("0.40초", result.Text);
        Assert.False(story.Dirty);
        var call = Assert.Single(sender.Sent);
        Assert.Equal(Handoff.PlayerTarget, call.Target);
        Assert.Equal(("sample-project", "dune_bazaar", "line:db01_005", 400_000L), (call.Request.Project, call.Request.Story, call.Request.PreviewLine, call.Request.AtUs));
        Assert.Null(call.Request.Line);
        Assert.Equal(16, call.Request.Pack!.Length);
        Assert.StartsWith("game/", ZipText(call.Zip, "흥정꾼이 납셨다!"));
    }

    [Fact]
    public async Task 바뀐_것이_없으면_묶음을_다시_짓지_않는다()
    {
        using var sender = new FakeSender();
        var (_, story, link) = Open();
        await link.SendAsync(story, new PlayerAsk(PlayKind.Preview, Line), false);
        var first = sender.Sent[0];
        var written = File.GetLastWriteTimeUtc(first.Zip);
        await Task.Delay(30, TestContext.Current.CancellationToken);

        await link.SendAsync(story, new PlayerAsk(PlayKind.FromLine, Line), false);
        Assert.Equal(first.Request.Pack, sender.Sent[1].Request.Pack);
        Assert.Equal(written, File.GetLastWriteTimeUtc(first.Zip));
        Assert.Equal(first.Request.Revision + 1, sender.Sent[1].Request.Revision);
        Assert.Equal("line:db01_005", sender.Sent[1].Request.Line);
        Assert.Null(sender.Sent[1].Request.PreviewLine);

        // 연출을 고치면 게임 폴더가 바뀌고 묶음도 새로 선다.
        var desk = new StagingDesk(story);
        Assert.True(desk.Add(Line, Spot.At("end"), "face", ["maru", "03"]).Ok);
        await link.SendAsync(story, new PlayerAsk(PlayKind.Open, null), false);
        Assert.NotEqual(first.Request.Pack, sender.Sent[2].Request.Pack);
        Assert.NotEqual("", ZipText(first.Zip, "<<at end face maru 03>>"));
        Assert.Null(sender.Sent[2].Request.Line);
        Assert.Null(sender.Sent[2].Request.PreviewLine);
    }

    [Fact]
    public void 답은_요청과_견줘서_가른다()
    {
        var request = new HandoffRequest { Project = "p", Revision = 7, PreviewLine = "line:a", AtUs = 100 };
        HandoffReply Reply(Action<HandoffReply>? change = null)
        {
            var reply = FakeSender.Applied(request);
            change?.Invoke(reply);
            return reply;
        }
        Assert.Equal(PlayerState.Applied, PlayerLink.Judge(request, Reply(), 7).State);
        Assert.Equal(PlayerState.Stale, PlayerLink.Judge(request, Reply(r => r.Revision = 6), 7).State);     // 옛 요청의 답
        Assert.Equal(PlayerState.Stale, PlayerLink.Judge(request, Reply(r => r.AtUs = 0), 7).State);
        Assert.Equal(PlayerState.Stale, PlayerLink.Judge(request, Reply(), 8).State);                        // 그 사이에 새로 보냈다
        Assert.Equal(PlayerState.Refused, PlayerLink.Judge(request, Reply(r => r.V = 2), 7).State);          // 판이 다르다
        var error = PlayerLink.Judge(request, Reply(r => { r.Type = "error"; r.Error = "그 줄이 없다"; }), 7);
        Assert.Equal(PlayerState.Refused, error.State);
        Assert.Contains("그 줄이 없다", error.Text);
        Assert.True(error.CanRetry);
        Assert.Equal(PlayerState.Refused, PlayerLink.Judge(request, Reply(r => r.Type = "hello"), 7).State);
        Assert.Equal(PlayerState.Partial, PlayerLink.Judge(request, Reply(r => r.Partial = true), 7).State);
    }

    [Fact]
    public void Player가_돌려주는_답의_꼴을_읽는다()
    {
        // 런타임 저장소 docs/PLAN_player.md §5.6에 적힌 꼴 그대로다(PlayerHandoff.Applied · Failed).
        var request = new HandoffRequest { Project = "sample-project", Revision = 3, Story = "dune_bazaar", PreviewLine = "line:db01_024", AtUs = 400_000, Pack = "0f3c9a1b2c3d4e5f" };
        Assert.Equal("{\"v\":1,\"project\":\"sample-project\",\"revision\":3,\"story\":\"dune_bazaar\",\"previewLine\":\"line:db01_024\",\"atUs\":400000,\"pack\":\"0f3c9a1b2c3d4e5f\"}", Handoff.ToJson(request));

        var applied = Handoff.ParseReply("{\"v\":1,\"type\":\"applied\",\"revision\":3,\"line\":\"line:db01_024\",\"atUs\":400000,\"partial\":false}")!;
        Assert.Equal(PlayerState.Applied, PlayerLink.Judge(request, applied, 3).State);

        var partial = Handoff.ParseReply("{\"v\":1,\"type\":\"applied\",\"revision\":3,\"line\":\"line:db01_024\",\"atUs\":400000,\"partial\":true,\"error\":\"그 줄이 없다\"}")!;
        var judged = PlayerLink.Judge(request, partial, 3);
        Assert.Equal(PlayerState.Partial, judged.State);
        Assert.Contains("그 줄이 없다", judged.Text);

        // 작품만 넘겼을 때(줄이 없다)의 답에는 line도 atUs도 없다.
        var open = new HandoffRequest { Project = "sample-project", Revision = 4, Story = "dune_bazaar" };
        Assert.Equal(PlayerState.Applied, PlayerLink.Judge(open, Handoff.ParseReply("{\"v\":1,\"type\":\"applied\",\"revision\":4,\"partial\":false}")!, 4).State);

        var failed = Handoff.ParseReply("{\"v\":1,\"type\":\"error\",\"revision\":3,\"line\":\"line:db01_024\",\"atUs\":400000,\"partial\":false,\"error\":\"묶음을 풀지 못했다\"}")!;
        Assert.Equal(PlayerState.Refused, PlayerLink.Judge(request, failed, 3).State);
    }

    [Fact]
    public async Task 못_넘긴_까닭을_가른다()
    {
        var (_, story, link) = Open();
        Handoff.Sender = null;
        Assert.Equal(PlayerState.NoSender, (await link.SendAsync(story, new PlayerAsk(PlayKind.Preview, Line), false)).State);

        using var sender = new FakeSender { Installed = [] };
        var none = await link.SendAsync(story, new PlayerAsk(PlayKind.Preview, Line), false);
        Assert.Equal(PlayerState.NoApp, none.State);
        Assert.False(none.CanRetry);
        Assert.Contains(Handoff.PlayerTarget, none.Text);

        // Player가 없으면 받는 쪽 흉내에 넘긴다. 누가 받았는지 적는다.
        sender.Installed = [Handoff.StubTarget];
        var stub = await link.SendAsync(story, new PlayerAsk(PlayKind.Preview, Line), false);
        Assert.Equal(PlayerState.Applied, stub.State);
        Assert.StartsWith("받는 쪽 흉내가 받았다", stub.Text);
        Assert.Equal(Handoff.StubTarget, sender.Sent[^1].Target);
        sender.Installed = null;

        sender.Answer = _ => new HandoffOutcome(true, "답 없이 닫혔다", null, 0, 0);
        Assert.Equal(PlayerState.NoReply, (await link.SendAsync(story, new PlayerAsk(PlayKind.Preview, Line), false)).State);

        // 화면을 나눴으면 옆에 보내고 답을 기다리지 않는다.
        sender.Answer = null;
        var shown = await link.SendAsync(story, new PlayerAsk(PlayKind.AtTime, Line, 0), adjacent: true);
        Assert.Equal(PlayerState.Shown, shown.State);
        Assert.True(sender.Sent[^1].Adjacent);

        // 앞의 것이 돌아오기 전에는 또 보내지 않는다.
        sender.Hold = new TaskCompletionSource();
        var waiting = link.SendAsync(story, new PlayerAsk(PlayKind.Preview, Line), false);
        Assert.Equal(PlayerState.Busy, (await link.SendAsync(story, new PlayerAsk(PlayKind.Preview, Line), false)).State);
        sender.Hold.SetResult();
        Assert.Equal(PlayerState.Applied, (await waiting).State);
    }

    [Fact]
    public async Task 요청의_번호는_앱을_껐다_켜도_이어지고_받는_앱은_바꿀_수_있다()
    {
        using var sender = new FakeSender();
        var (project, story, link) = Open();
        await link.SendAsync(story, new PlayerAsk(PlayKind.Preview, Line), false);
        AppState.Reset();   // 앱을 껐다 켠 것으로 친다
        PlayerLink.SetTarget(" app.example.player ");
        await new PlayerLink(project).SendAsync(story, new PlayerAsk(PlayKind.Preview, Line), false);
        Assert.Equal(sender.Sent[0].Request.Revision + 1, sender.Sent[1].Request.Revision);
        Assert.Equal("app.example.player", sender.Sent[1].Target);
        PlayerLink.SetTarget("");
        Assert.Equal([Handoff.PlayerTarget, Handoff.StubTarget], PlayerLink.Targets);
    }
}

/// <summary>본 제작 4단계 — 대본과 연출의 단추에서 Player로. 화면 없이 본다.</summary>
public class PlayerViewTests
{
    const string Line = "db01_005";

    static (Window Window, MainView Main, ProjectView Project) Open()
    {
        TestApp.FreshDataDir();
        Workspace.AddSample();
        var main = new MainView();
        var window = new Window { Width = 360, Height = 800, Content = main };
        window.Show();
        Jobs();
        Click(ByName(main, "Resume-sample-project"));
        return (window, main, (ProjectView)main.Current!);
    }

    static void Jobs() => Dispatcher.UIThread.RunJobs();
    static void Click(Button button) { button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Jobs(); }
    static Button ByName(Control root, string name) => root.GetVisualDescendants().OfType<Button>().First(b => b.Name == name);
    static Button ByText(Control root, string text) => root.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == text);

    static void Shot(Window window, string name)
    {
        var dir = Environment.GetEnvironmentVariable("KM_SHOTS");
        if (string.IsNullOrEmpty(dir)) return;
        Directory.CreateDirectory(dir);
        Jobs();
        using var file = File.Create(Path.Combine(dir, name + ".png"));
        window.CaptureRenderedFrame()?.Save(file, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }

    static async Task Settle(ProjectView project)
    {
        // 넘기기는 내보내기(다른 스레드)를 기다린다. 화면의 일을 돌려 가며 끝나기를 기다린다.
        for (var i = 0; i < 400 && !project.Playing.IsCompleted; i++) { Jobs(); await Task.Delay(5, TestContext.Current.CancellationToken); }
        await project.Playing;
        Jobs();
    }

    [AvaloniaFact]
    public async Task 대본의_재생은_쓰던_것을_합치고_고른_줄부터_넘긴다()
    {
        using var sender = new FakeSender();
        var (window, main, project) = Open();
        var script = (ScriptView)project.Body!;
        var box = script.Boxes[4];
        box.Focus();
        box.CaretIndex = (box.Text ?? "").Length;
        window.KeyTextInput(" 어서!");
        Assert.Equal("쓰는 중", script.SaveText);

        Click(ByName(project, "ScriptPlay"));
        Assert.Equal("Player에서 보기", project.SheetTitle);
        Shot(window, "b4-play-sheet");
        // 뒤로 가기는 시트부터 닫는다.
        Assert.True(main.Back());
        Assert.Null(project.SheetTitle);
        Assert.IsType<ScriptView>(project.Body);

        Click(ByName(project, "ScriptPlay"));
        Click(ByName(project, "PlayFromLine"));
        await Settle(project);

        var call = Assert.Single(sender.Sent);
        Assert.Equal("line:db01_005", call.Request.Line);
        Assert.Null(call.Request.PreviewLine);
        Assert.False(project.Session!.Dirty);
        using (var zip = System.IO.Compression.ZipFile.OpenRead(call.Zip))
            Assert.Contains(zip.Entries.Where(e => e.FullName.EndsWith(".yarn")), e => new StreamReader(e.Open()).ReadToEnd().Contains("길을 비켜라! 어서!"));
        Assert.Contains("Player가 받았다", script.NoticeText);
        Assert.Equal("기기에 저장됨", script.SaveText);

        // 미리 보기는 저장을 건드리지 않는 요청으로 간다.
        Click(ByName(project, "ScriptPlay"));
        Click(ByName(project, "PlayPreview"));
        await Settle(project);
        Assert.Equal(("line:db01_005", null), (sender.Sent[1].Request.PreviewLine, sender.Sent[1].Request.Line));
    }

    [AvaloniaFact]
    public async Task 이_시각_확인은_바늘의_시각을_넘기고_실패해도_재생으로_바꾸지_않는다()
    {
        using var sender = new FakeSender();
        var (window, _, project) = Open();
        Click(ByText(project, "연출"));
        Click(ByName(project, "Line-" + Line));
        var line = (StagingLineView)project.Body!;
        for (var i = 0; i < 3; i++) Click(ByName(line, "NeedleNext"));

        Click(ByName(project, "StageAtTime"));
        await Settle(project);
        var seek = project.Desk!.Seek(line.View!, 3);
        Assert.Equal(("line:db01_005", seek.AtUs), (sender.Sent[0].Request.PreviewLine, sender.Sent[0].Request.AtUs));
        Assert.Null(sender.Sent[0].Request.Line);
        Assert.StartsWith("Player가 받았다", line.StatusText);
        Assert.Null(line.NoticeText);
        Assert.False(line.Following);
        Shot(window, "b4-applied");

        // Player가 못 한다고 답한다. 같은 요청을 다시 보낼 수 있을 뿐이다.
        sender.Answer = r => new HandoffOutcome(true, null, new HandoffReply { Type = "error", Revision = r.Revision, Line = r.PreviewLine, AtUs = r.AtUs, Error = "작품을 풀지 못했다" }, 0, 0);
        Click(ByName(project, "StageAtTime"));
        await Settle(project);
        Assert.Contains("작품을 풀지 못했다", line.NoticeText);
        Assert.Equal("다시 보내기", ByName(line, "StageNoticeAction").Content);
        Shot(window, "b4-refused");
        sender.Answer = null;
        Click(ByName(line, "StageNoticeAction"));
        await Settle(project);
        Assert.Equal(3, sender.Sent.Count);
        Assert.Equal(seek.AtUs, sender.Sent[2].Request.AtUs);
        Assert.Null(sender.Sent[2].Request.Line);
        Assert.Null(line.NoticeText);

        // 받는 앱이 없으면 이름을 바꾸는 길을 준다.
        sender.Answer = _ => new HandoffOutcome(false, "없다", null, 0, 0, NoTarget: true);
        Click(ByName(project, "StageAtTime"));
        await Settle(project);
        Assert.Equal("받는 앱 바꾸기", ByName(line, "StageNoticeAction").Content);
        Click(ByName(line, "StageNoticeAction"));
        Assert.Equal("받는 앱", project.SheetTitle);
        project.GetVisualDescendants().OfType<TextBox>().First(b => b.Name == "TargetBox").Text = "app.example.player";
        Click(ByName(project, "TargetOk"));
        Assert.Equal("app.example.player", PlayerLink.ChosenTarget);

        // 「이 줄부터」는 시트를 거친다.
        sender.Answer = null;
        Click(ByName(project, "StageFromLine"));
        Assert.Equal("Player에서 보기", project.SheetTitle);
        Click(ByName(project, "PlayFromFirst"));
        await Settle(project);
        Assert.Equal("line:db01_001", sender.Sent[^1].Request.Line);
        Assert.Equal("app.example.player", sender.Sent[^1].Target);
    }

    [AvaloniaFact]
    public async Task 나눠_놓았으면_옆에_띄우고_바늘과_고친_것을_따라_보낸다()
    {
        using var sender = new FakeSender { SplitScreen = true };
        var (_, _, project) = Open();
        Click(ByText(project, "연출"));
        Click(ByName(project, "Line-" + Line));
        var line = (StagingLineView)project.Body!;

        Click(ByName(project, "StageAtTime"));
        await Settle(project);
        Assert.True(sender.Sent[0].Adjacent);
        Assert.True(line.Following);
        Assert.Contains("바늘을 따라온다", line.StatusText);
        Assert.False(line.FollowPending);

        // 바늘을 잇따라 옮기면 멈춘 뒤에 한 번만 보낸다.
        Click(ByName(line, "NeedleNext"));
        Click(ByName(line, "NeedleNext"));
        Assert.True(line.FollowPending);
        Assert.Single(sender.Sent);
        line.FollowTick();
        await Settle(project);
        Assert.Equal(2, sender.Sent.Count);
        Assert.Equal(project.Desk!.Seek(line.View!, 2).AtUs, sender.Sent[1].Request.AtUs);
        Assert.Equal(sender.Sent[0].Request.Pack, sender.Sent[1].Request.Pack);   // 묶음은 그대로다
        Assert.False(line.FollowPending);

        // 연출을 고쳐도 다시 보낸다. 이번에는 묶음이 새것이다.
        line.Strip.Tap(new Point(line.Strip.Tracks[0].Items[0].X + 3, line.Strip.Tracks[0].Top + 10));
        Jobs();
        Assert.NotNull(line.Selected);
        Click(ByName(line, "DelayPlus1"));
        Assert.True(line.FollowPending);
        line.FollowTick();
        await Settle(project);
        Assert.NotEqual(sender.Sent[0].Request.Pack, sender.Sent[^1].Request.Pack);

        // 나눈 것을 풀면 따라 보내지 않는다.
        sender.SplitScreen = false;
        var count = sender.Sent.Count;
        Click(ByName(line, "NeedleNext"));
        line.FollowTick();
        await Settle(project);
        Assert.Equal(count, sender.Sent.Count);
        Assert.False(line.Following);
    }
}
