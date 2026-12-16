using System.Text.Json;

namespace St.Authoring.Settings;

/// <summary>
/// 툴 설정 — 대본이 아니라 이 컴퓨터의 것. JSON 한 파일, 없으면 기본값.
/// 읽기 실패는 기본값으로 떨어지되 <see cref="LoadProblem"/>에 남긴다.
/// </summary>
public sealed class ToolSettings
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    /// <summary>마지막으로 연 대본의 경로(파일이나 폴더) — 다음에 켜면 다시 연다.</summary>
    public string? LastPath { get; set; }

    /// <summary>
    /// 대본마다 쓰는 카드 카탈로그의 폴더(작업공간 <c>catalog/</c> — cards.json · kinds.json이 든 곳).
    /// 열쇠는 연 대본의 경로다(docs/PLAN.md U3).
    /// </summary>
    public Dictionary<string, string> Catalogs { get; set; } = [];

    /// <summary>타자기의 기준 속도(초당 글자 수) — 타임라인이 글이 쳐지는 시간을 어림할 때 쓴다. 런타임 예제 씬의 값이 20이다.</summary>
    public const float DefaultTypewriterSpeed = 20f;

    /// <summary>대본마다의 타자기 속도. 열쇠는 연 대본의 경로다(U3). 적지 않은 대본은 <see cref="DefaultTypewriterSpeed"/>.</summary>
    public Dictionary<string, float> TypewriterSpeeds { get; set; } = [];

    /// <summary>그 대본의 타자기 속도.</summary>
    public float TypewriterSpeedFor(string root)
        => TypewriterSpeeds.TryGetValue(root, out float speed) && speed > 0f ? speed : DefaultTypewriterSpeed;

    /// <summary>줄 목록(왼쪽)에 화자의 이름을 보인다 — 설정 창의 "기타". 처음에는 보인다.</summary>
    public bool ShowSpeaker { get; set; } = true;

    /// <summary>카드의 위키 주소 틀(<see cref="Settings.CardWiki"/>) — 설정 창의 "기타". 비어 있으면 링크가 서지 않는다.</summary>
    public string? CardWiki { get; set; }

    /// <summary>연출가 개인용 표시. 대본 파일 경로와 LineId에 묶어 줄 삽입과 재정렬에도 유지한다.</summary>
    public Dictionary<string, LineMark> LineMarks { get; set; } = [];

    public bool StageSummaryOpen { get; set; }
    public int StageFilter { get; set; }

    // 대사 본문 옆의 표시 항목. 찾기 목록의 ShowSpeaker와 트랙 필터는 독립이다.
    public bool ShowLineNumbers { get; set; } = true;
    public bool ShowDialogueSpeaker { get; set; } = true;
    public bool ShowDirectionSummary { get; set; } = true;
    public bool ShowDialogueAdd { get; set; } = true;
    public bool ShowLineSource { get; set; }

    /// <summary>속성 창을 바깥 클릭에도 열어 둔다. 처음은 필요할 때만 연다.</summary>
    public bool ConsolePinned { get; set; }

    /// <summary>눈금 단위와 막대 끌기 맞춤. 시간 데이터는 바꾸지 않는다.</summary>
    public string TimelineUnit { get; set; } = "Seconds";
    public bool SnapToEdges { get; set; } = true;

    /// <summary>에피소드 전체를 이어서 표시한다. 처음은 한 줄 보기.</summary>
    public bool ContinuousView { get; set; }

    /// <summary>하단에서 커맨드 목록을 선택했는지 기억한다.</summary>
    public bool StepListOpen { get; set; }

    /// <summary>줄을 찾는 범위(docs/PLAN.md §2.17 L2 · §2.23) — 처음은 챕터.</summary>
    [System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<Reading.SearchScope>))]
    public Reading.SearchScope ListScope { get; set; } = Reading.SearchScope.Chapter;

    /// <summary>창의 꼴 — 크기와 양쪽 칸의 폭. 한 번도 닫지 않았으면 null.</summary>
    public WindowLayout? Window { get; set; }

    /// <summary>다크 모드 — 이 PC의 모든 대본에 같은 테마를 쓴다. 처음은 밝은 ClearSky.</summary>
    public bool DarkMode { get; set; }

    /// <summary>속성 창을 늘 맨 위에 두는가 — 끄면 이 툴 창보다만 위(docs/PLAN.md §2.28 C2). 처음은 켜져 있다.</summary>
    public bool ConsoleOnTop { get; set; } = true;

    /// <summary>설정 파일을 읽지 못한 까닭. 읽었거나 파일이 없으면 null.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? LoadProblem { get; private set; }

    /// <summary>이 컴퓨터의 설정 파일 자리.</summary>
    public static string DefaultPath()
        => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ked-story-tools", "settings.json");

    public static ToolSettings Load(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        if (!File.Exists(path))
        {
            return new ToolSettings();
        }

        try
        {
            return JsonSerializer.Deserialize<ToolSettings>(File.ReadAllText(path), Options) ?? new ToolSettings();
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            return new ToolSettings { LoadProblem = $"설정을 읽지 못해 기본값으로 연다 — {exception.Message}" };
        }
    }

    public void Save(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, JsonSerializer.Serialize(this, Options));
    }
}

/// <summary>창의 꼴 — 화면의 것이지만 설정 파일에 함께 남는다.</summary>
public sealed class WindowLayout
{
    public double Width { get; set; }

    public double Height { get; set; }

    /// <summary>카탈로그 칸의 폭 — 접어 두어도 편 때의 폭을 기억한다.</summary>
    public double Catalog { get; set; }

    /// <summary>카탈로그 칸을 접어 두었는가.</summary>
    public bool CatalogClosed { get; set; }

    /// <summary>속성 창의 자리(화면의 픽셀) — 띄운 적이 없으면 null.</summary>
    public int? ConsoleX { get; set; }

    /// <summary>속성 창의 자리(화면의 픽셀) — 띄운 적이 없으면 null.</summary>
    public int? ConsoleY { get; set; }

    /// <summary>속성 창의 크기(DIP) — 0이면 처음 크기.</summary>
    public double ConsoleWidth { get; set; }

    /// <summary>속성 창의 크기(DIP) — 0이면 처음 크기.</summary>
    public double ConsoleHeight { get; set; }

    /// <summary>속성 창을 숨겨 두었는가(F4 · 창의 닫기).</summary>
    public bool ConsoleClosed { get; set; }

    /// <summary>가운데 아래 타임라인을 접었는가.</summary>
    public bool TimelineCollapsed { get; set; }

    /// <summary>타임라인을 마지막으로 펼친 높이(DIP) — 접혀 있어도 남는다. 0이면 처음 높이. 옛 설정에는 없다.</summary>
    public double TimelineHeight { get; set; }

    /// <summary>카탈로그 칸의 "커맨드" 묶음을 접어 두었는가.</summary>
    public bool CommandsFolded { get; set; }

    /// <summary>카탈로그 칸의 "카드" 묶음을 접어 두었는가.</summary>
    public bool CardsFolded { get; set; }
}

public enum WorkState { None, Editing, Review, Done }

public readonly record struct LineMark(bool Starred,
    [property: System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<WorkState>))]
    WorkState State);
