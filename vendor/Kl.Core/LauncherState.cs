using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Kl.Core;

/// <summary>창의 자리와 크기(<c>state.json</c>의 <c>window</c> — v0.3.0부터). 크기는 논리 픽셀, 자리는 화면의 픽셀이다.</summary>
public sealed record WindowPlacement(int X, int Y, double Width, double Height, bool Maximized)
{
    /// <summary>이보다 작은 창은 기억하지 않는다 — 깨진 값으로 보이지 않는 창이 뜨지 않게.</summary>
    public const double MinSide = 320;

    public bool IsSane => Width >= MinSide && Height >= MinSide && Width <= 20000 && Height <= 20000;
}

/// <summary>
/// 툴마다 고른 판과 연 프로젝트 <c>state.json</c>(docs/SPEC.md §2). 없거나 깨졌으면 빈 것으로 본다 —
/// 깔린 것의 진실은 폴더이고, 이 파일은 "어느 판을 열까"와 "어느 프로젝트를 보이고 있었나"만 기억한다.
/// 칸을 더해도 꼴의 이름(<see cref="Format"/>)은 그대로다 — 옛 런처는 모르는 칸을 읽지 않고, 새 런처는 옛 파일의 없는 칸을 기본값으로 본다.
/// </summary>
public sealed class LauncherState
{
    public const string Format = "ked-launcher-state/1";

    private readonly string _path;
    private readonly Dictionary<string, ToolVersion> _picked = new(StringComparer.Ordinal);
    private readonly List<string> _projects = [];
    private readonly HashSet<string> _pinned = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTimeOffset> _activity = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTimeOffset> _opened = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _selected = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _played = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>기억하는 프로젝트의 수 — 넘으면 오래된 것부터 잊는다(v0.3.0부터 20 — 전엔 8).</summary>
    public const int MaxProjects = 20;

    /// <summary>마지막으로 닫을 때의 창 — 모르면(처음 · 옛 파일) <c>null</c>.</summary>
    public WindowPlacement? Window { get; private set; }

    private LauncherState(string path)
    {
        _path = path;
    }

    public static LauncherState Load(string path)
    {
        LauncherState state = new(path);

        try
        {
            if (JsonNode.Parse(File.ReadAllText(path)) is JsonObject root
                && root["format"]?.GetValueKind() == JsonValueKind.String
                && root["format"]!.GetValue<string>() == Format
                && root["picked"] is JsonObject picked)
            {
                foreach ((string tool, JsonNode? value) in picked)
                {
                    if (value?.GetValueKind() == JsonValueKind.String && ToolVersion.TryParse(value.GetValue<string>(), out ToolVersion version))
                    {
                        state._picked[tool] = version;
                    }
                }

                // 옛 런처가 쓴 파일에는 이 칸이 없다.
                if (root["pinnedProjects"] is JsonArray pins)
                {
                    foreach (JsonNode? value in pins)
                    {
                        if (value?.GetValueKind() == JsonValueKind.String && value.GetValue<string>() is { Length: > 0 } folder)
                        {
                            state._pinned.Add(folder);
                        }
                    }
                }

                if (root["projects"] is JsonArray projects)
                {
                    foreach (JsonNode? value in projects)
                    {
                        if (value?.GetValueKind() == JsonValueKind.String && value.GetValue<string>() is { Length: > 0 } folder
                            && !state.Remembers(folder))
                        {
                            state._projects.Add(folder);
                        }
                    }
                }

                state._pinned.IntersectWith(state._projects);
                state.TrimProjects();

                // 창의 자리와 크기(v0.3.0부터).
                if (root["window"] is JsonObject window
                    && Number(window["x"]) is { } x && Number(window["y"]) is { } y
                    && Number(window["width"]) is { } width && Number(window["height"]) is { } height)
                {
                    WindowPlacement placement = new((int)x, (int)y, width, height, window["maximized"]?.GetValueKind() == JsonValueKind.True);
                    state.Window = placement.IsSane ? placement : null;
                }

                ReadStories("played", state._played);
                ReadStories("selectedStory", state._selected);

                void ReadStories(string key, Dictionary<string, string> stories)
                {
                    if (root[key] is not JsonObject entries)
                    {
                        return;
                    }

                    foreach ((string folder, JsonNode? value) in entries)
                    {
                        if (state.Remembers(folder) && value?.GetValueKind() == JsonValueKind.String && value.GetValue<string>() is { Length: > 0 } story)
                        {
                            stories[folder] = story;
                        }
                    }
                }

                // 마지막으로 연 때(v0.3.0부터) — 없으면 모르는 것이다.
                ReadTimes("opened", state._opened);
                ReadTimes("activity", state._activity);

                void ReadTimes(string key, Dictionary<string, DateTimeOffset> target)
                {
                    if (root[key] is not JsonObject entries)
                    {
                        return;
                    }

                    foreach ((string folder, JsonNode? value) in entries)
                    {
                        if (state.Remembers(folder)
                            && value?.GetValueKind() == JsonValueKind.String
                            && DateTimeOffset.TryParse(value.GetValue<string>(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset when))
                        {
                            target[folder] = when;
                        }
                    }
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            // 없거나 깨졌다 — 빈 것으로 시작한다.
        }

        return state;
    }

    private static double? Number(JsonNode? node)
        => node?.GetValueKind() == JsonValueKind.Number && node.GetValue<double>() is var value && double.IsFinite(value) ? value : null;

    /// <summary>닫을 때의 창을 적는다 — 깨진 값이면 적지 않는다.</summary>
    public void RememberWindow(WindowPlacement placement)
    {
        if (!placement.IsSane || placement == Window)
        {
            return;
        }

        Window = placement;
        Save();
    }

    public ToolVersion? Picked(string tool) => _picked.TryGetValue(tool, out ToolVersion version) ? version : null;

    /// <summary>연 프로젝트 폴더 — 마지막에 연 것이 맨 앞이다. 폴더가 지금도 있는지는 보지 않는다.</summary>
    public IReadOnlyList<string> Projects => _projects;

    /// <summary>그 프로젝트를 마지막으로 연 때 — 모르면(옛 런처가 쓴 파일) <c>null</c>.</summary>
    public DateTimeOffset? Opened(string folder) => _opened.TryGetValue(folder, out DateTimeOffset when) ? when : null;

    /// <summary>그 프로젝트에서 마지막에 튼 이야기 — 없으면 <c>null</c>.</summary>
    public string? Played(string folder) => _played.TryGetValue(folder, out string? story) ? story : null;

    /// <summary>그 프로젝트에서 이 이야기를 틀었다고 적는다 — 기억하는 프로젝트만. 쓰지 못해도 던지지 않는다.</summary>
    public void SetPlayed(string folder, string story) => RememberStory(_played, folder, story);

    /// <summary>비교 재생과 무관하게 프로젝트마다 작업할 이야기를 기억한다.</summary>
    public string? SelectedStory(string folder) => _selected.GetValueOrDefault(folder);

    public void SelectStory(string folder, string story) => RememberStory(_selected, folder, story);

    private void RememberStory(Dictionary<string, string> stories, string folder, string story)
    {
        if (!Remembers(folder) || stories.GetValueOrDefault(folder) == story)
        {
            return;
        }

        stories[folder] = story;
        Save();
    }

    /// <summary>그 프로젝트를 맨 앞에 두고 연 때를 적는다 — 열 때마다. 쓰지 못해도 던지지 않는다.</summary>
    public void TouchProject(string folder, DateTimeOffset when)
    {
        _projects.RemoveAll(known => Same(known, folder));
        _projects.Insert(0, folder);
        _opened.Remove(folder);
        _opened[folder] = when;

        _activity[folder] = when;
        TrimProjects();
        Save();
    }

    // 고정은 표시 순서에만 적용한다. 현재 프로젝트는 언제나 _projects[0]이다.
    public bool IsPinned(string folder) => _pinned.Contains(folder);

    public void PinProject(string folder, bool pin)
    {
        if (!Remembers(folder) || IsPinned(folder) == pin)
        {
            return;
        }

        if (pin)
        {
            _pinned.Add(folder);
        }
        else
        {
            _pinned.Remove(folder);
            TrimProjects(folder);
        }
        Save();
    }

    public DateTimeOffset? LastUsed(string folder)
        => _activity.TryGetValue(folder, out DateTimeOffset when) ? when : Opened(folder);

    public void RecordUse(string folder, DateTimeOffset when)
    {
        if (Remembers(folder))
        {
            _activity[folder] = when;
            Save();
        }
    }

    // 고정한 작품을 제외한 최근 스무 개를 남긴다.
    private void TrimProjects(string? keep = null)
    {
        // 오래된 고정을 해제해도 그 순간 해당 행이 목록에서 사라지지 않게 한다.
        foreach (string folder in _projects.Where(f => !IsPinned(f))
            .OrderByDescending(f => keep is not null && Same(keep, f)).Skip(MaxProjects).ToArray())
        {
            _projects.Remove(folder);
            ClearHistory(folder);
        }
    }

    private void ClearHistory(string folder)
    {
        _pinned.Remove(folder);
        _opened.Remove(folder);
        _activity.Remove(folder);
        _played.Remove(folder);
        _selected.Remove(folder);
    }

    /// <summary>그 프로젝트를 잊는다 — 폴더는 건드리지 않는다.</summary>
    public void ForgetProject(string folder)
    {
        if (_projects.RemoveAll(known => Same(known, folder)) > 0)
        {
            ClearHistory(folder);
            Save();
        }
    }

    private bool Remembers(string folder) => _projects.Any(known => Same(known, folder));

    // Windows의 경로는 대소문자를 가리지 않는다.
    private static bool Same(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    /// <summary>고른 판을 적고 파일에 쓴다. <c>null</c>이면 잊는다. 쓰지 못해도 던지지 않는다 — 다음에 켤 때 가장 높은 판이 골라질 뿐이다.</summary>
    public void Pick(string tool, ToolVersion? version)
    {
        if (version is { } value)
        {
            if (_picked.TryGetValue(tool, out ToolVersion current) && current == value)
            {
                return;
            }

            _picked[tool] = value;
        }
        else if (!_picked.Remove(tool))
        {
            return;
        }

        Save();
    }

    private void Save()
    {
        JsonObject picked = [];

        foreach ((string name, ToolVersion value2) in _picked.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            picked[name] = value2.ToString();
        }

        JsonArray projects = [];

        foreach (string folder in _projects)
        {
            projects.Add(folder);
        }

        JsonObject opened = [];
        JsonObject activity = [];
        JsonArray pins = [];

        foreach (string folder in _projects)
        {
            if (IsPinned(folder))
            {
                pins.Add(folder);
            }
            if (_activity.TryGetValue(folder, out DateTimeOffset used))
            {
                activity[folder] = used.ToString("o", CultureInfo.InvariantCulture);
            }
            if (_opened.TryGetValue(folder, out DateTimeOffset when))
            {
                opened[folder] = when.ToString("o", CultureInfo.InvariantCulture);
            }
        }

        JsonObject played = [];
        JsonObject selected = [];

        foreach (string folder in _projects)
        {
            if (_played.TryGetValue(folder, out string? story))
            {
                played[folder] = story;
            }

            if (SelectedStory(folder) is { } choice)
            {
                selected[folder] = choice;
            }
        }

        JsonObject root = new() { ["format"] = Format, ["picked"] = picked, ["projects"] = projects, ["opened"] = opened, ["played"] = played, ["selectedStory"] = selected };

        root["pinnedProjects"] = pins;
        root["activity"] = activity;
        if (Window is { } window)
        {
            root["window"] = new JsonObject
            {
                ["x"] = window.X,
                ["y"] = window.Y,
                ["width"] = Math.Round(window.Width),
                ["height"] = Math.Round(window.Height),
                ["maximized"] = window.Maximized,
            };
        }

        try
        {
            File.WriteAllText(
                _path,
                root.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + "\n");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // 쓰지 못해도 던지지 않는다 — 다음에 켤 때 가장 높은 판이 골라지고 프로젝트를 다시 고를 뿐이다.
        }
    }
}
