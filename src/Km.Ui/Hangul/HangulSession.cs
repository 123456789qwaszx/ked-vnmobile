using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Km.Ui.Hangul;

/// <summary>Enter를 다음 줄로 넘기는 세 가지 길. 한 번 깔아서 셋을 다 해 볼 수 있게 한다.</summary>
public enum EnterMode
{
    /// <summary>글 칸은 한 줄짜리다. Enter 키를 받아 다음 줄을 만든다.</summary>
    Key,
    /// <summary>위와 같고 키보드의 Enter 자리를 「다음」으로 청한다.</summary>
    KeyNext,
    /// <summary>글 칸이 줄바꿈을 받는다. 들어온 줄바꿈을 지우고 다음 줄을 만든다.</summary>
    Newline,
}

public sealed class Line
{
    public string Id { get; set; } = "";
    public string Speaker { get; set; } = "";
    public string Text { get; set; } = "";
}

public sealed class TaskResult
{
    public string Id { get; set; } = "";
    /// <summary>"", "ok", "bad"</summary>
    public string Result { get; set; } = "";
    public string Note { get; set; } = "";
}

/// <summary>기기에 적어 두는 것 전부. 앱이 뒤로 갔다 오거나 꺼졌다 켜져도 여기서 되살린다.</summary>
public sealed class SessionData
{
    public bool Rows { get; set; } = true;
    public EnterMode Enter { get; set; } = EnterMode.Key;
    public List<Line> Lines { get; set; } = [];
    public string Area { get; set; } = "";
    public string? FocusId { get; set; }
    public int CaretStart { get; set; }
    public int CaretEnd { get; set; }
    public double Scroll { get; set; }
    public bool KeyboardOpen { get; set; }
    public int Seq { get; set; }
    public List<TaskResult> Tasks { get; set; } = [];
    public List<string> Log { get; set; } = [];
    public int EnterCount { get; set; }
    public int KeyboardDips { get; set; }
    public int PreeditAtEnter { get; set; }
    public int PreeditLost { get; set; }
    public int PreeditSeen { get; set; }
    public int EnterTextChanged { get; set; }
    public string LastReturn { get; set; } = "";
}

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(SessionData))]
partial class SessionJson : JsonSerializerContext;

public sealed record TaskDef(string Id, string Title, string How);

/// <summary>P2 시험의 글과 기록. 화면을 모른다.</summary>
public sealed class HangulSession
{
    public const int LogLimit = 200;

    /// <summary>준비 계획 「P2에서 소유자가 해 볼 것」을 옮겼다.</summary>
    public static readonly IReadOnlyList<TaskDef> TaskDefs =
    [
        new("fix", "긴 문단 한가운데에서 받침을 고친다", "9번째 줄의 「가르킨다」를 「가리킨다」로 고친다. 커서가 누른 자리에 서는지, 고친 글자 뒤의 글이 밀리거나 지워지지 않는지 본다."),
        new("copy", "글자를 고르고, 복사하고, 붙여 넣는다", "낱말을 길게 눌러 고른다. 복사해 다른 줄에 붙인다. 고르는 손잡이가 끌리는지 본다."),
        new("enter", "줄을 바꾼다", "「나」에서 글을 치다가 Enter를 누른다. 키보드가 내려갔다 올라오는지, 조합 중이던 글자가 끊기거나 사라지는지 본다. 위의 「Enter」 단추로 세 방식을 바꿔 가며 해 본다."),
        new("keyboard", "키보드를 닫았다 연다", "키보드를 닫고 다시 같은 줄을 누른다. 쓰던 글과 커서가 그대로인지 본다."),
        new("background", "앱을 뒤로 보냈다가 돌아온다", "글을 치던 채로 홈 단추를 누르고 다른 앱을 열었다가 돌아온다. 쓰던 글과 커서가 그대로인지 본다. 앱을 완전히 닫았다 열어도 본다."),
        new("balloon", "복사 풍선과 서식 띠", "글자를 골랐을 때 기기의 복사 · 붙여넣기 풍선과 아래의 서식 띠가 서로 가리는지 본다."),
        new("bar", "키보드 위의 띠", "키보드가 올라왔을 때 띠(화자 · 다음 줄 · 연출)가 키보드 바로 위에 붙는지, 가려지는지 본다. 띠의 단추를 눌러도 키보드가 닫히지 않는지 본다."),
    ];

    public static readonly string[] Speakers = ["유나", "도현", "버스 기사", "편의점 점원", "담임 선생님", "민재", "서연 언니", "유나의 어머니"];

    public SessionData Data { get; private set; } = Fresh();
    public event Action<string>? Logged;

    public static SessionData Fresh() => new()
    {
        Lines =
        [
            new() { Id = "m9", Speaker = "", Text = "막차 전광판이 3분을 가르킨다. 정류장의 형광등은 한 번씩 깜빡였고, 젖은 아스팔트 위로 편의점 간판의 불빛이 길게 번졌다. 유나는 가방끈을 고쳐 메고 도현 쪽을 보지 않으려 애썼다." },
            new() { Id = "m10", Speaker = "도현", Text = "이번 거 놓치면 첫차까지 기다려야 해." },
            new() { Id = "m11", Speaker = "유나", Text = "…알아." },
            new() { Id = "m12", Speaker = "유나", Text = "잠깐, 내 말 좀 들어 봐." },
            new() { Id = "m13", Speaker = "도현", Text = "유나야, 버스 온다." },
            new() { Id = "m14", Speaker = "유나", Text = "한 번만. 한 번만 들어 줘." },
        ],
        Area = "",
        Tasks = [.. TaskDefs.Select(t => new TaskResult { Id = t.Id })],
    };

    /// <summary>「가」(글 칸 하나)에서 쓰는 글. 「화자: 대사」를 한 줄씩.</summary>
    public static string ToArea(IEnumerable<Line> lines) =>
        string.Join("\n", lines.Select(l => l.Speaker.Length > 0 ? $"{l.Speaker}: {l.Text}" : l.Text));

    public Line AddAfter(string id)
    {
        var i = Data.Lines.FindIndex(l => l.Id == id);
        var line = new Line { Id = "n" + ++Data.Seq };
        Data.Lines.Insert(i < 0 ? Data.Lines.Count : i + 1, line);
        return line;
    }

    public void Log(string what)
    {
        var entry = $"{DateTime.Now:HH:mm:ss.fff} {what}";
        Data.Log.Add(entry);
        if (Data.Log.Count > LogLimit) Data.Log.RemoveRange(0, Data.Log.Count - LogLimit);
        Logged?.Invoke(entry);
    }

    public TaskResult Task(string id)
    {
        var t = Data.Tasks.FirstOrDefault(x => x.Id == id);
        if (t is null) Data.Tasks.Add(t = new TaskResult { Id = id });
        return t;
    }

    // ── 기기에 적기 ──
    static string File => Path.Combine(AppInfo.DataDir, "p2-hangul.json");

    public string? Save()
    {
        try
        {
            var tmp = File + ".tmp";
            System.IO.File.WriteAllText(tmp, JsonSerializer.Serialize(Data, SessionJson.Default.SessionData));
            System.IO.File.Move(tmp, File, overwrite: true);
            return null;
        }
        catch (Exception e)
        {
            return e.Message;
        }
    }

    /// <summary>적어 둔 것이 있으면 되살린다. 되살렸으면 true.</summary>
    public bool Load()
    {
        try
        {
            if (!System.IO.File.Exists(File)) return false;
            var data = JsonSerializer.Deserialize(System.IO.File.ReadAllText(File), SessionJson.Default.SessionData);
            if (data is null || data.Lines.Count == 0) return false;
            foreach (var def in TaskDefs)
                if (data.Tasks.All(t => t.Id != def.Id)) data.Tasks.Add(new TaskResult { Id = def.Id });
            Data = data;
            return true;
        }
        catch (Exception e)
        {
            CrashLog.Write("P2의 글을 되살리지 못했다", e);
            return false;
        }
    }

    public void Reset()
    {
        Data = Fresh();
        try { System.IO.File.Delete(File); } catch { }
    }

    // ── 채팅에 붙일 글 ──
    public string Report()
    {
        var d = Data;
        var sb = new StringBuilder();
        sb.AppendLine("KED 모바일 P2 한글 입력 — 결과");
        sb.AppendLine(AppInfo.Summary);
        sb.AppendLine($"방식: {(d.Rows ? "나 줄마다 칸" : "가 글 칸 하나")} · Enter: {EnterName(d.Enter)}");
        sb.AppendLine();
        sb.AppendLine("[과제]");
        foreach (var def in TaskDefs)
        {
            var t = Task(def.Id);
            var mark = t.Result switch { "ok" => "됨", "bad" => "안 됨", _ => "안 해 봄" };
            sb.AppendLine($"- {def.Title}: {mark}{(t.Note.Trim().Length > 0 ? " — " + t.Note.Trim() : "")}");
        }
        sb.AppendLine();
        sb.AppendLine("[앱이 센 것]");
        sb.AppendLine($"- Enter로 줄을 바꾼 횟수: {d.EnterCount}");
        sb.AppendLine($"- 그때 키보드가 내려갔다 올라온 횟수: {d.KeyboardDips}");
        sb.AppendLine($"- 줄을 바꾼 뒤 앞 줄의 글이 달라진 횟수: {d.EnterTextChanged}");
        sb.AppendLine(d.PreeditSeen == 0
            ? "- 조합 중인 글자: 이 기기는 알려 주지 않는다 (0번). 조합이 끊기는지는 위의 횟수와 눈으로 본다."
            : $"- 조합을 알아챈 횟수: {d.PreeditSeen} · 조합 중에 Enter: {d.PreeditAtEnter} · 그때 글자가 사라짐: {d.PreeditLost}");
        sb.AppendLine($"- 마지막으로 돌아왔을 때: {(d.LastReturn.Length > 0 ? d.LastReturn : "기록 없음")}");
        sb.AppendLine();
        sb.AppendLine($"[기록 끝의 {Math.Min(60, d.Log.Count)}줄]");
        foreach (var l in d.Log.TakeLast(60)) sb.AppendLine(l);
        return sb.ToString();
    }

    public static string EnterName(EnterMode m) => m switch
    {
        EnterMode.Key => "1 Enter 키",
        EnterMode.KeyNext => "2 Enter 키 · 키보드에 「다음」",
        _ => "3 줄바꿈을 받아 넘김",
    };
}
