using Km.Ui.Hangul;

namespace Km.Tests;

public class HangulSessionTests
{
    [Fact]
    public void 적어_둔_글과_과제_결과를_되살린다()
    {
        TestApp.FreshDataDir();
        var a = new HangulSession();
        a.Data.Lines[1].Text = "고친 대사";
        a.Data.FocusId = "m10";
        a.Data.CaretStart = 3;
        a.Data.CaretEnd = 5;
        a.Data.Enter = EnterMode.Newline;
        a.Task("enter").Result = "bad";
        a.Task("enter").Note = "키보드가 깜빡였다";
        Assert.Null(a.Save());

        var b = new HangulSession();
        Assert.True(b.Load());
        Assert.Equal("고친 대사", b.Data.Lines[1].Text);
        Assert.Equal("m10", b.Data.FocusId);
        Assert.Equal((3, 5), (b.Data.CaretStart, b.Data.CaretEnd));
        Assert.Equal(EnterMode.Newline, b.Data.Enter);
        Assert.Equal("bad", b.Task("enter").Result);
    }

    [Fact]
    public void 적어_둔_것이_없으면_처음의_글이다()
    {
        TestApp.FreshDataDir();
        var s = new HangulSession();
        Assert.False(s.Load());
        Assert.Equal(6, s.Data.Lines.Count);
        Assert.Contains("가르킨다", s.Data.Lines[0].Text);
    }

    [Fact]
    public void 새_줄은_고른_줄_바로_아래에_선다()
    {
        var s = new HangulSession();
        var line = s.AddAfter("m12");
        Assert.Equal(4, s.Data.Lines.IndexOf(line));
        Assert.Equal("", line.Speaker);
        Assert.NotEqual(s.AddAfter("m12").Id, line.Id);
    }

    [Fact]
    public void 결과_글에_과제와_앱이_센_것과_기록이_들어간다()
    {
        var s = new HangulSession();
        s.Task("fix").Result = "ok";
        s.Task("enter").Result = "bad";
        s.Task("enter").Note = "조합이 끊겼다";
        s.Data.EnterCount = 4;
        s.Data.KeyboardDips = 2;
        s.Log("키보드 열림 · 높이 300");
        var report = s.Report();
        Assert.Contains("긴 문단 한가운데에서 받침을 고친다: 됨", report);
        Assert.Contains("줄을 바꾼다: 안 됨 — 조합이 끊겼다", report);
        Assert.Contains("키보드 위의 띠: 안 해 봄", report);
        Assert.Contains("Enter로 줄을 바꾼 횟수: 4", report);
        Assert.Contains("내려갔다 올라온 횟수: 2", report);
        Assert.Contains("앞 줄의 글이 달라진 횟수: 0", report);
        Assert.Contains("이 기기는 알려 주지 않는다", report);
        Assert.Contains("키보드 열림 · 높이 300", report);
        Assert.Contains("판:", report);
    }

    [Fact]
    public void 기록은_끝의_이백_줄만_남긴다()
    {
        var s = new HangulSession();
        for (var i = 0; i < 260; i++) s.Log("줄 " + i);
        Assert.Equal(HangulSession.LogLimit, s.Data.Log.Count);
        Assert.EndsWith("줄 259", s.Data.Log[^1]);
    }

    [Fact]
    public void 글_칸_하나의_글은_화자와_대사를_한_줄씩_적는다()
    {
        var text = HangulSession.ToArea(new HangulSession().Data.Lines);
        var lines = text.Split('\n');
        Assert.Equal(6, lines.Length);
        Assert.StartsWith("막차 전광판이", lines[0]);
        Assert.Equal("도현: 이번 거 놓치면 첫차까지 기다려야 해.", lines[1]);
    }
}
