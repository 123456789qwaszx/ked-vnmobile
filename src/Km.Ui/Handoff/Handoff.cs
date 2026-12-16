using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Km.Ui.Handoff;

/// <summary>
/// 편집 앱이 Player 앱에 넘기는 요청. 칸의 이름과 뜻은 PC의 <c>player-request.json</c>을 그대로 따른다
/// (런타임 docs/PLAN_player.md §5.3). 폰에서 더한 것은 v · project · revision 셋이다.
/// </summary>
public sealed class HandoffRequest
{
    [JsonPropertyName("v")] public int V { get; set; } = 1;
    /// <summary>작품을 가리는 이름. 받는 쪽은 이 이름의 폴더에 푼다.</summary>
    [JsonPropertyName("project")] public string Project { get; set; } = "";
    /// <summary>넘길 때마다 커진다. 늦게 온 옛 답이 지금의 것을 덮지 않게 답에 그대로 돌아온다.</summary>
    [JsonPropertyName("revision")] public int Revision { get; set; }
    [JsonPropertyName("story")] public string? Story { get; set; }
    /// <summary>이 줄부터 일반 재생. 이어하기 저장이 바뀐다.</summary>
    [JsonPropertyName("line")] public string? Line { get; set; }
    /// <summary>저장하지 않고 이 줄을 미리 본다.</summary>
    [JsonPropertyName("previewLine")] public string? PreviewLine { get; set; }
    /// <summary>previewLine과 함께 주면 그 줄의 이 시각(마이크로초)에 멈춘다.</summary>
    [JsonPropertyName("atUs")] public long? AtUs { get; set; }
    /// <summary>묶음의 지문. 받는 쪽이 같은 지문의 묶음을 이미 풀어 두었으면 다시 풀지 않아도 된다. 몰라도 되는 칸이다.</summary>
    [JsonPropertyName("pack")] public string? Pack { get; set; }
}

public sealed class HandoffReply
{
    [JsonPropertyName("v")] public int V { get; set; } = 1;
    /// <summary>applied · error</summary>
    [JsonPropertyName("type")] public string Type { get; set; } = "";
    [JsonPropertyName("revision")] public int Revision { get; set; }
    [JsonPropertyName("line")] public string? Line { get; set; }
    [JsonPropertyName("atUs")] public long? AtUs { get; set; }
    [JsonPropertyName("partial")] public bool Partial { get; set; }
    [JsonPropertyName("error")] public string? Error { get; set; }
    /// <summary>받는 쪽이 푼 파일 수와 걸린 시간. 시험에서만 본다.</summary>
    [JsonPropertyName("files")] public int Files { get; set; }
    [JsonPropertyName("ms")] public long Ms { get; set; }
    [JsonPropertyName("text")] public string? Text { get; set; }
}

[JsonSerializable(typeof(HandoffRequest))]
[JsonSerializable(typeof(HandoffReply))]
[JsonSourceGenerationOptions(DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
public partial class HandoffJson : JsonSerializerContext;

/// <param name="NoTarget">받는 앱이 이 기기에 없어서 보내지 못했다.</param>
public sealed record HandoffOutcome(bool Sent, string? Problem, HandoffReply? Reply, long PackMs, long PackBytes, bool NoTarget = false);

/// <summary>기기마다 다른 부분. Android용 껍데기가 끼운다. PC 창에서는 없다.</summary>
public interface IHandoffSender
{
    /// <summary>받는 앱을 열고, 돌아오면 답을 준다. <paramref name="adjacent"/>면 화면을 나눠 옆에 띄우고 답을 기다리지 않는다.</summary>
    Task<HandoffOutcome> SendAsync(string targetPackage, string packedProject, HandoffRequest request, bool adjacent);

    /// <summary>지금 화면을 나눠 쓰고 있는가. 그렇다면 옆에 띄우고 답을 기다리지 않는다.</summary>
    bool SplitScreen { get; }
}

public static class Handoff
{
    public const string Action = "app.ked.player.action.OPEN";
    public const string RequestExtra = "ked.request";
    public const string ReplyExtra = "ked.reply";
    /// <summary>진짜 Player의 앱 ID. 런타임 저장소의 Player Settings에 적힌 것과 같아야 한다.</summary>
    public const string PlayerTarget = "app.ked.player";
    /// <summary>받는 쪽 흉내(Km.PlayerStub)의 앱 ID. Player가 깔려 있지 않을 때 넘긴다.</summary>
    public const string StubTarget = "app.ked.playerstub.dev";

    public static IHandoffSender? Sender { get; set; }

    /// <summary>Player가 읽는 것만 한 덩이로 묶는다: <c>ked-project.json</c> · <c>game/</c> · <c>assets/</c>.</summary>
    public static (long Bytes, int Files) Pack(string projectRoot, string zipPath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(zipPath)!);
        if (File.Exists(zipPath)) File.Delete(zipPath);
        var files = 0;
        using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
        {
            void Add(string path)
            {
                zip.CreateEntryFromFile(path, Path.GetRelativePath(projectRoot, path).Replace('\\', '/'), CompressionLevel.Fastest);
                files++;
            }
            var manifest = Path.Combine(projectRoot, "ked-project.json");
            if (File.Exists(manifest)) Add(manifest);
            foreach (var folder in new[] { "game", "assets" })
            {
                var dir = Path.Combine(projectRoot, folder);
                if (!Directory.Exists(dir)) continue;
                foreach (var path in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)) Add(path);
            }
        }
        return (new FileInfo(zipPath).Length, files);
    }

    /// <summary>
    /// 묶음에 들어갈 것들의 지문. 파일의 이름 · 크기 · 고친 때로 짓는다. 묶음을 다시 지을지, 받는 쪽이 다시 풀지를 가른다.
    /// </summary>
    public static string Signature(string projectRoot)
    {
        var sb = new System.Text.StringBuilder();
        void Add(string path)
        {
            var info = new FileInfo(path);
            sb.Append(Path.GetRelativePath(projectRoot, path).Replace('\\', '/')).Append('|').Append(info.Length).Append('|').Append(info.LastWriteTimeUtc.Ticks).Append('\n');
        }
        var manifest = Path.Combine(projectRoot, "ked-project.json");
        if (File.Exists(manifest)) Add(manifest);
        foreach (var folder in new[] { "game", "assets" })
        {
            var dir = Path.Combine(projectRoot, folder);
            if (!Directory.Exists(dir)) continue;
            foreach (var path in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)) Add(path);
        }
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(sb.ToString())))[..16].ToLowerInvariant();
    }

    public static string ToJson(HandoffRequest request) => JsonSerializer.Serialize(request, HandoffJson.Default.HandoffRequest);
    public static string ToJson(HandoffReply reply) => JsonSerializer.Serialize(reply, HandoffJson.Default.HandoffReply);
    public static HandoffRequest? ParseRequest(string? json) => string.IsNullOrEmpty(json) ? null : JsonSerializer.Deserialize(json, HandoffJson.Default.HandoffRequest);
    public static HandoffReply? ParseReply(string? json) => string.IsNullOrEmpty(json) ? null : JsonSerializer.Deserialize(json, HandoffJson.Default.HandoffReply);

    /// <summary>답이 지금 보낸 요청의 것인지. 늦게 온 옛 답은 버린다.</summary>
    public static bool Matches(HandoffRequest request, HandoffReply reply) =>
        reply.Revision == request.Revision && reply.Line == (request.PreviewLine ?? request.Line) && reply.AtUs == request.AtUs;
}
