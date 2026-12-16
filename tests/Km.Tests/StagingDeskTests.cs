using Ked.Presentation.Core;
using Km.Ui.Work;
using St.Authoring.Editing;

namespace Km.Tests;

/// <summary>본 제작 3단계의 바탕 — 연출의 한 줄을 펴고 고친다. 견본으로 PC에서 본다.</summary>
public class StagingDeskTests
{
    const string Line = "db01_024";   // 「휴, 살았다… 천막 안은 바람이 안 불어서 좋네요.」 열리기 전 14개 · 시작 1개

    static (StorySession Story, StagingDesk Desk) Open()
    {
        TestApp.FreshDataDir();
        var project = Workspace.AddSample();
        var story = StorySession.Open(project, project.Stories[0]);
        return (story, new StagingDesk(story));
    }

    static (string Card, ScriptRow Row) Find(StorySession s, string lineId)
    {
        foreach (var episode in s.Toc().SelectMany(c => c.Scenes).SelectMany(x => x.Episodes))
            foreach (var card in s.Cards(episode.ChapterId, episode.EpisodeId))
                foreach (var row in s.Rows(card.CardId))
                    if (row.LineId == lineId) return (card.CardId, row);
        throw new InvalidOperationException(lineId);
    }

    [Fact]
    public void 줄_목록은_종류마다의_수와_할_일을_준다()
    {
        var (_, desk) = Open();
        Assert.True(desk.Available);
        Assert.Equal(10, desk.Scenes().Sum(s => s.Episodes.Count));
        var rows = desk.Rows(desk.FirstEpisodeId!);
        Assert.Equal(12, rows.Count);
        Assert.Equal(1, rows[0].Number);
        Assert.Contains((CommandKind.Camera, 1), rows[0].Counts);
        Assert.False(rows[0].NoStaging);
        Assert.True(rows[1].NoStaging);
        Assert.Null(rows[0].Badge);
        Assert.Equal(desk.FirstEpisodeId, desk.EpisodeOf(rows[3].LineId));
    }

    [Fact]
    public void 한_줄은_낱말과_자리와_막대를_프레임으로_준다()
    {
        var (_, desk) = Open();
        var v = desk.Read(Line)!;
        Assert.Equal("여행자", v.Speaker);
        Assert.Equal(["휴", "살았다", "천막", "안은", "바람이", "안", "불어서", "좋네요"], v.Words.Select(w => w.Label));
        Assert.Equal(["열리기 전", "시작", "끝"], v.Anchors.Select(a => a.Label));
        Assert.Equal(-18, v.Frame(v.Anchors[0].At!.Value));
        Assert.Equal(0, v.Frame(v.Anchors[1].At!.Value));
        Assert.True(v.Anchors[2].Estimated);
        Assert.Equal(15, v.Bars.Count);
        var cover = v.Bars[0];
        Assert.Equal(("화면 덮기", "black", CommandKind.Screen), (cover.Short, cover.Detail, cover.Kind));
        Assert.Equal((-18, -8), (v.Frame(cover.Start), v.Frame(cover.Start + cover.Duration!.Value)));
        Assert.True(v.Bars[^1].IsPoint);   // 이모지 — 길이가 없다
        Assert.False(v.Bars[^1].Resizable);
        Assert.Equal(-18, v.FirstFrame);
        Assert.NotNull(v.Prev);
        Assert.NotNull(v.Next);
        Assert.Null(v.Review);

        // 첫 낱말은 「시작」을, 박자가 없는 낱말은 새 박자가 설 자리를 가리킨다.
        Assert.Equal(Spot.At("start"), StagingDesk.SpotOfWord(v, v.Words[0]));
        Assert.Equal(Spot.Before(14), StagingDesk.SpotOfWord(v, v.Words[4]));

        // Player에 물을 값 — 눈금의 0은 「시작」이고 보내는 것은 줄이 도착한 때가 0이다.
        Assert.Equal(new SeekPoint("line:db01_024", 600_000, 0), desk.Seek(v, 0));
        Assert.Equal(0, desk.Seek(v, -18).AtUs);
        Assert.Equal(1_100_000, desk.Seek(v, 15).AtUs);
    }

    [Fact]
    public void 낱말에_표정과_카메라를_걸고_카메라만_세_프레임_늦춘다()
    {
        var (story, desk) = Open();
        var v = desk.Read(Line)!;
        var word = v.Words[4];   // 바람이

        var face = desk.Add(Line, StagingDesk.SpotOfWord(v, word), "face", ["dain", "03"]);
        Assert.True(face.Ok, face.Problem);
        v = desk.Read(Line)!;
        var beat = Assert.Single(v.Anchors, a => a.Kind == LineAnchorKind.Text);
        Assert.Equal(("바람이", 14, 1), (beat.Label, beat.WordPosition, beat.Commands));
        Assert.Equal(Spot.At(beat.Name), StagingDesk.SpotOfWord(v, word));
        var at = v.Frame(beat.At!.Value);

        var zoom = desk.Add(Line, Spot.At(beat.Name), "shot_zoom", ["1.15", "12fr", null]);
        Assert.True(zoom.Ok, zoom.Problem);
        var camera = zoom.Target!.Value;
        Assert.Equal((beat.Name, CommandKind.Camera, 0), (camera.Anchor, camera.Kind, camera.Index));

        // 카메라만 3프레임. 표정은 제자리.
        var delayed = desk.SetDelay(camera, 3);
        Assert.True(delayed.Ok, delayed.Problem);
        Assert.Equal(camera, delayed.Target);
        v = desk.Read(Line)!;
        var bar = v.Bar(camera)!;
        Assert.Equal((at + 3, at + 15), (v.Frame(bar.Start), v.Frame(bar.Start + bar.Duration!.Value)));
        Assert.Equal(at, v.Frame(v.Bars.First(b => b.Name == "face").Start));
        Assert.Equal("줌 1.15", bar.Title);

        // 길이와 값.
        Assert.True(desk.SetLength(camera, 14).Changed);
        Assert.True(desk.SetValues(camera, [("zoom", "1.3")]).Changed);
        Assert.False(desk.SetValues(camera, [("zoom", "1.3")]).Changed);
        bar = desk.Read(Line)!.Bar(camera)!;
        Assert.Equal(14, (int)MathF.Round(bar.Duration!.Value * 30));
        Assert.Equal("1.3", bar.Args[0].Value);

        // 거절은 까닭과 함께 온다. 아무것도 바뀌지 않는다.
        var revision = desk.Revision;
        Assert.False(desk.SetValues(camera, [("zoom", null)]).Ok);
        Assert.False(desk.SetLength(v.Bars.First(b => b.Name == "emoji").Address, 5).Ok);
        var clear = v.Bars.First(b => b.Name == "screen_cover_clear");
        Assert.Contains("앞선 연출", desk.SetDelay(clear.Address, 5).Problem);
        Assert.False(desk.Add(Line, Spot.At(beat.Name), "face", [null, "03"]).Ok);
        Assert.Equal(revision, desk.Revision);

        // 복제 → 되돌리기.
        var copy = desk.Duplicate(camera);
        Assert.True(copy.Ok, copy.Problem);
        Assert.Equal(2, desk.Read(Line)!.Bars.Count(b => b.Name == "shot_zoom"));
        Assert.True(desk.Undo());
        Assert.Single(desk.Read(Line)!.Bars, b => b.Name == "shot_zoom");

        // 대본의 점은 그대로 켜져 있고 게임 폴더의 대본에 들어가 있다.
        Assert.True(story.Mark(Line).HasStaging);
        var game = Directory.GetFiles(Path.Combine(story.ProjectEntry.Folder, "game"), "*.yarn", SearchOption.AllDirectories);
        Assert.Contains(game, f => File.ReadAllText(f).Contains($"<<at {beat.Name} shot_zoom 1.3 14fr>>"));
    }

    [Fact]
    public void 커맨드_하나만_옮기고_빼면_빈_박자는_걷힌다()
    {
        var (_, desk) = Open();
        var v = desk.Read(Line)!;
        var emoji = v.Bars.First(b => b.Name == "emoji").Address;   // 「시작」의 이모지

        // 박자가 없는 낱말로 — 박자가 새로 선다.
        var moved = desk.MoveTo(emoji, Spot.Before(v.Words[2].Position));
        Assert.True(moved.Ok, moved.Problem);
        v = desk.Read(Line)!;
        var beat = Assert.Single(v.Anchors, a => a.Kind == LineAnchorKind.Text);
        Assert.Equal("천막", beat.Label);
        Assert.Equal(moved.Target, v.Bars.First(b => b.Name == "emoji").Address);
        Assert.Equal(0, v.Anchor("start")!.Commands);

        // 「끝」으로 — 비게 된 박자는 걷힌다. 되돌리기 한 번에 돌아온다.
        var toEnd = desk.MoveTo(moved.Target!.Value, Spot.At("end"));
        Assert.True(toEnd.Ok, toEnd.Problem);
        v = desk.Read(Line)!;
        Assert.DoesNotContain(v.Anchors, a => a.Kind == LineAnchorKind.Text);
        Assert.Equal(1, v.Anchor("end")!.Commands);
        Assert.Equal(toEnd.Target, v.Bars.First(b => b.Name == "emoji").Address);
        Assert.True(desk.Undo());
        Assert.Single(desk.Read(Line)!.Anchors, a => a.Kind == LineAnchorKind.Text);
        Assert.True(desk.Redo());

        // 빼기.
        Assert.True(desk.Remove(toEnd.Target!.Value).Changed);
        Assert.DoesNotContain(desk.Read(Line)!.Bars, b => b.Name == "emoji");
        Assert.Equal(14, desk.Read(Line)!.Bars.Count);
    }

    [Fact]
    public async Task 대사를_고치면_밀려난_박자를_새_낱말에_다시_놓는다()
    {
        var (story, desk) = Open();
        var v = desk.Read(Line)!;
        Assert.True(desk.Add(Line, Spot.Before(v.Words[4].Position), "face", ["dain", "03"]).Ok);
        var name = desk.Read(Line)!.Anchors.First(a => a.Kind == LineAnchorKind.Text).Name;

        // 작가가 그 낱말을 지운다.
        var (card, row) = Find(story, Line);
        Assert.Null(story.SetLine(card, Line, row.Speaker, "휴, 살았다… 천막 안은 모래가 안 들어와서 좋네요."));
        await story.MergeAsync();

        v = desk.Read(Line)!;
        Assert.NotNull(v.Review);
        Assert.True(v.Review!.BeatsMoved);
        Assert.Contains("바람이", v.Review.OldText);
        Assert.Contains("모래가", v.Review.NewText);
        var lost = v.Anchor(name)!;
        Assert.True(lost.Lost);
        Assert.Equal("글 끝", lost.Label);
        Assert.Equal("다시 볼 것 · 박자", desk.Rows(v.EpisodeId)[v.Number - 1].Badge);
        Assert.Contains("모래가", v.Words.Select(w => w.Label));

        var placed = desk.PlaceBeat(Line, name, v.Words.First(w => w.Label == "모래가").Position);
        Assert.True(placed.Ok, placed.Problem);
        v = desk.Read(Line)!;
        Assert.Null(v.Review);
        Assert.Equal("모래가", v.Anchor(name)!.Label);
        Assert.False(v.Anchor(name)!.Lost);
        Assert.Null(story.Mark(Line).Badge);

        // 되돌리면 딱지도 돌아온다.
        Assert.True(desk.Undo());
        Assert.NotNull(desk.Read(Line)!.Review);
        Assert.NotNull(story.Mark(Line).Badge);
    }

    [Fact]
    public async Task 박자가_없는_줄은_확인만_하면_된다()
    {
        var (story, desk) = Open();
        var (card, row) = Find(story, "db01_025");
        Assert.Null(story.SetLine(card, "db01_025", row.Speaker, row.Text + " 정말로!"));
        await story.MergeAsync();
        var v = desk.Read("db01_025")!;
        Assert.NotNull(v.Review);
        Assert.False(v.Review!.BeatsMoved);
        Assert.True(desk.Accept("db01_025").Changed);
        Assert.Null(desk.Read("db01_025")!.Review);
    }

    [Fact]
    public void 카탈로그는_종류마다의_커맨드와_칸의_후보를_준다()
    {
        var (_, desk) = Open();
        var camera = desk.Catalog(CommandKind.Camera);
        Assert.Equal(9, camera.Count);
        Assert.Equal(("shot_zoom", "줌"), (camera[0].Id, camera[0].Short));
        Assert.Equal(["shot_shake"], desk.Catalog(CommandKind.Camera, "흔들").Select(c => c.Id));

        var zoom = desk.Fields("shot_zoom");
        Assert.Equal(["줌", "길이", "이징"], zoom.Select(f => f.Label));
        Assert.False(zoom[0].Optional);
        Assert.True(zoom[1].IsDuration);
        Assert.Equal("0.45s", zoom[1].Default);

        var face = desk.Fields("face");
        Assert.Contains("dain", face[0].Candidates);   // 그 대본에 쓰인 슬롯
        Assert.NotEmpty(face[1].Candidates);
    }
}
