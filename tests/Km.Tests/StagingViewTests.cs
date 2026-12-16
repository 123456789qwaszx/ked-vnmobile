using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Ked.Presentation.Core;
using Km.Ui.Views;
using Km.Ui.Work;

namespace Km.Tests;

/// <summary>본 제작 3단계 — 연출 화면. 화면 없이 PC에서 본다. 손가락으로 누르고 미는 것은 여기 없다.</summary>
public class StagingViewTests
{
    const string Line = "db01_005";   // 마루: 「모래 시장 제일의 흥정꾼, 마루 님이 납셨다! 길을 비켜라!」 자리 1 · 표정 1 · 연기 1

    sealed record Stage(Window Window, MainView Main, ProjectView Project);

    static Stage Open(double width = 360, double height = 800)
    {
        TestApp.FreshDataDir();
        Workspace.AddSample();
        var main = new MainView();
        var window = new Window { Width = width, Height = height, Content = main };
        window.Show();
        Jobs();
        Click(ByName(main, "Resume-sample-project"));
        return new Stage(window, main, (ProjectView)main.Current!);
    }

    static void Jobs() => Dispatcher.UIThread.RunJobs();
    static void Click(Button button) { button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Jobs(); }
    static Button ByName(Control root, string name) => root.GetVisualDescendants().OfType<Button>().First(b => b.Name == name);
    static Button? Find(Control root, string name) => root.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == name);
    static Button ByText(Control root, string text) => root.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == text);
    static StagingLineView LineView(Stage s) => (StagingLineView)s.Project.Body!;

    static void Shot(Window window, string name)
    {
        var dir = Environment.GetEnvironmentVariable("KM_SHOTS");
        if (string.IsNullOrEmpty(dir)) return;
        Directory.CreateDirectory(dir);
        Jobs();
        using var file = File.Create(Path.Combine(dir, name + ".png"));
        window.CaptureRenderedFrame()?.Save(file, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }

    static StagingLineView OpenLine(Stage s, string lineId)
    {
        Click(ByText(s.Project, "연출"));
        Click(ByName(s.Project, "Line-" + lineId));
        return LineView(s);
    }

    [AvaloniaFact]
    public void 줄_목록은_걸러도_번호가_그대로이고_에피소드를_바꾼다()
    {
        var s = Open();
        Click(ByText(s.Project, "연출"));
        var list = (StagingListView)s.Project.Body!;
        Assert.Equal("dune_bazaar_01_bazaar_01", list.Episode);
        Assert.Equal(12, list.ShownLines.Count);
        Shot(s.Window, "b3-list");

        Click(ByName(list, "Filter-none"));
        Assert.Equal(["db01_002", "db01_010"], list.ShownLines);
        var tenth = ByName(list, "Line-db01_010");
        Assert.Contains(tenth.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "10");
        Click(ByName(list, "Filter-all"));
        list.Search("박수");
        Jobs();
        Assert.Equal(["db01_007", "db01_008"], list.ShownLines);
        list.Search("");

        // 제목을 누르면 에피소드를 고른다. 뒤로 가기는 고르는 것부터 닫는다.
        Click(ByName(s.Project, "StageListTitle"));
        Assert.Empty(list.ShownLines);
        Assert.True(s.Main.Back());
        Assert.Equal(12, list.ShownLines.Count);
        Click(ByName(s.Project, "StageListTitle"));
        Click(ByName(list, "StageEp-dune_bazaar_01_bazaar_02"));
        Assert.Equal("dune_bazaar_01_bazaar_02", list.Episode);
        Assert.DoesNotContain("db01_001", list.ShownLines);

        // 줄 목록에서 뒤로는 프로젝트 홈이다.
        Assert.True(s.Main.Back());
        Assert.Equal(ProjectTab.Home, s.Project.Tab);
    }

    [AvaloniaFact]
    public void 대본에서_연출로_갔다_오면_쓰던_줄과_커서다()
    {
        var s = Open();
        var script = (ScriptView)s.Project.Body!;
        script.Boxes[4].Focus();
        script.Boxes[4].CaretIndex = 5;
        Jobs();
        Click(ByName(s.Project, "QuickStage"));

        var line = LineView(s);
        Assert.Equal(Line, line.LineId);
        Assert.Equal(5, line.View!.Number);
        Assert.Equal("마루", line.View.Speaker);
        // 아래 메뉴 자리에 재생과 확인이 선다.
        Assert.NotNull(Find(s.Project, "StageAtTime"));
        Assert.DoesNotContain(s.Project.GetVisualDescendants().OfType<Button>(), b => b.Content as string == "배정");

        Assert.True(s.Main.Back());
        Jobs();
        script = Assert.IsType<ScriptView>(s.Project.Body);
        Assert.True(script.Boxes[4].IsFocused);
        Assert.Equal(5, script.Boxes[4].CaretIndex);
        Assert.Contains(s.Project.GetVisualDescendants().OfType<Button>(), b => b.Content as string == "배정");
    }

    [AvaloniaFact]
    public void 낱말에_표정과_카메라를_걸고_카메라만_늦춘다()
    {
        var s = Open();
        var line = OpenLine(s, Line);
        var view = line.View!;
        Assert.Equal(3, view.Bars.Count);
        Shot(s.Window, "b3-line");

        // 낱말을 누르면 자리만 고른다. 아무것도 생기지 않는다.
        var word = view.Words.First(w => w.Label == "길을");
        var revision = s.Project.Desk!.Revision;
        Click(ByName(line, "Word-" + word.Position));
        Assert.Equal(Spot.Before(word.Position), line.Spot);
        Assert.Equal(revision, s.Project.Desk.Revision);

        // ＋ 연출 → 표정 → 표정 변경.
        Click(ByName(line, "StageAdd"));
        Assert.StartsWith("연출 추가", line.SheetTitle);
        Shot(s.Window, "b3-add-kind");
        Click(ByName(line, "AddKind-expression"));
        Click(ByName(line, "AddCmd-face"));
        Assert.NotNull(line.Form);
        line.Form!.Set("slot", "maru");
        line.Form.Set("face", "03");
        Shot(s.Window, "b3-add-form");
        Click(ByName(line, "ArgOk"));
        Assert.Null(line.SheetTitle);
        view = line.View!;
        var beat = Assert.Single(view.Anchors, a => a.Kind == LineAnchorKind.Text);
        Assert.Equal("길을", beat.Label);
        Assert.Equal((beat.Name, CommandKind.Expression), (line.Selected!.Value.Anchor, line.Selected.Value.Kind));
        var at = view.Frame(beat.At!.Value);
        Assert.Equal(at, line.Needle);

        // 같은 자리에 카메라. 꼭 적는 칸을 비우면 거절하고 시트는 그대로다.
        Click(ByName(line, "StageAdd"));
        Click(ByName(line, "AddKind-camera"));
        Click(ByName(line, "AddCmd-shot_zoom"));
        line.Form!.Set("zoom", "");
        Click(ByName(line, "ArgOk"));
        Assert.NotNull(line.SheetTitle);
        Assert.NotNull(line.NoticeText);
        line.Form.Set("zoom", "1.2");
        line.Form.Set("duration", "24fr");
        Click(ByName(line, "ArgOk"));
        var camera = line.Selected!.Value;
        Assert.Equal((beat.Name, CommandKind.Camera), (camera.Anchor, camera.Kind));

        // 카메라만 보기.
        Click(ByName(line, "Kind-camera"));
        Assert.Equal([CommandKind.Camera], line.Shown);
        Assert.Equal([CommandKind.Camera], line.Strip.Tracks.Select(t => t.Kind));

        // 지연 +1을 세 번. 표정은 제자리, 카메라는 3프레임 뒤. 바늘이 따라간다.
        for (var i = 0; i < 3; i++) Click(ByName(line, "DelayPlus1"));
        view = line.View!;
        var bar = view.Bar(camera)!;
        Assert.Equal(at + 3, view.Frame(bar.Start));
        Assert.Equal(at + 27, view.Frame(bar.Start + bar.Duration!.Value));
        Assert.Equal(at, view.Frame(view.Bars.First(b => b.Name == "face" && b.Anchor == beat.Name).Start));
        Assert.Equal(at + 3, line.Needle);
        Assert.Equal("3f", ByName(line, "DelayValue").Content);
        Shot(s.Window, "b3-camera");

        // 수로 적기, 되돌리기.
        Click(ByName(line, "DelayValue"));
        Assert.Equal("지연 (프레임)", line.SheetTitle);
        line.GetVisualDescendants().OfType<TextBox>().First(b => b.Name == "NumberBox").Text = "7";
        Click(ByName(line, "NumberOk"));
        Assert.Equal("7f", ByName(line, "DelayValue").Content);
        Click(ByName(s.Project, "StageUndo"));
        Assert.Equal("3f", ByName(line, "DelayValue").Content);
        Click(ByName(line, "LengthMinus5"));
        Assert.Equal("19f", ByName(line, "LengthValue").Content);

        // 바늘은 보는 것일 뿐이다.
        revision = s.Project.Desk.Revision;
        Click(ByName(line, "NeedleNext"));
        Assert.Equal(at + 4, line.Needle);
        Assert.Equal(revision, s.Project.Desk.Revision);

        // 타임라인의 막대를 누르면 그것을 고른다. 숨긴 종류는 목록에서 고르면 보인다.
        var item = line.Strip.Tracks[0].Items[0];
        line.Strip.Tap(new Point(item.X + 3, line.Strip.Tracks[0].Top + 10));
        Jobs();
        Assert.Equal(camera, line.Selected);
        Click(ByName(line, "StageList"));
        Assert.StartsWith("이 줄의 연출 5", line.SheetTitle);
        Shot(s.Window, "b3-list-sheet");
        // 뒤로 가기는 시트부터 닫는다.
        Assert.True(s.Main.Back());
        Assert.Null(line.SheetTitle);
        Assert.IsType<StagingLineView>(s.Project.Body);

        // 빼기 → 알림의 되돌리기.
        Click(ByName(line, "StageMore"));
        Click(ByName(line, "MoreRemove"));
        Assert.DoesNotContain(line.View!.Bars, b => b.Name == "shot_zoom");
        Click(ByName(line, "StageNoticeAction"));
        Assert.Contains(line.View!.Bars, b => b.Name == "shot_zoom");

        // 줄 목록에서 왔으니 뒤로는 줄 목록이다. 다시 열면 거르기와 고른 것이 남아 있다.
        Assert.True(s.Main.Back());
        Jobs();
        var list = Assert.IsType<StagingListView>(s.Project.Body);
        Click(ByName(list, "Line-" + Line));
        line = LineView(s);
        Assert.Equal([CommandKind.Camera], line.Shown);
    }

    [AvaloniaFact]
    public async Task 글이_바뀐_줄은_밀려난_박자를_새_낱말에_놓는다()
    {
        var s = Open();
        var line = OpenLine(s, Line);
        var desk = s.Project.Desk!;
        var story = s.Project.Session!;
        var word = line.View!.Words.First(w => w.Label == "길을");
        Assert.True(desk.Add(Line, Spot.Before(word.Position), "face", ["maru", "03"]).Ok);
        Jobs();
        var name = line.View!.Anchors.First(a => a.Kind == LineAnchorKind.Text).Name;

        // 작가가 그 낱말을 지운다. 화면은 합친 뒤에 스스로 다시 그린다.
        var card = story.Cards("dune_bazaar_01", "dune_bazaar_01_bazaar_01")[0].CardId;
        Assert.Null(story.SetLine(card, Line, "마루", "모래 시장 제일의 흥정꾼, 마루 님이 납셨다! 어서 비켜라!"));
        await story.MergeAsync();
        Jobs();
        Assert.NotNull(line.View!.Review);
        Assert.True(line.View.Anchor(name)!.Lost);
        Shot(s.Window, "b3-review");

        // 박자 옮기기 → 낱말. 자리(시작 · 끝)는 받지 않는다.
        Click(ByName(line, "LostMove-" + name));
        Assert.NotNull(line.PickPrompt);
        Click(ByName(line, "Spot-start"));
        Assert.NotNull(line.PickPrompt);
        Assert.NotNull(line.NoticeText);
        var target = line.View.Words.First(w => w.Label == "어서");
        Click(ByName(line, "Word-" + target.Position));
        Assert.Null(line.PickPrompt);
        Assert.Null(line.View!.Review);
        Assert.Equal("어서", line.View.Anchor(name)!.Label);
        Assert.Null(story.Mark(Line).Badge);
    }

    [AvaloniaFact]
    public void 고른_막대만_끌린다_몸통은_지연_오른쪽_끝은_길이()
    {
        var s = Open();
        var line = OpenLine(s, "db01_009");   // 카메라 둘(돌리 · 트랙)이 「시작」에 나란히 있다
        var strip = line.Strip;
        var track = strip.Tracks.First(t => t.Kind == CommandKind.Camera);
        var item = track.Items[0];
        var body = new Point(item.X + 10, track.Top + item.Lane * TimelineStrip.Lane + 10);

        // 고르지 않은 막대는 끌리지 않는다.
        Assert.False(strip.BeginDrag(body));
        strip.Tap(body);
        Jobs();
        var picked = line.Selected!.Value;
        var before = line.View!.Bar(picked)!;
        var revision = s.Project.Desk!.Revision;

        // 몸통을 4프레임만큼 오른쪽으로. 끄는 동안에는 아무것도 적지 않는다.
        track = strip.Tracks.First(t => t.Kind == CommandKind.Camera);
        item = track.Items.First(i => i.Bars.Any(b => b.Address == picked));
        body = new Point(item.X + 10, track.Top + item.Lane * TimelineStrip.Lane + 10);
        Assert.True(strip.BeginDrag(body));
        Assert.Equal(TimelineStrip.DragKind.Move, strip.Dragging);
        strip.MoveDrag(body, body + new Vector(4 * strip.PxPerFrame + 1, 0));
        Assert.Equal(4, strip.DragFrames);
        Assert.Equal(revision, s.Project.Desk.Revision);
        Assert.True(strip.EndDrag());
        Jobs();
        var pushedNotice = line.NoticeText ?? "";
        var after = line.View!.Bar(picked)!;
        Assert.Equal(4, (int)MathF.Round((after.Delay - before.Delay) * 30));
        Assert.Equal(line.View.Frame(after.Start), line.Needle);
        Assert.Equal(revision + 1, s.Project.Desk.Revision);

        // 왼쪽으로는 앞선 기다림까지만 간다.
        track = strip.Tracks.First(t => t.Kind == CommandKind.Camera);
        item = track.Items.First(i => i.Bars.Any(b => b.Address == picked));
        body = new Point(item.X + 10, track.Top + item.Lane * TimelineStrip.Lane + 10);
        Assert.True(strip.BeginDrag(body));
        strip.MoveDrag(body, body - new Vector(200 * strip.PxPerFrame, 0));
        Assert.Equal(-4, strip.DragFrames);
        Assert.True(strip.EndDrag());
        Jobs();
        Assert.Equal(before.Delay, line.View!.Bar(picked)!.Delay, 3);
        // 같은 자리의 뒤 연출은 이것보다 앞설 수 없다 — 늦출 때 함께 밀렸고, 그렇게 밀렸다고 알렸다.
        Assert.Contains("함께 밀렸다", pushedNotice);

        // 오른쪽 끝을 끌면 길이다. 시작은 그대로다.
        track = strip.Tracks.First(t => t.Kind == CommandKind.Camera);
        item = track.Items.First(i => i.Bars.Any(b => b.Address == picked));
        var edge = new Point(item.X + item.Width - 4, track.Top + item.Lane * TimelineStrip.Lane + 10);
        Assert.True(strip.BeginDrag(edge));
        Assert.Equal(TimelineStrip.DragKind.Resize, strip.Dragging);
        strip.MoveDrag(edge, edge + new Vector(6 * strip.PxPerFrame, 0));
        Assert.Equal(6, strip.DragFrames);
        Shot(s.Window, "b3-drag");
        Assert.True(strip.EndDrag());
        Jobs();
        var resized = line.View!.Bar(picked)!;
        // 25.5프레임이던 막대다 — 끝이 프레임에 맞춰 26 + 6 = 32가 된다.
        Assert.Equal(25.5f, before.Duration!.Value * 30, 2);
        Assert.Equal(32f, resized.Duration!.Value * 30, 2);
        Assert.Equal(before.Start, resized.Start, 3);

        // 제자리에서 놓으면 누른 것이다 — 아무것도 바뀌지 않는다.
        revision = s.Project.Desk.Revision;
        Assert.True(strip.BeginDrag(body));
        Assert.False(strip.EndDrag());
        Assert.Equal(revision, s.Project.Desk.Revision);
    }

    [AvaloniaTheory]
    [InlineData(320, 640)]
    [InlineData(360, 640)]
    [InlineData(412, 915)]
    public void 좁은_화면에서도_대사와_타임라인과_아래_단추가_보인다(double width, double height)
    {
        var s = Open(width, height);
        var line = OpenLine(s, "db01_009");
        line.Strip.Tap(new Point(line.Strip.Tracks[0].Items[0].X + 3, line.Strip.Tracks[0].Top + 10));
        Jobs();
        Assert.NotNull(line.Selected);
        Shot(s.Window, $"b3-{width}x{height}");
        // 가로로 넘치지 않는다 — 아래의 두 단추가 창 안에 있다.
        var atTime = ByName(s.Project, "StageAtTime");
        var right = atTime.TranslatePoint(new Point(atTime.Bounds.Width, 0), s.Window)!.Value.X;
        Assert.True(right <= width + 0.5, $"아래 단추의 오른쪽 끝 {right} > {width}");
        var plus = ByName(line, "DelayPlus5");
        var corner = plus.TranslatePoint(new Point(plus.Bounds.Width, plus.Bounds.Height), s.Window)!.Value;
        Assert.True(corner.X <= width + 0.5, $"지연 +5의 오른쪽 끝 {corner.X} > {width}");
        // 고른 연출의 지연은 스크롤하지 않아도 보인다. 대사도 그대로 보인다.
        Assert.True(corner.Y <= atTime.TranslatePoint(new Point(0, 0), s.Window)!.Value.Y + 0.5, "지연 단추가 아래 막대에 가린다");
        var word = line.GetVisualDescendants().OfType<Button>().First(b => b.Name == "Spot-start");
        Assert.True(word.TranslatePoint(new Point(0, 0), s.Window)!.Value.Y > 0);
    }
}
