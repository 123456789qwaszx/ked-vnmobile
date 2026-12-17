using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Ked.Server.Client;
using Km.Ui.Views;
using Km.Ui.Work;
using ProjectView = Km.Ui.Views.ProjectView;

namespace Km.Tests;

/// <summary>두 파일을 견주기 — 고르기 전에, 되찾기 전에 내용을 본다.</summary>
public class FilePeekTests
{
    static string Temp(string name, string? text)
    {
        var file = Path.Combine(Path.GetTempPath(), "km-peek-" + Guid.NewGuid().ToString("N"), name);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        if (text is not null) File.WriteAllText(file, text);
        return file;
    }

    [Fact]
    public void 글은_다른_줄만_낸다()
    {
        var same = string.Join("\n", Enumerable.Range(1, 400).Select(n => $"같은 줄 {n}"));
        var mine = Temp("a.yarn", $"title: 시장\n---\n{same}\n마루: 폰에서 고친 대사다. #line:db01_005\n다인: 그대로다. #line:db01_006\n{same}\n끝에 폰에서 붙인 줄\n");
        var theirs = Temp("a.yarn", $"title: 시장\n---\n{same}\n마루: PC에서 고친 대사다. #line:db01_005\n다인: 그대로다. #line:db01_006\n{same}\n");
        var peek = FilePeeks.Compare(mine, theirs, "stories/a/exported/yarn/a.yarn");
        Assert.Equal(PeekKind.Text, peek.Kind);
        Assert.Equal(2, peek.Hunks.Count);
        // 줄 번호 표는 떼고 보인다.
        Assert.Equal(["마루: 폰에서 고친 대사다."], peek.Hunks[0].Mine);
        Assert.Equal(["마루: PC에서 고친 대사다."], peek.Hunks[0].Theirs);
        Assert.Equal(["끝에 폰에서 붙인 줄"], peek.Hunks[1].Mine);
        Assert.Empty(peek.Hunks[1].Theirs);
        Assert.Null(peek.Note);

        // 줄 끝만 다르면 다른 곳이 없다고 알린다. 한쪽에 없으면 있는 쪽의 줄이 다 다른 곳이다.
        var crlf = Temp("b.json", "{\r\n  \"text\": \"같다\"\r\n}\r\n");
        var lf = Temp("b.json", "{\n  \"text\": \"같다\"\n}\n");
        var equal = FilePeeks.Compare(crlf, lf, "b.json");
        Assert.Empty(equal.Hunks);
        Assert.NotNull(equal.Note);
        var gone = FilePeeks.Compare(lf, null, "b.json");
        Assert.Equal((null, 3), (gone.TheirsSize, Assert.Single(gone.Hunks).Mine.Count));

        // 많이 다르면 앞의 것만 보이고 나머지는 수로 알린다.
        var many = FilePeeks.Compare(Temp("c.txt", string.Join("\n", Enumerable.Range(1, 60).Select(n => n % 2 == 0 ? $"줄 {n}" : $"이쪽 {n}"))),
            Temp("c.txt", string.Join("\n", Enumerable.Range(1, 60).Select(n => n % 2 == 0 ? $"줄 {n}" : $"저쪽 {n}"))), "c.txt");
        Assert.Equal((12, 18), (many.Hunks.Count, many.MoreHunks));
        var long1 = FilePeeks.Compare(Temp("d.txt", string.Join("\n", Enumerable.Range(1, 30).Select(n => $"이쪽 {n}"))), Temp("d.txt", "저쪽"), "d.txt");
        Assert.Equal((8, 22), (long1.Hunks[0].Mine.Count, long1.Hunks[0].MineMore));
    }

    [Fact]
    public void 그림과_그_밖의_파일()
    {
        TestApp.FreshDataDir();
        var png = Directory.GetFiles(Workspace.AddSample().Folder, "*.png", SearchOption.AllDirectories)[0];
        var image = FilePeeks.Compare(png, null, "assets/backgrounds/x.png");
        Assert.Equal((PeekKind.Image, png, null), (image.Kind, image.MineFile, image.TheirsFile));
        Assert.Null(image.TheirsSize);

        var binary = Temp("a.wav", null);
        File.WriteAllBytes(binary, [82, 73, 70, 70, 0, 0, 0, 1, 2, 3]);
        var other = FilePeeks.Compare(binary, binary, "assets/audio/a.wav");
        Assert.Equal((PeekKind.Other, 10L), (other.Kind, other.MineSize));
        Assert.NotNull(other.Note);
        Assert.NotNull(FilePeeks.Compare(null, null, "없는 것.txt").Note);
    }
}

/// <summary>고르기 전에 내용을 보고, 고르지 않은 쪽을 되찾는다. 서버는 흉내이고 맞추는 라이브러리는 진짜다.</summary>
public class KeptTests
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

    /// <summary>PC와 폰이 같은 줄을 다르게 고쳐, 폰에 고를 것이 선 데서 시작한다.</summary>
    static async Task<(FakeServer Server, string PcDir, ProjectEntry OnPc, string PhoneDir, ProjectEntry OnPhone)> ClashAsync()
    {
        var server = FakeServer.Install();
        SyncDesk.SaveDelay = TimeSpan.FromMilliseconds(20);
        var pcDir = await SyncDeskTests.NewDeviceAsync("PC", first: true);
        var sample = Workspace.AddSample();
        Assert.Null(await SyncDesk.Current.PublishAsync(sample, sample.Name));
        var phoneDir = await SyncDeskTests.NewDeviceAsync(SyncDeskTests.Phone, first: false);
        await SyncDesk.Current.SyncAllAsync();
        var (onPhone, problem) = await SyncDesk.Current.FetchAsync(SyncDesk.Current.RemoteOnly()[0]);
        Assert.True(onPhone is not null, problem);
        await SyncDeskTests.EditAsync(onPhone!, " 폰에서 고쳤다.");
        SyncDeskTests.Use(pcDir, "PC");
        await SyncDeskTests.EditAsync(sample, " PC에서 고쳤다.");
        Assert.Equal(SyncOutcome.Synced, (await SyncDesk.Current.SyncAsync(sample))!.Outcome);
        SyncDeskTests.Use(phoneDir, SyncDeskTests.Phone);
        Assert.Equal(SyncOutcome.Conflicts, (await SyncDesk.Current.SyncAsync(onPhone!))!.Outcome);
        return (server, pcDir, sample, phoneDir, onPhone!);
    }

    [Fact]
    public async Task 고르기_전에_두_쪽의_다른_대사를_보고_고르지_않은_쪽을_되찾는다()
    {
        var (server, pcDir, onPc, phoneDir, onPhone) = await ClashAsync();
        var desk = SyncDesk.Current;

        // 내보낸 대사를 견주면 엇갈린 대사 한 줄이 그대로 보인다. 원고도 그 줄만 다르다.
        var yarn = desk.ConflictsOf(onPhone).First(c => ConflictView.What(c.Path).StartsWith("내보낸", StringComparison.Ordinal));
        var peek = desk.PeekConflict(onPhone, yarn);
        var hunk = Assert.Single(peek.Hunks);
        Assert.EndsWith("폰에서 고쳤다.", Assert.Single(hunk.Mine));
        Assert.EndsWith("PC에서 고쳤다.", Assert.Single(hunk.Theirs));
        var story = desk.ConflictsOf(onPhone).First(c => ConflictView.What(c.Path) == "원고");
        var line = Assert.Single(desk.PeekConflict(onPhone, story).Hunks).Theirs[0];
        Assert.EndsWith("PC에서 고쳤다.", line);   // 원고의 대사 줄은 대사만 보인다
        Assert.DoesNotContain("\"text\"", line);

        // 한꺼번에 「다른 기기의 것」. 폰의 것이 한 묶음으로 밀려난다.
        var count = desk.ConflictsOf(onPhone).Count;
        Assert.Null(desk.Resolve(onPhone, null, keepMine: false));
        var kept = desk.KeptOf(onPhone);
        Assert.Equal(count, kept.Count);
        Assert.Single(kept.Select(file => file.At).Distinct());
        Assert.All(kept, file => Assert.Null(file.Device));
        Assert.Equal(SyncOutcome.Synced, (await desk.SyncAsync(onPhone))!.Outcome);
        Assert.EndsWith(" PC에서 고쳤다.", SyncDeskTests.FirstLine(onPhone));

        // 밀려난 것을 지금 것과 견준다 — 앞쪽이 지금(PC의 글), 뒤쪽이 밀려난 폰의 글이다.
        var keptYarn = kept.First(file => file.Path == yarn.Path);
        var back = Assert.Single(desk.PeekKept(onPhone, keptYarn).Hunks);
        Assert.EndsWith("PC에서 고쳤다.", back.Mine[0]);
        Assert.EndsWith("폰에서 고쳤다.", back.Theirs[0]);

        // 묶음을 되찾는다. 폰의 글이 돌아오고, 서 있던 PC의 글이 밀려난 것이 된다. 조금 뒤에 스스로 올라가 PC가 받는다.
        var head = server.HeadOf(onPc.Name);
        Assert.Null(desk.Restore(onPhone, kept));
        Assert.EndsWith(" 폰에서 고쳤다.", SyncDeskTests.FirstLine(onPhone));
        Assert.Equal(count, desk.KeptOf(onPhone).Count);
        await desk.Idle;
        Assert.Equal(head + 1, server.HeadOf(onPc.Name));
        Assert.Equal(SyncMark.Synced, desk.StateOf(onPhone).Mark);
        SyncDeskTests.Use(pcDir, "PC");
        await SyncDesk.Current.SyncAllAsync();
        Assert.EndsWith(" 폰에서 고쳤다.", SyncDeskTests.FirstLine(onPc));
        // 게임 폴더의 대사도 함께 돌아왔다 — 묶음째 되찾았기 때문이다.
        Assert.Contains(Directory.GetFiles(Path.Combine(onPc.Folder, "game"), "*.yarn", SearchOption.AllDirectories), file => File.ReadAllText(file).Contains("폰에서 고쳤다"));

        // 폰: 비우면 되찾을 것이 없다. 폴더는 그대로다.
        SyncDeskTests.Use(phoneDir, SyncDeskTests.Phone);
        SyncDesk.Current.ForgetKept(onPhone);
        Assert.Empty(SyncDesk.Current.KeptOf(onPhone));
        Assert.EndsWith(" 폰에서 고쳤다.", SyncDeskTests.FirstLine(onPhone));
    }

    [AvaloniaFact]
    public async Task 화면에서_내용을_보고_고르고_밀려난_것을_되찾는다()
    {
        var (server, _, onPc, _, onPhone) = await ClashAsync();
        var main = new MainView();
        var window = new Window { Width = 360, Height = 800, Content = main };
        window.Show();
        Jobs(); await SyncDesk.Current.Idle; Jobs();
        Click(ByName(main, "Project-" + onPhone.Id));
        var home = Assert.IsType<ProjectView>(main.Current);
        Assert.False(Has(home, "HomeKept"));
        Click(ByName(home, "HomeSync"));
        var pick = Assert.IsType<ConflictView>(main.Current);

        // 맨 위에 원고가 선다. 내용 보기를 누르면 엇갈린 대사가 보인다.
        Assert.False(Says(pick, "PC에서 고쳤다."));
        Click(ByName(pick, "ConflictPeek-0"));
        Assert.True(Says(pick, "폰에서 고쳤다.") && Says(pick, "PC에서 고쳤다."));
        Shot(window, "b7-conflict-peek");
        Click(ByName(pick, "ConflictPeek-0"));
        Assert.False(Says(pick, "PC에서 고쳤다."));

        Click(ByName(pick, "ConflictAllTheirs"));
        await pick.Working; Jobs();
        Assert.Equal("고른 대로 맞췄다.", pick.NoticeText);
        Click(pick.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == "←"));
        home = Assert.IsType<ProjectView>(main.Current);
        Assert.EndsWith(" PC에서 고쳤다.", SyncDeskTests.FirstLine(onPhone));

        // 프로젝트 홈에 「밀려난 것」이 선다.
        Assert.True(Says(home, "밀려난 것"));
        Shot(window, "b7-home-kept");
        Click(ByName(home, "HomeKept"));
        var kept = Assert.IsType<KeptView>(main.Current);
        Shot(window, "b7-kept");
        Click(ByName(kept, "KeptPeek-0-0"));
        Assert.True(Says(kept, "지금 폴더의 것") && Says(kept, "폰에서 고쳤다."));
        Shot(window, "b7-kept-peek");

        // 묶음째 되찾는다. 돌아가면 작품이 다시 열려 있고 폰의 글이다.
        var head = server.HeadOf(onPc.Name);
        Click(ByName(kept, "KeptRestoreGroup-0"));
        Assert.Contains("되찾았다", kept.NoticeText);
        Assert.EndsWith(" 폰에서 고쳤다.", SyncDeskTests.FirstLine(onPhone));
        await SyncDesk.Current.Idle; Jobs();
        Assert.Equal(head + 1, server.HeadOf(onPc.Name));
        Click(ByName(kept, "KeptBack"));
        home = Assert.IsType<ProjectView>(main.Current);
        Assert.True(Says(home, "서버와 같다"));

        // 비우기는 두 번 눌러야 한다.
        Click(ByName(home, "HomeKept"));
        kept = Assert.IsType<KeptView>(main.Current);
        Click(ByName(kept, "KeptForget"));
        Assert.NotEmpty(SyncDesk.Current.KeptOf(onPhone));
        Click(ByName(kept, "KeptForget"));
        Assert.Empty(SyncDesk.Current.KeptOf(onPhone));
        Click(ByName(kept, "KeptBack"));
        Assert.False(Has(Assert.IsType<ProjectView>(main.Current), "HomeKept"));
    }
}
