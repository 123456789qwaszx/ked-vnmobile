using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Ked.Server.Client;
using Km.Ui;
using Km.Ui.Views;
using Km.Ui.Work;
using ProjectView = Km.Ui.Views.ProjectView;

namespace Km.Tests;

/// <summary>
/// 본 제작 7단계 — 작품을 서버와 맞추기. 서버는 흉내이고 맞추는 라이브러리는 들여온 진짜다. 한 계정의 두 기기는 저장 자리 둘로 흉내 낸다.
/// 작품은 견본 「모래 시장」 그대로다 — 툴이 프로젝트 안에 두는 숨김 기록까지 든 진짜 프로젝트 폴더다.
/// </summary>
public class SyncDeskTests
{
    /// <summary>폰이 아는 제 기기의 글. 시험 기록용이라 길다 — 서버에는 앞 마디만 이름으로 간다.</summary>
    internal const string Phone = "삼성 SM-TEST · Android 16 (API 36) · 키보드 com.samsung.android.honeyboard/.service.HoneyBoardService";

    /// <summary>기기를 바꾼다. 저장 자리와 기기의 이름이 바뀐다. 계정과 맞춤 기록은 그 자리의 것이 다시 읽힌다.</summary>
    internal static void Use(string dataDir, string device)
    {
        AppInfo.DataDirOverride = dataDir;
        AppInfo.Device = device;
        AppState.Reset();
    }

    /// <summary>새 기기에 같은 계정으로 들어간다.</summary>
    internal static async Task<string> NewDeviceAsync(string device, bool first)
    {
        var dir = TestApp.FreshDataDir();
        Use(dir, device);
        Assert.Null(ServerDesk.Current.SetServer(FakeServer.Url));
        Assert.Null(await ServerDesk.Current.DevSignInAsync("ana", first ? "아나" : null, first ? "OPEN-1" : null));
        return dir;
    }

    /// <summary>첫 줄의 끝에 글을 붙이고 저장한다(대사 내보내기와 게임 폴더까지).</summary>
    internal static async Task EditAsync(ProjectEntry project, string tail)
    {
        var session = StorySession.Open(project, project.Stories[0]);
        var first = session.FirstEpisode()!;
        var card = session.Cards(first.ChapterId, first.EpisodeId)[0].CardId;
        var row = session.Rows(card)[0];
        Assert.Null(session.SetLine(card, row.LineId, row.Speaker, row.Text + tail));
        await session.MergeAsync();
    }

    internal static string FirstLine(ProjectEntry project)
    {
        var session = StorySession.Open(project, project.Stories[0]);
        var first = session.FirstEpisode()!;
        return session.Rows(session.Cards(first.ChapterId, first.EpisodeId)[0].CardId)[0].Text;
    }

    [Fact]
    public async Task 작품을_올리고_다른_기기에서_가져와_고친_것이_오간다()
    {
        var server = FakeServer.Install();
        SyncDesk.SaveDelay = TimeSpan.FromMilliseconds(20);

        // PC: 로그인 전에는 이 기기에만 있다. 올리면 서버와 같다.
        var pcDir = TestApp.FreshDataDir();
        Use(pcDir, "PC");
        var sample = Workspace.AddSample();
        Assert.Equal(SyncMark.LocalOnly, SyncDesk.Current.StateOf(sample).Mark);
        Assert.NotNull(await SyncDesk.Current.PublishAsync(sample, sample.Name));   // 로그인하지 않았다
        ServerDesk.Current.SetServer(FakeServer.Url);
        Assert.Null(await ServerDesk.Current.DevSignInAsync("ana", "아나", "OPEN-1"));
        Assert.Null(await SyncDesk.Current.PublishAsync(sample, sample.Name));
        Assert.Equal(new SyncView(SyncMark.Synced, "서버와 같다"), SyncDesk.Current.StateOf(sample));
        Assert.Equal(1, server.HeadOf(sample.Name));
        Assert.Empty(SyncDesk.Current.SkippedOf(sample));
        Assert.Empty(SyncDesk.Current.RemoteOnly());
        // 같은 이름으로 또 올리지 못한다.
        var second = Workspace.AddSample();
        Assert.Contains("이미 있다", await SyncDesk.Current.PublishAsync(second, sample.Name));
        Assert.Equal(SyncMark.LocalOnly, SyncDesk.Current.StateOf(second).Mark);

        // 폰: 같은 계정으로 들어가면 서버의 작품이 보인다. 가져오면 연출까지 열린다.
        var phoneDir = await NewDeviceAsync(Phone, first: false);
        await SyncDesk.Current.SyncAllAsync();
        var work = Assert.Single(SyncDesk.Current.RemoteOnly());
        Assert.Equal((sample.Name, "PC"), (work.Name, work.Head!.Device));
        var (fetched, problem) = await SyncDesk.Current.FetchAsync(work);
        Assert.True(fetched is not null, problem);
        Assert.Empty(SyncDesk.Current.RemoteOnly());
        Assert.Equal(SyncMark.Synced, SyncDesk.Current.StateOf(fetched!).Mark);
        var opened = StorySession.Open(fetched!, fetched!.Stories[0]);
        Assert.NotNull(opened.Staging);
        // 툴의 숨김 기록이 함께 왔다 — 없으면 이 기기의 툴이 제가 쓴 게임 파일을 손으로 고친 것으로 본다.
        Assert.True(File.Exists(Path.Combine(fetched.Stories[0].Folder, "staging", ".composed.json")));

        // 폰에서 고치고 저장하면 조금 뒤에 스스로 올라간다. 올라가는 것은 바뀐 파일뿐이다.
        var uploads = server.BlobUploads;
        await EditAsync(fetched, " 폰에서 고쳤다.");
        await SyncDesk.Current.RefreshAsync(fetched);
        Assert.Equal(SyncMark.Pending, SyncDesk.Current.StateOf(fetched).Mark);
        Assert.StartsWith("기기에 저장됨 · 대기 ", SyncDesk.Current.StateOf(fetched).Text);
        SyncDesk.Current.NoteSaved(fetched);
        SyncDesk.Current.NoteSaved(fetched);   // 이어서 또 저장해도 한 번만 올린다
        await SyncDesk.Current.Idle;
        Assert.Equal(2, server.HeadOf(sample.Name));
        Assert.InRange(server.BlobUploads - uploads, 1, 12);
        Assert.Equal("삼성 SM-TEST", SyncDesk.DeviceLabel);
        Assert.Equal(SyncMark.Synced, SyncDesk.Current.StateOf(fetched).Mark);

        // PC를 다시 연다. 받는다. 원고와 게임 폴더의 대사가 폰에서 고친 것이다.
        Use(pcDir, "PC");
        await SyncDesk.Current.SyncAllAsync();
        Assert.EndsWith(" 폰에서 고쳤다.", FirstLine(sample));
        Assert.Contains(Directory.GetFiles(Path.Combine(sample.Folder, "game"), "*.yarn", SearchOption.AllDirectories), file => File.ReadAllText(file).Contains("폰에서 고쳤다"));
        Assert.Equal(SyncMark.Synced, SyncDesk.Current.StateOf(sample).Mark);
        // PC에서 그 위에 또 고친다 — 받은 숨김 기록으로 툴이 제 파일을 알아보고 다시 쓴다.
        await EditAsync(sample, " PC에서 이어 썼다.");
        Assert.Contains(Directory.GetFiles(Path.Combine(sample.Folder, "game"), "*.yarn", SearchOption.AllDirectories), file => File.ReadAllText(file).Contains("PC에서 이어 썼다"));
        Assert.Equal(SyncOutcome.Synced, (await SyncDesk.Current.SyncAsync(sample))!.Outcome);
        Assert.Equal(3, server.HeadOf(sample.Name));

        // 로그아웃하면 잇기가 보이지 않는다. 다시 들어오면 보인다.
        await ServerDesk.Current.SignOutAsync();
        Assert.Equal(SyncMark.LocalOnly, SyncDesk.Current.StateOf(sample).Mark);
        Assert.Null(await SyncDesk.Current.SyncAsync(sample));
        Assert.Null(await ServerDesk.Current.DevSignInAsync("ana", null, null));
        Assert.Equal(SyncMark.Synced, SyncDesk.Current.StateOf(sample).Mark);
        _ = phoneDir;
    }

    [Fact]
    public async Task 두_기기에서_같은_줄을_고치면_덮지_않고_고르게_한다()
    {
        var server = FakeServer.Install();
        var pcDir = await NewDeviceAsync("PC", first: true);
        var sample = Workspace.AddSample();
        Assert.Null(await SyncDesk.Current.PublishAsync(sample, sample.Name));
        var phoneDir = await NewDeviceAsync(Phone, first: false);
        await SyncDesk.Current.SyncAllAsync();
        var (onPhone, problem) = await SyncDesk.Current.FetchAsync(SyncDesk.Current.RemoteOnly()[0]);
        Assert.True(onPhone is not null, problem);

        // 연결이 없는 동안 폰에서 고친다. 상태가 오프라인이고 안 올라간 것이 보인다.
        server.Down = true;
        await EditAsync(onPhone!, " 폰에서 고쳤다.");
        var offline = await SyncDesk.Current.SyncAsync(onPhone!, receive: false);
        Assert.Equal((SyncOutcome.Failed, ServerProblem.Network), (offline!.Outcome, offline.Code));
        var state = SyncDesk.Current.StateOf(onPhone!);
        Assert.Equal(SyncMark.Offline, state.Mark);
        Assert.StartsWith("오프라인 · 기기에 저장됨 · 대기 ", state.Text);
        server.Down = false;

        // 그 사이 PC에서 같은 줄을 다르게 고쳐 올렸다.
        Use(pcDir, "PC");
        await EditAsync(sample, " PC에서 고쳤다.");
        Assert.Equal(SyncOutcome.Synced, (await SyncDesk.Current.SyncAsync(sample))!.Outcome);

        // 폰: 원고가 열려 있을 때는 받지 않는다. 목록으로 나가면 받는다 — 덮지 않고 고를 것으로 남는다.
        Use(phoneDir, Phone);
        Assert.Equal(SyncOutcome.RemoteAhead, (await SyncDesk.Current.SyncAsync(onPhone!, receive: false))!.Outcome);
        Assert.Equal(SyncMark.RemoteAhead, SyncDesk.Current.StateOf(onPhone!).Mark);
        await SyncDesk.Current.SyncAllAsync();
        state = SyncDesk.Current.StateOf(onPhone!);
        Assert.Equal(SyncMark.Conflicts, state.Mark);
        Assert.True(state.Conflicts >= 2, state.Text);   // 원고와 거기서 나온 파일들
        Assert.EndsWith(" 폰에서 고쳤다.", FirstLine(onPhone!));
        var conflicts = SyncDesk.Current.ConflictsOf(onPhone!);
        Assert.All(conflicts, conflict => Assert.Equal("PC", conflict.Device));
        Assert.Contains(conflicts, conflict => ConflictView.What(conflict.Path) == "원고");
        Assert.Equal(2, server.HeadOf(sample.Name));   // 폰의 것은 올라가지 않았다

        // 한꺼번에 「다른 기기의 것」으로. 폰의 원고가 PC의 것이 되고, 맞추면 서버와 같다(올릴 것이 없다).
        Assert.Null(SyncDesk.Current.Resolve(onPhone!, null, keepMine: false));
        Assert.EndsWith(" PC에서 고쳤다.", FirstLine(onPhone!));
        Assert.Equal(SyncOutcome.Synced, (await SyncDesk.Current.SyncAsync(onPhone!))!.Outcome);
        Assert.Equal(2, server.HeadOf(sample.Name));
        Assert.Equal(SyncMark.Synced, SyncDesk.Current.StateOf(onPhone!).Mark);

        // 다시 엇갈리게 하고 이번에는 「이 기기의 것」으로. 폰의 것이 머리가 되고 PC가 받는다.
        await EditAsync(onPhone!, " 폰에서 다시.");
        Use(pcDir, "PC");
        await EditAsync(sample, " PC에서 다시.");
        await SyncDesk.Current.SyncAsync(sample);
        Use(phoneDir, Phone);
        Assert.Equal(SyncOutcome.Conflicts, (await SyncDesk.Current.SyncAsync(onPhone!))!.Outcome);
        Assert.Null(SyncDesk.Current.Resolve(onPhone!, null, keepMine: true));
        Assert.Equal(SyncOutcome.Synced, (await SyncDesk.Current.SyncAsync(onPhone!))!.Outcome);
        Assert.Equal(4, server.HeadOf(sample.Name));
        Use(pcDir, "PC");
        await SyncDesk.Current.SyncAllAsync();
        Assert.EndsWith(" 폰에서 다시.", FirstLine(sample));
    }
}

/// <summary>동기화의 화면 — 목록의 상태와 가져오기, 프로젝트 홈의 올리기 · 지금 맞추기 · 고르기.</summary>
public class SyncViewTests
{
    static void Jobs() => Dispatcher.UIThread.RunJobs();
    static void Click(Button button) { button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Jobs(); }
    static Button ByName(Control root, string name) => root.GetVisualDescendants().OfType<Button>().First(b => b.Name == name);
    static bool Has(Control root, string name) => root.GetVisualDescendants().OfType<Control>().Any(c => c.Name == name);
    static bool Says(Control root, string text) => root.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text?.Contains(text) == true);

    static void Shot(Window window, string name)
    {
        var dir = Environment.GetEnvironmentVariable("KM_SHOTS");
        if (string.IsNullOrEmpty(dir)) return;
        Directory.CreateDirectory(dir);
        Jobs();
        using var file = File.Create(Path.Combine(dir, name + ".png"));
        Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(window)?.Save(file, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }

    static async Task<(Window Window, MainView Main)> OpenAsync()
    {
        var main = new MainView();
        var window = new Window { Width = 360, Height = 800, Content = main };
        window.Show();
        Jobs();
        await SyncDesk.Current.Idle;   // 목록이 뜨면서 이어 둔 작품을 맞춘다
        Jobs();
        return (window, main);
    }

    [AvaloniaFact]
    public async Task 홈에서_올리고_다른_기기의_목록에서_가져오고_고른다()
    {
        var server = FakeServer.Install();
        SyncDesk.SaveDelay = TimeSpan.FromMilliseconds(20);
        var pcDir = await SyncDeskTests.NewDeviceAsync("PC", first: true);
        var sample = Workspace.AddSample();
        var (window, main) = await OpenAsync();
        Assert.True(Says(main, "● 이 기기에만 있다"));

        // 프로젝트 홈 → 서버에 올리기.
        Click(ByName(main, "Project-" + sample.Id));
        var home = Assert.IsType<ProjectView>(main.Current);
        Shot(window, "b7-home-local");
        Click(ByName(home, "HomePublish"));
        await home.Syncing; Jobs();
        Assert.Null(home.SyncNotice);
        Assert.True(Has(home, "HomeSync"));
        Assert.True(Says(home, "서버와 같다"));
        Shot(window, "b7-home-synced");
        Assert.True(main.Back());
        Jobs(); await SyncDesk.Current.Idle; Jobs();
        Assert.True(Says(main, "서버와 같다"));
        Shot(window, "b7-list-synced");

        // 같은 이름의 다른 작품은 이름을 바꿔 올린다.
        var twin = Workspace.AddSample();
        main.Go(new ProjectView(main, twin, ProjectTab.Home));
        Jobs();
        home = Assert.IsType<ProjectView>(main.Current);
        Click(ByName(home, "HomePublish"));
        await home.Syncing; Jobs();
        Assert.Contains("이미 있다", home.SyncNotice);
        home.GetVisualDescendants().OfType<TextBox>().First(b => b.Name == "HomePublishName").Text = "모래 시장 둘째";
        Click(ByName(home, "HomePublish"));
        await home.Syncing; Jobs();
        Assert.Null(home.SyncNotice);
        Assert.Equal(1, server.HeadOf("모래 시장 둘째"));

        // 폰: 목록에 「서버에 있는 작품」이 선다. 누르면 가져온다.
        var phoneDir = await SyncDeskTests.NewDeviceAsync(SyncDeskTests.Phone, first: false);
        (window, main) = await OpenAsync();
        var list = Assert.IsType<ProjectListView>(main.Current);
        Assert.Empty(list.Projects);
        Assert.True(Has(list, "Fetch-" + sample.Name));
        Shot(window, "b7-list-remote");
        Click(ByName(list, "Fetch-" + sample.Name));
        await list.Working; Jobs();
        Assert.Null(list.NoticeText);
        var onPhone = Assert.Single(list.Projects);
        Assert.False(Has(list, "Fetch-" + sample.Name));
        Assert.True(Has(list, "Fetch-모래 시장 둘째"));

        // 두 기기에서 같은 줄을 고친다. PC가 먼저 올린다.
        await SyncDeskTests.EditAsync(onPhone, " 폰에서 고쳤다.");
        SyncDeskTests.Use(pcDir, "PC");
        await SyncDeskTests.EditAsync(sample, " PC에서 고쳤다.");
        Assert.Equal(SyncOutcome.Synced, (await SyncDesk.Current.SyncAsync(sample))!.Outcome);
        SyncDeskTests.Use(phoneDir, SyncDeskTests.Phone);

        // 폰의 홈에서 「지금 맞추기」 → 고를 것이 생긴다 → 고르기 화면.
        Click(ByName(list, "Project-" + onPhone.Id));
        home = Assert.IsType<ProjectView>(main.Current);
        Click(ByName(home, "HomeSync"));
        await home.Syncing; Jobs();
        home = Assert.IsType<ProjectView>(main.Current);
        Assert.Contains("다르게 고친 것", home.SyncNotice);
        Assert.True(Says(home, "고를 것"));
        Shot(window, "b7-home-conflict");
        Click(ByName(home, "HomeSync"));
        var pick = Assert.IsType<ConflictView>(main.Current);
        Shot(window, "b7-conflicts");
        Assert.True(Has(pick, "ConflictMine-0") && Has(pick, "ConflictTheirs-0"));
        Click(ByName(pick, "ConflictAllTheirs"));
        await pick.Working; Jobs();
        Assert.Equal("고른 대로 맞췄다.", pick.NoticeText);
        Assert.False(Has(pick, "ConflictAllMine"));
        Shot(window, "b7-conflicts-done");

        // 돌아가면 작품이 다시 열려 있다. PC의 글이 보인다.
        Click(pick.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == "←"));
        home = Assert.IsType<ProjectView>(main.Current);
        Assert.True(Says(home, "서버와 같다"));
        Assert.EndsWith(" PC에서 고쳤다.", SyncDeskTests.FirstLine(onPhone));

        // 대본에서 고치고 나오면 스스로 올라간다(저장한 뒤).
        var head = server.HeadOf(sample.Name);
        Click(home.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == "대본"));
        var session = home.Session!;
        var first = session.FirstEpisode()!;
        var card = session.Cards(first.ChapterId, first.EpisodeId)[0].CardId;
        var row = session.Rows(card)[0];
        Assert.Null(session.SetLine(card, row.LineId, row.Speaker, row.Text + " 화면에서 고쳤다."));
        await session.MergeAsync();
        await SyncDesk.Current.Idle; Jobs();
        Assert.Equal(head + 1, server.HeadOf(sample.Name));
    }
}
