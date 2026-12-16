using System.Text;
using System.Text.Json;

namespace Sa.Core;

/// <summary>세워 볼 인물 하나 — 옷 · 표정을 비우면 플레이어가 고른다(<c>a</c> · <c>01</c>, 없으면 그 인물의 첫 옷 · 첫 표정).</summary>
public sealed record StandFigure(string Character, string? Outfit = null, string? Expression = null)
{
    /// <summary>명령줄의 꼴 — <c>인물[:옷[:표정]]</c>(비운 칸은 빈다 — <c>maru::02</c>).</summary>
    public string Argument
        => Expression is not null ? $"{Character}:{Outfit}:{Expression}"
            : Outfit is not null ? $"{Character}:{Outfit}"
            : Character;

    public string Describe() => string.Join(" · ", new[] { Character, Outfit, Expression }.Where(part => part is not null));
}

/// <summary>
/// 「세워 보기」 요청 — 플레이어에게 "이 인물을 이 배경 앞에 세워라"(런타임 <c>docs/PLAN_player.md</c> §5.3 — 플레이어 0.4부터).
/// 꼴은 플레이어가 정본이다 — 요청 파일의 <c>stand</c>와 명령줄의 <c>--stand</c> · <c>--background</c> · <c>--beside</c>.
/// </summary>
/// <param name="Background">배경의 키(<c>assets/backgrounds/</c> 아래 · 확장자 없음). 없으면 빈 배경.</param>
/// <param name="Beside">곁에 세울 인물 — 키를 견준다(A9). 없으면 혼자.</param>
public sealed record StandRequest(StandFigure Figure, string? Background = null, StandFigure? Beside = null)
{
    /// <summary>요청 파일의 글 — <c>{ "stand": { "character": …, "outfit": …, "expression": …, "background": …, "beside": { … } } }</c>. 비운 칸은 적지 않는다.</summary>
    public string ToJson()
    {
        using MemoryStream stream = new();

        using (Utf8JsonWriter json = new(stream, new JsonWriterOptions { Indented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            json.WriteStartObject();
            json.WriteStartObject("stand");
            WriteFigure(json, Figure);

            if (Background is not null)
            {
                json.WriteString("background", Background);
            }

            if (Beside is not null)
            {
                json.WriteStartObject("beside");
                WriteFigure(json, Beside);
                json.WriteEndObject();
            }

            json.WriteEndObject();
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }

    /// <summary>플레이어를 켤 때의 인자 — <c>--project &lt;프로젝트&gt; --stand …</c>(런타임 §5.1의 둘째 꼴).</summary>
    public IReadOnlyList<string> Arguments(string project)
    {
        List<string> arguments = ["--project", project, "--stand", Figure.Argument];

        if (Background is not null)
        {
            arguments.AddRange(["--background", Background]);
        }

        if (Beside is not null)
        {
            arguments.AddRange(["--beside", Beside.Argument]);
        }

        return arguments;
    }

    public string Describe()
    {
        StringBuilder text = new(Figure.Describe());

        if (Background is not null)
        {
            text.Append(" · 배경 ").Append(Background);
        }

        if (Beside is not null)
        {
            text.Append(" · 곁에 ").Append(Beside.Describe());
        }

        return text.ToString();
    }

    private static void WriteFigure(Utf8JsonWriter json, StandFigure figure)
    {
        json.WriteString("character", figure.Character);

        if (figure.Outfit is not null)
        {
            json.WriteString("outfit", figure.Outfit);
        }

        if (figure.Expression is not null)
        {
            json.WriteString("expression", figure.Expression);
        }
    }
}

/// <summary>플레이어에 말한 결과 — 화면은 <see cref="Message"/>를 알림 줄에 적는다.</summary>
public sealed record PlayerLinkResult(bool Done, string Message);

/// <summary>
/// <b>플레이어에 세워 보기</b> — Story Tools의 「재생」(<c>PlayerLink</c>)과 같은 차례다(런타임 <c>docs/PLAN_player.md</c> §5.5):
/// <list type="number">
///   <item>플레이어의 자리를 읽는다(<see cref="IOutside.FindPlayer"/> — PC의 자리 파일 <c>player.txt</c>를 읽기만 한다).
///         그 곁의 <c>release.json</c>으로 판을 보고 <see cref="StandSince"/>보다 낮으면 켜지도 쓰지도 않는다(옛 플레이어는 <c>stand</c>를 모른다).</item>
///   <item>프로젝트의 잠금(<c>player.lock</c>)으로 켜져 있는지 본다 — 쓰기로 열어 보고 곧 닫는다. 열리지 않으면 켜져 있다.</item>
///   <item>켜져 있으면 요청 파일(<c>player-request.json</c>)을 한 번에 바꿔 쓴다(<c>.tmp</c> → 이름 바꾸기).</item>
///   <item>꺼져 있으면 명령줄로 켠다(<see cref="IOutside.StartPlayer"/>) — 켤 때 이미 있던 요청 파일은 플레이어가 따르지 않는다.</item>
/// </list>
/// 던지지 않는다 — 못 했으면 까닭을 돌려준다. 이 툴이 쓰는 파일은 인물 파일과 이 요청 파일 둘이다(docs/PLAN.md §9.2).
/// </summary>
public static class PlayerLink
{
    /// <summary>플레이어의 자리 파일 — <c>%LOCALAPPDATA%\Ked\programs\player.txt</c>(플레이어와 런처가 적는다).</summary>
    public const string LocationFileName = "player.txt";

    /// <summary>요청 파일 — <c>&lt;프로젝트&gt;/player-request.json</c>(런타임 §5.3).</summary>
    public const string RequestFileName = "player-request.json";

    /// <summary>켜져 있음의 표시 — <c>&lt;프로젝트&gt;/player.lock</c>(런타임 §5.5). 파일이 있는 것이 아니라 쥐고 있는 것이 표시다.</summary>
    public const string LockFileName = "player.lock";

    /// <summary>플레이어 곁의 판 — 런처가 깔 때 둔다(<c>ked-release/1</c>의 <c>version</c>).</summary>
    public const string ReleaseFileName = "release.json";

    /// <summary>세워 보기를 아는 첫 판.</summary>
    public static readonly Version StandSince = new(0, 4, 0);

    /// <summary>인물 파일의 옷마다 배율 · 서는 자리(<c>outfits.&lt;옷&gt;.scale</c> · <c>offset</c>)를 읽는 첫 판(런타임 <c>docs/PLAN_player.md</c> §7.9 — N3).</summary>
    public static readonly Version OutfitAnchorsSince = new(0, 5, 0);

    /// <summary>깔린 플레이어의 판 — 자리를 찾지 못했거나 판을 모르면 <c>null</c>. 던지지 않는다.</summary>
    public static Version? InstalledVersion(IOutside outside)
        => outside.FindPlayer(out _) is { } player ? ReadVersion(player) : null;

    public static PlayerLinkResult Stand(string project, StandRequest request, IOutside outside)
    {
        string? player = outside.FindPlayer(out string why);

        if (player is not null && ReadVersion(player) is { } version && version < StandSince)
        {
            return new(false, $"플레이어 {StandSince.ToString(2)} 이상이 필요하다 — 깔린 판은 {version.ToString(3)}이다. 런처에서 Player를 받는다.");
        }

        if (IsRunning(project))
        {
            return WriteRequest(project, request) is { } problem
                ? new(false, $"플레이어에 요청을 쓰지 못했다 — {problem}")
                : new(true, $"켜 둔 플레이어에 세웠다 — {request.Describe()}");
        }

        if (player is null)
        {
            return new(false, $"플레이어를 찾지 못했다 — {why}");
        }

        return outside.StartPlayer(player, request.Arguments(project)) is { } failed
            ? new(false, failed)
            : new(true, $"플레이어를 켜며 세운다 — {request.Describe()}");
    }

    /// <summary>
    /// 그 프로젝트의 플레이어가 켜져 있는가 — 잠금을 쓰기로 열어 보고 곧 닫는다. 열리지 않으면 켜져 있다.
    /// 파일이 없거나 열리면 꺼져 있다(파일이 남아 있는 것만으로는 켜져 있는 것이 아니다). 툴은 잠금을 만들지도 쥐지도 않는다.
    /// </summary>
    public static bool IsRunning(string project)
    {
        string path = Path.Combine(project, LockFileName);

        if (!File.Exists(path))
        {
            return false;
        }

        try
        {
            using FileStream probe = new(path, FileMode.Open, FileAccess.Write, FileShare.None);
            return false;
        }
        catch (IOException)
        {
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            // 쓸 수 없는 폴더다 — 켜져 있다고 볼 근거가 없다. 켜려다 플레이어가 까닭을 알린다.
            return false;
        }
    }

    /// <summary>플레이어 곁의 <c>release.json</c>이 적은 판. 없거나 읽지 못하면 <c>null</c>(손으로 지은 플레이어 — 판을 모른다).</summary>
    public static Version? ReadVersion(string player)
    {
        try
        {
            string file = Path.Combine(Path.GetDirectoryName(player) ?? string.Empty, ReleaseFileName);

            if (!File.Exists(file))
            {
                return null;
            }

            using JsonDocument release = JsonDocument.Parse(File.ReadAllText(file));

            return release.RootElement.ValueKind == JsonValueKind.Object
                   && release.RootElement.TryGetProperty("version", out JsonElement value)
                   && value.ValueKind == JsonValueKind.String
                   && Version.TryParse(value.GetString(), out Version? version)
                ? version
                : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            return null;
        }
    }

    // 한 번에 바꿔 쓴다 — 임시 파일의 이름은 .tmp로 끝낸다(.json으로 끝나면 플레이어가 그것까지 읽는다 — 런타임 §5.2).
    public static string? SendLive(string project, StandRequest request, DateTime expected)
        => WriteRequest(project, request, expected);

    public static DateTime RequestTime(string project)
        => File.GetLastWriteTimeUtc(Path.Combine(project, RequestFileName));

    private static string? WriteRequest(string project, StandRequest request, DateTime? expected = null)
    {
        string path = Path.Combine(project, RequestFileName);
        string temporary = path + $".{Guid.NewGuid():N}.tmp";

        try
        {
            File.WriteAllText(temporary, request.ToJson(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            if (expected.HasValue && RequestTime(project) != expected)
                throw new IOException("다른 도구에서 Player에 요청을 보냈습니다.");
            File.Move(temporary, path, overwrite: true);
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(temporary); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return exception.Message;
        }
    }
}
