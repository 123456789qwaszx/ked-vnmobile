using System.Diagnostics;
using System.Net;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Km.Ui;
using Km.Ui.Views;
using Km.Ui.Work;

namespace Km.Tests;

/// <summary>2026-12-17 점검 뒤에 고친 것 (docs/build/REVIEW-1.md).</summary>
public class ReviewFixTests
{
    /// <summary>답하지 않는 서버. 끊지도 않는다.</summary>
    sealed class Stalled : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            Asked.Add($"{request.Method} {request.RequestUri!.AbsolutePath}");
            await Task.Delay(Timeout.Infinite, cancellation);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }

    [Fact]
    public async Task 답하지_않는_서버에_작은_요청이_오래_매달리지_않는다()
    {
        var stalled = new Stalled();
        var (quick, transfer) = (ServerDesk.Patience, ServerDesk.TransferPatience);
        try
        {
            ServerDesk.NewHttp = url => ServerDesk.Patient(stalled, url);
            (ServerDesk.Patience, ServerDesk.TransferPatience) = (TimeSpan.FromMilliseconds(150), TimeSpan.FromSeconds(2));
            TestApp.FreshDataDir();
            var desk = ServerDesk.Current;
            desk.SetServer("https://stalled.test");
            desk.Account.AccessToken = "tok";

            // 묻고 답하는 요청은 짧은 끝에서 그만두고 까닭을 말한다. 로그인은 그대로다.
            var clock = Stopwatch.StartNew();
            Assert.Contains("닿지 못했다", (await desk.BrowseAsync(null, null)).Problem);
            Assert.InRange(clock.ElapsedMilliseconds, 100, 1500);
            Assert.True(desk.SignedIn);

            // 파일을 올리는 요청은 더 오래 기다린다.
            var sample = Workspace.AddSample();
            var library = new LibraryDesk();
            LibraryDeskTests.Fill(sample, library);
            clock.Restart();
            var (problem, _) = await desk.RegisterAsync(library.Parts().Items[0], new("제목", "창작자", "조건"));
            Assert.Contains("닿지 못했다", problem);
            Assert.InRange(clock.ElapsedMilliseconds, 1800, 6000);
            Assert.Equal(["GET /v1/items", "POST /v1/uploads"], stalled.Asked);
        }
        finally
        {
            (ServerDesk.Patience, ServerDesk.TransferPatience) = (quick, transfer);
        }
    }

    [Fact]
    public async Task 로그인_표는_백업에_실리지_않는_자리에_두고_앞의_판의_것은_옮긴다()
    {
        FakeServer.Install();
        var secret = Path.Combine(Path.GetTempPath(), "km-nobackup-" + Guid.NewGuid().ToString("N"));
        try
        {
            // 앞의 판: 껍데기가 자리를 알려 주지 않았다. 저장 자리에 적는다.
            await SyncDeskTests.NewDeviceAsync("폰", first: true);
            var old = Path.Combine(AppInfo.DataDir, "account.json");
            Assert.Equal(AppInfo.DataDir, AppInfo.SecretDir);
            Assert.True(File.Exists(old));
            var token = ServerDesk.Current.Account.AccessToken;

            // 새 판: 껍데기가 백업하지 않는 자리를 알려 준다. 앱을 다시 열면 그리로 옮기고 그대로 들어와 있다.
            AppInfo.NoBackupDir = secret;
            ServerDesk.Reload();
            var moved = Path.Combine(secret, "KedMobile", "account.json");
            Assert.Equal(Path.GetDirectoryName(moved), AppInfo.SecretDir);
            Assert.True(ServerDesk.Current.SignedIn);
            Assert.Equal(token, ServerDesk.Current.Account.AccessToken);
            Assert.True(File.Exists(moved));
            Assert.False(File.Exists(old));

            // 그 뒤로는 그 자리에만 적는다. 저장 자리에는 로그인 표가 든 파일이 없다.
            await ServerDesk.Current.SignOutAsync();
            Assert.Null(await ServerDesk.Current.DevSignInAsync("ana", null, null));
            Assert.Contains(ServerDesk.Current.Account.AccessToken!, File.ReadAllText(moved));
            Assert.DoesNotContain(Directory.GetFiles(AppInfo.DataDir, "*", SearchOption.AllDirectories), file => File.ReadAllText(file).Contains(ServerDesk.Current.Account.AccessToken!));
        }
        finally
        {
            AppInfo.NoBackupDir = null;
            ServerDesk.Reload();
        }
    }

    [Fact]
    public async Task 상태를_물을_때마다_맞춤_기록을_읽지_않는다()
    {
        FakeServer.Install();
        await SyncDeskTests.NewDeviceAsync("PC", first: true);
        var sample = Workspace.AddSample();
        Assert.Null(await SyncDesk.Current.PublishAsync(sample, sample.Name));
        var state = Directory.GetFiles(Path.Combine(AppInfo.DataDir, "sync"), "state.json", SearchOption.AllDirectories).Single();

        // 기록 파일을 치워도 쥐고 있는 것으로 답한다 — 물을 때마다 읽지 않는다는 뜻이다.
        var aside = state + ".aside";
        File.Move(state, aside);
        Assert.Equal(SyncMark.Synced, SyncDesk.Current.StateOf(sample).Mark);
        Assert.Empty(SyncDesk.Current.RemoteOnly());
        File.Move(aside, state);

        // 쥔 것은 맞출 때마다 지금의 것이다: 고치면 대기가 보이고, 맞추면 서버와 같다. 적어 둔 것도 따라간다.
        await SyncDeskTests.EditAsync(sample, " 고쳤다.");
        await SyncDesk.Current.RefreshAsync(sample);
        Assert.Equal(SyncMark.Pending, SyncDesk.Current.StateOf(sample).Mark);
        Assert.Equal(Ked.Server.Client.SyncOutcome.Synced, (await SyncDesk.Current.SyncAsync(sample))!.Outcome);
        Assert.Equal(2, SyncDesk.Current.LinkOf(sample)!.Revision);
        Assert.Contains("\"revision\":2", File.ReadAllText(state));

        // 계정을 바꾸면 그쪽의 잇기를 다시 읽는다.
        await ServerDesk.Current.SignOutAsync();
        Assert.Null(await ServerDesk.Current.DevSignInAsync("ben", "벤", "OPEN-2"));
        Assert.Equal(SyncMark.LocalOnly, SyncDesk.Current.StateOf(sample).Mark);
        await ServerDesk.Current.SignOutAsync();
        Assert.Null(await ServerDesk.Current.DevSignInAsync("ana", null, null));
        Assert.Equal(SyncMark.Synced, SyncDesk.Current.StateOf(sample).Mark);
    }

    [AvaloniaFact]
    public async Task 목록이_다시_서도_보던_자리를_지킨다()
    {
        FakeServer.Install();
        await SyncDeskTests.NewDeviceAsync("PC", first: true);
        for (var i = 0; i < 6; i++) Workspace.AddSample();
        var main = new MainView();
        var window = new Window { Width = 360, Height = 420, Content = main };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        await SyncDesk.Current.Idle;
        Dispatcher.UIThread.RunJobs();
        var list = Assert.IsType<ProjectListView>(main.Current);
        list.Scroll.Offset = new Vector(0, 300);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(300, list.Scroll.Offset.Y);

        // 맞춤 상태가 바뀌어 목록이 다시 선다.
        Assert.Null(await SyncDesk.Current.PublishAsync(list.Projects[0], "올린 작품"));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(300, list.Scroll.Offset.Y);
    }
}
