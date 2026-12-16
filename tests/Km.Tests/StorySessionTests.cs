using Vn.Authoring.Model;
using Km.Ui.Work;

namespace Km.Tests;

/// <summary>본 제작 2단계의 바탕 — 열어 둔 이야기. 견본으로 PC에서 본다.</summary>
public class StorySessionTests
{
    static StorySession Open()
    {
        TestApp.FreshDataDir();
        var project = Workspace.AddSample();
        return StorySession.Open(project, project.Stories[0]);
    }

    [Fact]
    public void 목차는_장_장면_에피소드와_분기_카드를_보이는_차례로_준다()
    {
        var s = Open();
        Assert.Equal("모래 시장", s.Title);
        var chapter = Assert.Single(s.Toc());
        Assert.Equal(4, chapter.Scenes.Count);
        Assert.Equal("모래 시장의 거리", chapter.Scenes[0].Name);
        var first = chapter.Scenes[0].Episodes[0];
        Assert.True(first.Home);
        Assert.Equal("흥정꾼 납시오", first.Title);
        Assert.False(chapter.Scenes[0].Episodes[1].Home);
        Assert.Equal(["무너진 쪽의 틈"], chapter.Scenes[2].Episodes[0].BranchTitles);
        Assert.Equal(8, chapter.Scenes.Sum(x => x.Episodes.Count));
    }

    [Fact]
    public void 에피소드의_카드는_제_카드_다음에_분기_카드가_온다()
    {
        var s = Open();
        var cards = s.Cards("dune_bazaar_01", "dune_bazaar_01_camp_2_02");
        Assert.Equal(2, cards.Count);
        Assert.False(cards[0].IsBranch);
        Assert.Equal(13, s.Rows(cards[0].CardId).Count);
        Assert.True(cards[1].IsBranch);
        Assert.Equal("⑂ 여행자의 귀띔", cards[1].Label);
        Assert.True(cards[1].Guarded);
        Assert.Equal(2, s.Rows(cards[1].CardId).Count);
        Assert.NotNull(s.Retire(cards[1].CardId, s.Rows(cards[1].CardId)[0].LineId));
        Assert.Equal(92, s.Toc().SelectMany(c => c.Scenes).SelectMany(x => x.Episodes).Sum(e => s.Cards(e.ChapterId, e.EpisodeId).Sum(c => s.Rows(c.CardId).Count)));
    }

    [Fact]
    public void 줄을_세우고_고치고_지우고_되돌린다()
    {
        var s = Open();
        var card = s.Cards("dune_bazaar_01", "dune_bazaar_01_bazaar_01")[0].CardId;
        var rows = s.Rows(card);
        Assert.Equal(12, rows.Count);

        var added = s.InsertBelow(card, rows[1].LineId);
        Assert.Equal(added, s.Rows(card)[2].LineId);
        Assert.Null(s.SetLine(card, added, "마루", "새 줄"));
        Assert.Equal(("마루", "새 줄"), (s.Rows(card)[2].Speaker, s.Rows(card)[2].Text));
        Assert.Null(s.SetLine(card, added, "", "새 줄"));
        Assert.Equal("", s.Rows(card)[2].Speaker);
        Assert.NotNull(s.SetLine(card, added, "", "값이 {x}다"));
        Assert.Equal("새 줄", s.Rows(card)[2].Text);

        Assert.Null(s.Retire(card, added));
        Assert.Equal(12, s.Rows(card).Count);
        s.Undo();
        Assert.Equal(13, s.Rows(card).Count);
        Assert.Equal(added, s.Rows(card)[2].LineId);
        Assert.True(s.Dirty);
    }

    [Fact]
    public async Task 저장하고_합치면_다시_열어도_남고_딱지가_붙는다()
    {
        var s = Open();
        var card = s.Cards("dune_bazaar_01", "dune_bazaar_01_camp_01")[0].CardId;
        var row = s.Rows(card).First(r => r.LineId == "db01_024");
        Assert.True(s.Mark("db01_024").HasStaging);
        Assert.Null(s.Mark("db01_024").Badge);
        Assert.False(s.Mark("db01_002").HasStaging);
        Assert.Equal(0, s.ReviewCount);

        Assert.Null(s.SetLine(card, row.LineId, row.Speaker, "휴, 살았다… 천막 안은 따뜻해서 좋네요."));
        Assert.Equal(SaveState.Saved, s.Save().State);
        Assert.False(s.Dirty);
        Assert.Null(s.Mark("db01_024").Badge);          // 저장만으로는 합치지 않는다 (D9)

        var merged = false;
        s.Merged += () => merged = true;
        Assert.Null(await s.MergeAsync());
        Assert.True(merged);
        Assert.StartsWith("다시 볼 것", s.Mark("db01_024").Badge);
        Assert.Equal(1, s.ReviewCount);

        var again = StorySession.Open(s.ProjectEntry, s.Story);
        Assert.Equal("휴, 살았다… 천막 안은 따뜻해서 좋네요.", again.Rows(card).First(r => r.LineId == "db01_024").Text);
        Assert.StartsWith("다시 볼 것", again.Mark("db01_024").Badge);
        Assert.Contains("따뜻해서", File.ReadAllText(Path.Combine(s.ProjectEntry.Folder, "game", "story", "dune_bazaar", "dune_bazaar_01_camp.yarn")));
    }

    [Fact]
    public void 다른_곳이_파일을_바꿨으면_덮지_않는다()
    {
        var s = Open();
        var card = s.Cards("dune_bazaar_01", "dune_bazaar_01_camp_01")[0].CardId;
        var row = s.Rows(card)[0];
        s.SetLine(card, row.LineId, row.Speaker, row.Text + " 고침");
        var board = Directory.EnumerateFiles(Path.Combine(s.Story.Folder, "story"), "*.vnstory.json").First();
        File.AppendAllText(board, " ");
        var result = s.Save();
        Assert.Equal(SaveState.ChangedOutside, result.State);
        Assert.True(s.Dirty);
        Assert.Equal(SaveState.Saved, s.Save(overwrite: true).State);
    }

    [Fact]
    public void 마지막_자리의_말은_장_장면_에피소드와_줄_번호다()
    {
        var s = Open();
        Assert.Equal("모래 시장 1편 › 상회의 천막 안 › 돌아온 대장 · 2번째 줄", s.Where("dune_bazaar_01", "dune_bazaar_01_camp_01", "db01_024"));
        Assert.Contains("마루", s.Speakers);
        Assert.Empty(s.UnlistedSpeakerNames);
    }

    [Fact]
    public void 글_서식은_글을_고쳐도_따라오고_저장해_다시_열어도_남는다()
    {
        var s = Open();
        var card = s.Cards("dune_bazaar_01", "dune_bazaar_01_bazaar_01")[0].CardId;
        const string line = "db01_005";   // 「모래 시장 제일의 흥정꾼, 마루 님이 납셨다! 길을 비켜라!」
        var text = s.Rows(card).First(r => r.LineId == line).Text;
        var at = text.IndexOf("흥정꾼", StringComparison.Ordinal);
        Assert.Empty(s.Marks(card, line));

        // 굵게 → 글자색. 한 구간으로 합쳐진다.
        s.ApplyStyle(card, line, at, 3, WriterStyleChange.Toggle(WriterStyleKind.Bold));
        s.ApplyStyle(card, line, at, 3, new WriterStyleChange(WriterStyleKind.Color, Color: WriterSwatch.All[0].Text));
        var span = Assert.Single(s.Marks(card, line));
        Assert.Equal((at, 3, true, WriterSwatch.All[0].Text), (span.Start, span.Length, span.Look.Bold, span.Look.Color));

        // 앞에 글을 넣으면 구간이 밀린다. 대사 글은 순수한 글자 그대로다.
        Assert.Null(s.SetLine(card, line, "마루", "하하! " + text));
        Assert.Equal(at + 4, Assert.Single(s.Marks(card, line)).Start);
        Assert.Equal("하하! " + text, s.Rows(card).First(r => r.LineId == line).Text);

        // 다시 누르면 꺼진다(모두 굵으면 끈다). 색은 남는다.
        s.ApplyStyle(card, line, at + 4, 3, WriterStyleChange.Toggle(WriterStyleKind.Bold));
        Assert.False(Assert.Single(s.Marks(card, line)).Look.Bold);

        // 저장하고 다시 연다.
        Assert.Equal(SaveState.Saved, s.Save().State);
        var again = StorySession.Open(s.ProjectEntry, s.Story);
        var kept = Assert.Single(again.Marks(card, line));
        Assert.Equal((at + 4, 3, WriterSwatch.All[0].Text), (kept.Start, kept.Length, kept.Look.Color));

        // 지우기 — 일부만 굵은 범위도 걷힌다.
        again.ApplyStyle(card, line, at + 4, 1, WriterStyleChange.Toggle(WriterStyleKind.Bold));
        Assert.True(again.ClearStyle(card, line, 0, 200));
        Assert.Empty(again.Marks(card, line));
        Assert.False(again.ClearStyle(card, line, 0, 200));
    }
}
