using Vn.Authoring.Model;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Km.Ui.Views;
using Km.Ui.Work;

namespace Km.Tests;

/// <summary>본 제작 2단계 — 대본 화면. 화면 없이 PC에서 본다. 화면 키보드와 한글 조합은 여기 없다.</summary>
public class ScriptViewTests
{
    sealed record Stage(Window Window, MainView Main, ProjectView Project, ScriptView Script);

    static Stage Open(bool fresh = true)
    {
        if (fresh) { TestApp.FreshDataDir(); Workspace.AddSample(); }
        var main = new MainView();
        var window = new Window { Width = 360, Height = 800, Content = main };
        window.Show();
        Jobs();
        Click(main.GetVisualDescendants().OfType<Button>().First(b => b.Name == "Resume-sample-project"));
        var project = (ProjectView)main.Current!;
        return new Stage(window, main, project, (ScriptView)project.Body!);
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
        using var file = File.Create(Path.Combine(dir, name + ".png"));
        window.CaptureRenderedFrame()?.Save(file, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }

    [AvaloniaFact]
    public void 이어서_쓰기는_첫_에피소드의_줄을_칸마다_보이고_연출_표시를_단다()
    {
        var s = Open();
        Assert.Equal("dune_bazaar_01_bazaar_01", s.Script.Episode);
        Assert.Equal(12, s.Script.Boxes.Count);
        Assert.StartsWith("모래 언덕 너머", s.Script.Boxes[0].Text);
        Assert.Equal("", s.Script.SpeakerOf(0));
        Assert.Equal("마루", s.Script.SpeakerOf(4));
        Assert.Equal(["●"], s.Script.BadgesOf(0));          // db01_001에는 연출이 있다
        Assert.Empty(s.Script.BadgesOf(1));                  // db01_002에는 없다
        Assert.Equal("기기에 저장됨", s.Script.SaveText);
        Shot(s.Window, "b2-script");
    }

    [AvaloniaFact]
    public async Task 쓰다_멈추면_저장하고_줄을_떠나면_합쳐서_딱지가_붙는다()
    {
        var s = Open();
        var box = s.Script.Boxes[4];
        box.Focus();
        box.CaretIndex = (box.Text ?? "").Length;
        s.Window.KeyTextInput(" 어서!");
        Assert.Equal("쓰는 중", s.Script.SaveText);
        Assert.True(s.Script.SaveNow());                    // 멈춘 것으로 친다
        Assert.Equal("기기에 저장됨", s.Script.SaveText);
        Assert.Equal(["●"], s.Script.BadgesOf(4));          // 저장만으로는 합치지 않는다

        s.Script.Boxes[5].Focus();                          // 그 줄을 떠난다
        Jobs();
        await s.Script.Merging;
        Jobs();
        Assert.Contains("다시 볼 것", s.Script.BadgesOf(4));
        var again = StorySession.Open(s.Project.Project, s.Project.Story!);
        Assert.EndsWith(" 어서!", again.Rows(again.Cards("dune_bazaar_01", "dune_bazaar_01_bazaar_01")[0].CardId)[4].Text);
        Shot(s.Window, "b2-badge");
    }

    [AvaloniaFact]
    public void Enter는_아래에_줄을_세우고_지운_줄은_되돌리기로_살린다()
    {
        var s = Open();
        var box = s.Script.Boxes[2];
        box.Focus();
        s.Window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Jobs();
        Assert.Equal(13, s.Script.Boxes.Count);
        Assert.True(s.Script.Boxes[3].IsFocused);
        s.Window.KeyTextInput("새로 쓴 줄");
        s.Script.SaveNow();
        var id = s.Script.LineIds[3];
        Assert.Equal("새로 쓴 줄", s.Project.Session!.Rows(s.Project.Session.Cards("dune_bazaar_01", s.Script.Episode)[0].CardId)[3].Text);

        s.Script.DeleteAt(3);
        Jobs();
        Assert.Equal(12, s.Script.Boxes.Count);
        Assert.Contains("지웠다", s.Script.NoticeText);
        Click(ByName(s.Project, "ScriptNoticeAction"));     // 되돌리기
        Assert.Equal(13, s.Script.Boxes.Count);
        Assert.Equal(id, s.Script.LineIds[3]);
        Assert.Equal("새로 쓴 줄", s.Script.Boxes[3].Text);
    }

    [AvaloniaFact]
    public void 띠와_전체_화자에서_화자를_바꿔도_커서가_그대로다()
    {
        var s = Open();
        var box = s.Script.Boxes[4];
        box.Focus();
        box.CaretIndex = 3;
        Click(ByName(s.Script, "Quick2"));                  // 최근 화자의 둘째: 다인
        Assert.Equal("다인", s.Script.SpeakerOf(4));
        Assert.True(box.IsFocused);
        Assert.Equal(3, box.CaretIndex);

        s.Script.PickSpeakerAt(4);
        Jobs();
        var picker = Assert.IsType<SpeakerPickView>(s.Main.Current);
        picker.Search("ㅅㄹ");
        Jobs();
        Click(ByName(picker, "Speaker-서리"));
        Assert.IsType<ProjectView>(s.Main.Current);
        Assert.Equal("서리", s.Script.SpeakerOf(4));
        Assert.True(s.Script.Boxes[4].IsFocused);
        Assert.Equal(3, s.Script.Boxes[4].CaretIndex);
        var card = s.Project.Session!.Cards("dune_bazaar_01", s.Script.Episode)[0].CardId;
        Assert.Equal("서리", s.Project.Session.Rows(card)[4].Speaker);

        s.Script.PickSpeakerAt(4);
        Jobs();
        Click(ByName((Control)s.Main.Current!, "SpeakerNarration"));
        Assert.Equal("", s.Script.SpeakerOf(4));
        Shot(s.Window, "b2-speaker");
    }

    [AvaloniaFact]
    public void 목차로_다른_에피소드에_다녀오면_쓰던_줄과_고른_범위로_돌아온다()
    {
        var s = Open();
        var box = s.Script.Boxes[6];
        box.Focus();
        box.SelectionStart = 2;
        box.SelectionEnd = 5;
        s.Script.OpenTocForTest();
        Jobs();
        var toc = Assert.IsType<TocView>(s.Main.Current);
        Shot(s.Window, "b2-toc");
        toc.Search("ㅊㅁ");                                // 장면 「상회의 천막 안」
        Jobs();
        Assert.Contains("ep:dune_bazaar_01_camp_01", toc.Shown);
        Assert.Contains("ep:dune_bazaar_01_camp_2_02", toc.Shown);
        Assert.DoesNotContain("ep:dune_bazaar_01_bazaar_01", toc.Shown);
        Click(ByName(toc, "Ep-dune_bazaar_01_camp_2_02"));
        Assert.Equal("dune_bazaar_01_camp_2_02", s.Script.Episode);
        Assert.Equal(15, s.Script.Boxes.Count);            // 제 카드 13줄과 분기 카드 2줄
        Assert.True(s.Script.Away);
        Assert.Equal("쓰던 곳으로", s.Script.BackName);
        Shot(s.Window, "b2-away");

        Assert.True(s.Main.Back());                        // 기기의 뒤로 → 쓰던 곳
        Jobs();
        Assert.Equal("dune_bazaar_01_bazaar_01", s.Script.Episode);
        Assert.False(s.Script.Away);
        Assert.True(s.Script.Boxes[6].IsFocused);
        Assert.Equal((2, 5), (s.Script.Boxes[6].SelectionStart, s.Script.Boxes[6].SelectionEnd));
        Assert.Equal(ProjectTab.Script, s.Project.Tab);
    }

    [AvaloniaFact]
    public void 프로젝트를_나갔다_이어서_쓰면_마지막_줄과_커서로_돌아온다()
    {
        var s = Open();
        s.Script.GoEpisode("dune_bazaar_01", "dune_bazaar_01_camp_01");
        Jobs();
        Assert.True(s.Main.Back());                        // 쓰던 곳(첫 에피소드)으로
        Jobs();
        var box = s.Script.Boxes[5];
        box.Focus();
        box.CaretIndex = 1;
        s.Script.SaveNow();
        Assert.True(s.Main.Back());                        // 홈
        Assert.True(s.Main.Back());                        // 목록
        Jobs();
        Assert.Equal("모래 시장 1편 › 모래 시장의 거리 › 흥정꾼 납시오 · 6번째 줄", AppState.Place("sample-project").Where);

        var again = Open(fresh: false);
        Jobs();
        Assert.True(again.Script.Boxes[5].IsFocused);
        Assert.Equal(1, again.Script.Boxes[5].CaretIndex);
    }

    [AvaloniaFact]
    public void 글자를_고르면_서식_띠가_서고_서식은_글_칸_위에_겹쳐_선다()
    {
        var s = Open();
        var box = s.Script.Boxes[4];   // 「모래 시장 제일의 흥정꾼, 마루 님이 납셨다! 길을 비켜라!」
        box.Focus();
        Jobs();
        Assert.Equal("speaker", s.Script.BarKind);

        var at = box.Text!.IndexOf("흥정꾼", StringComparison.Ordinal);
        box.SelectionStart = at;
        box.SelectionEnd = at + 3;
        Jobs();
        Assert.Equal("format", s.Script.BarKind);

        // 굵게. 고른 범위와 초점은 그대로다.
        Click(ByName(s.Project, "FmtBold"));
        var span = Assert.Single(s.Script.ShownMarksOf(4));
        Assert.Equal((at, 3, true), (span.Start, span.Length, span.Look.Bold));
        Assert.True(box.IsFocused);
        Assert.Equal((at, at + 3), (box.SelectionStart, box.SelectionEnd));
        Assert.Equal("쓰는 중", s.Script.SaveText);

        // 글자색 — 색 띠로 바뀌고, 고르면 입는다.
        Click(ByName(s.Project, "FmtColor"));
        Assert.Equal("swatch", s.Script.BarKind);
        Click(ByName(s.Project, "Swatch-blue"));
        Assert.Equal(WriterSwatch.All.First(w => w.Key == "blue").Text, Assert.Single(s.Script.ShownMarksOf(4)).Look.Color);
        Click(ByName(s.Project, "SwatchBack"));
        Assert.Equal("format", s.Script.BarKind);
        Click(ByName(s.Project, "FmtFill"));
        Click(ByName(s.Project, "Swatch-yellow"));
        Click(ByName(s.Project, "SwatchBack"));
        Click(ByName(s.Project, "FmtStrike"));
        Shot(s.Window, "b2-format");

        // 고른 것을 풀면 화자 띠로 돌아온다. 앞에 글을 치면 모델에 넣기 전에도 서식이 따라 밀린다.
        box.SelectionStart = box.SelectionEnd = 0;
        box.CaretIndex = 0;
        Jobs();
        Assert.Equal("speaker", s.Script.BarKind);
        s.Window.KeyTextInput("아! ");
        Assert.Equal(at + 3, Assert.Single(s.Script.ShownMarksOf(4)).Start);
        Assert.True(s.Script.SaveNow());
        Assert.Equal(at + 3, Assert.Single(s.Script.ShownMarksOf(4)).Start);
        Assert.Equal("기기에 저장됨", s.Script.SaveText);
        Shot(s.Window, "b2-format-after");

        // 지움.
        box.SelectionStart = 0;
        box.SelectionEnd = box.Text!.Length;
        Jobs();
        Click(ByName(s.Project, "FmtClear"));
        Assert.Empty(s.Script.ShownMarksOf(4));

        // 되돌리기는 프로젝트의 것이다 — 걷은 서식이 돌아온다.
        s.Script.Undo();
        Jobs();
        Assert.NotEmpty(s.Script.ShownMarksOf(4));
    }
}
