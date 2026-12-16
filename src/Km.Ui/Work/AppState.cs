using System.Text.Json;
using System.Text.Json.Serialization;

namespace Km.Ui.Work;

/// <summary>프로젝트마다 마지막으로 있던 자리. 줄은 번호가 아니라 ID로 적는다.</summary>
public sealed class ProjectPlace
{
    public string? Story { get; set; }
    public string? ChapterId { get; set; }
    public string? EpisodeId { get; set; }
    public string? LineId { get; set; }
    public int CaretStart { get; set; }
    public int CaretEnd { get; set; }
    public double Scroll { get; set; }
    public bool KeyboardOpen { get; set; }
    /// <summary>목록에 보일 말. 「1장 › 정류장 › 막차 · 12번째 줄」.</summary>
    public string? Where { get; set; }
    /// <summary>띠에 보일 최근 화자. 새것이 앞이다.</summary>
    public List<string> RecentSpeakers { get; set; } = [];
    /// <summary>목차에서 접어 둔 장과 장면. 「장ID」 또는 「장ID/장면ID」.</summary>
    public HashSet<string> Folded { get; set; } = [];
    public DateTime? At { get; set; }
    /// <summary>연출 화면의 자리. 대본의 자리와 따로 기억한다 (Q1-02 계획 5절).</summary>
    public StagingPlace Staging { get; set; } = new();
}

public sealed class StagingPlace
{
    public string? EpisodeId { get; set; }
    public string? LineId { get; set; }
    /// <summary>보이는 종류의 열쇠. 비어 있으면 전부다.</summary>
    public List<string> Kinds { get; set; } = [];
    public int Zoom { get; set; } = 1;
    public int Needle { get; set; }
    public string? Selected { get; set; }
    /// <summary>줄 목록의 거르기 — all · review · none.</summary>
    public string Filter { get; set; } = "all";
}

public sealed class AppStateData
{
    public Dictionary<string, ProjectPlace> Places { get; set; } = [];
    /// <summary>Player 앱의 이름. 준비되기 전에는 받는 쪽 흉내다.</summary>
    public string? PlayerPackage { get; set; }
    /// <summary>Player에 넘길 때마다 커지는 수. 앱을 껐다 켜도 이어진다 — 늦게 온 옛 답을 가려내는 데 쓴다.</summary>
    public int PlayerRevision { get; set; }
}

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(AppStateData))]
partial class AppStateJson : JsonSerializerContext;

/// <summary>
/// 화면의 상태(어디까지 썼는지). 프로젝트 폴더 안에 두지 않는다 — 작품 파일에 화면 상태를 섞지 않고,
/// Git으로 관리하는 프로젝트를 더럽히지 않는다 (PLATFORM S3의 조건, Q1-02 계획 5절 2항).
/// </summary>
public static class AppState
{
    static AppStateData? _data;
    static string File => Path.Combine(AppInfo.DataDir, "state.json");

    public static AppStateData Data => _data ??= Load();

    static AppStateData Load()
    {
        try
        {
            if (System.IO.File.Exists(File))
                return JsonSerializer.Deserialize(System.IO.File.ReadAllText(File), AppStateJson.Default.AppStateData) ?? new AppStateData();
        }
        catch (Exception e)
        {
            CrashLog.Write("화면의 상태를 읽지 못했다", e);
        }
        return new AppStateData();
    }

    public static ProjectPlace Place(string projectId)
    {
        if (!Data.Places.TryGetValue(projectId, out var place)) Data.Places[projectId] = place = new ProjectPlace();
        return place;
    }

    public static void Save()
    {
        try
        {
            var tmp = File + ".tmp";
            System.IO.File.WriteAllText(tmp, JsonSerializer.Serialize(Data, AppStateJson.Default.AppStateData));
            System.IO.File.Move(tmp, File, overwrite: true);
        }
        catch (Exception e)
        {
            CrashLog.Write("화면의 상태를 적지 못했다", e);
        }
    }

    /// <summary>시험이 저장 자리를 바꿨을 때 다시 읽게 한다.</summary>
    internal static void Reset() => _data = null;
}
