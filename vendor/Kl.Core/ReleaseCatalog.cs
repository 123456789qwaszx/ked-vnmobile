using System.Text.Json;
using System.Text.Json.Nodes;

namespace Kl.Core;

/// <summary>툴 하나에 대해 런처가 아는 "받을 수 있는 것".</summary>
/// <param name="Latest">읽을 수 있는 가장 높은 판 — 없으면 <c>null</c>.</param>
/// <param name="ManifestJson"><paramref name="Latest"/>의 원문 — 깔 때 그 폴더에 그대로 쓴다.</param>
/// <param name="Skipped">건너뛴 릴리스와 까닭(깨진 <c>release.json</c>).</param>
/// <param name="NeedsNewerLauncher">더 높은 판이 있는데 이 런처가 읽지 못하는 형식이다.</param>
/// <param name="CheckedAt">마지막으로 목록을 확인한 때.</param>
/// <param name="Problem">이번에 확인하지 못했다면 그 까닭 — 그때 나머지는 받아 둔 것이다.</param>
public sealed record ToolReleases(
    string Tool,
    ReleaseEntry? Entry,
    ReleaseManifest? Latest,
    string? ManifestJson,
    IReadOnlyList<string> Skipped,
    bool NeedsNewerLauncher,
    DateTimeOffset? CheckedAt,
    string? Problem)
{
    public static ToolReleases Unknown(string tool, string? problem = null) => new(tool, null, null, null, [], false, null, problem);
}

/// <summary>
/// 릴리스의 목록을 가져와 "가장 높은 읽을 수 있는 판"을 정하고, 받아 둔다(docs/SPEC.md §4.1 · §4.2).
/// 닿지 못하면 받아 둔 것으로 답한다 — 던지지 않는다.
/// </summary>
public sealed class ReleaseCatalog(IReleaseSource source, LauncherPaths paths, Func<DateTimeOffset>? clock = null)
{
    public const string CacheFormat = "ked-launcher-cache/1";

    /// <summary>깨진 판을 건너뛰며 내려가는 가장 깊은 곳 — 그 아래는 보지 않는다.</summary>
    private const int MaxTries = 5;

    private readonly Func<DateTimeOffset> _clock = clock ?? (() => DateTimeOffset.Now);

    public async Task<ToolReleases> RefreshAsync(string tool, CancellationToken cancellation)
    {
        CacheRecord? cached = ReadCache(tool);
        ListingResult listing = await source.ListAsync(tool, cached?.ETag, cancellation).ConfigureAwait(false);

        switch (listing.Status)
        {
            case ListingStatus.Fresh:
                break;

            case ListingStatus.NotModified when cached is not null:
                CacheRecord touched = cached with { CheckedAt = _clock() };
                WriteCache(tool, touched);
                return touched.ToReleases(tool, null);

            default:
                return cached?.ToReleases(tool, Describe(listing)) ?? ToolReleases.Unknown(tool, Describe(listing));
        }

        List<string> skipped = [];
        bool needsNewer = false;
        ReleaseEntry? found = null;
        string? foundJson = null;

        foreach (ReleaseEntry entry in listing.Entries.Take(MaxTries))
        {
            string json;

            try
            {
                json = await source.ReadTextAsync(entry.ManifestLocation, cancellation).ConfigureAwait(false);
            }
            catch (ReleaseSourceException exception)
            {
                // 목록은 왔는데 파일을 못 받았다 — 반쯤 아는 채로 덮지 않고 받아 둔 것으로 답한다.
                string problem = $"release.json을 받지 못했다 — {exception.Message}";
                return cached?.ToReleases(tool, problem) ?? ToolReleases.Unknown(tool, problem);
            }

            ManifestRead read = ReleaseManifest.Parse(json, tool, entry.Version);

            if (read.Problem == ManifestProblem.None)
            {
                found = entry;
                foundJson = json;
                break;
            }

            if (read.Problem == ManifestProblem.NewerFormat)
            {
                needsNewer = true;
            }
            else
            {
                skipped.Add($"{entry.Tag} — {read.Reason}");
            }
        }

        CacheRecord fresh = new(listing.ETag, _clock(), found, foundJson, skipped, needsNewer);
        WriteCache(tool, fresh);
        return fresh.ToReleases(tool, null);
    }

    /// <summary>받아 둔 것만 — 네트워크에 묻지 않는다.</summary>
    public ToolReleases Cached(string tool) => ReadCache(tool)?.ToReleases(tool, null) ?? ToolReleases.Unknown(tool);

    private static string Describe(ListingResult listing) => listing.Status switch
    {
        ListingStatus.RateLimited when listing.RetryAt is { } at => $"GitHub이 잠시 막았다 — {at.ToLocalTime():HH:mm}부터 다시",
        ListingStatus.RateLimited => "GitHub이 잠시 막았다 — 잠시 뒤 다시",
        ListingStatus.NotFound => $"릴리스의 자리를 찾지 못했다 — {listing.Detail}",
        _ => listing.Detail is { Length: > 0 } detail ? $"닿지 못했다 — {detail}" : "닿지 못했다",
    };

    private sealed record CacheRecord(
        string? ETag,
        DateTimeOffset CheckedAt,
        ReleaseEntry? Entry,
        string? ManifestJson,
        IReadOnlyList<string> Skipped,
        bool NeedsNewerLauncher)
    {
        public ToolReleases ToReleases(string tool, string? problem)
        {
            ReleaseManifest? manifest = Entry is not null && ManifestJson is not null
                ? ReleaseManifest.Parse(ManifestJson, tool, Entry.Version).Manifest
                : null;

            return manifest is null
                ? new ToolReleases(tool, null, null, null, Skipped, NeedsNewerLauncher, CheckedAt, problem)
                : new ToolReleases(tool, Entry, manifest, ManifestJson, Skipped, NeedsNewerLauncher, CheckedAt, problem);
        }
    }

    private CacheRecord? ReadCache(string tool)
    {
        try
        {
            if (JsonNode.Parse(File.ReadAllText(paths.CacheFile(tool))) is not JsonObject root
                || Text(root["format"]) != CacheFormat
                || !DateTimeOffset.TryParse(Text(root["checkedAt"]), null, System.Globalization.DateTimeStyles.RoundtripKind, out DateTimeOffset checkedAt))
            {
                return null;
            }

            ReleaseEntry? entry = null;

            if (root["entry"] is JsonObject e
                && ToolVersion.TryParseTag(Text(e["tag"]), out ToolVersion version)
                && Text(e["manifest"]) is { } manifest
                && e["assets"] is JsonObject assetsNode)
            {
                Dictionary<string, string> assets = new(StringComparer.Ordinal);

                foreach ((string name, JsonNode? location) in assetsNode)
                {
                    if (Text(location) is { } value)
                    {
                        assets[name] = value;
                    }
                }

                entry = new ReleaseEntry(version, Text(e["tag"])!, Text(e["page"]) ?? string.Empty, manifest, assets);
            }

            List<string> skipped = root["skipped"] is JsonArray array
                ? array.Select(Text).Where(s => s is not null).Select(s => s!).ToList()
                : [];

            return new CacheRecord(
                Text(root["etag"]),
                checkedAt,
                entry,
                Text(root["manifestJson"]),
                skipped,
                root["needsNewerLauncher"]?.GetValueKind() == JsonValueKind.True);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private void WriteCache(string tool, CacheRecord cached)
    {
        JsonObject root = new()
        {
            ["format"] = CacheFormat,
            ["etag"] = cached.ETag,
            ["checkedAt"] = cached.CheckedAt.ToString("O"),
            ["needsNewerLauncher"] = cached.NeedsNewerLauncher,
            ["skipped"] = new JsonArray(cached.Skipped.Select(s => (JsonNode?)JsonValue.Create(s)).ToArray()),
            ["manifestJson"] = cached.ManifestJson,
        };

        if (cached.Entry is { } entry)
        {
            JsonObject assets = [];

            foreach ((string name, string location) in entry.Assets)
            {
                assets[name] = location;
            }

            root["entry"] = new JsonObject
            {
                ["tag"] = entry.Tag,
                ["page"] = entry.PageUrl,
                ["manifest"] = entry.ManifestLocation,
                ["assets"] = assets,
            };
        }

        try
        {
            Directory.CreateDirectory(paths.CacheDirectory);
            File.WriteAllText(paths.CacheFile(tool), root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // 받아 두지 못했을 뿐이다 — 다음에 다시 묻는다.
        }
    }

    private static string? Text(JsonNode? node)
        => node is not null && node.GetValueKind() == JsonValueKind.String ? node.GetValue<string>() : null;
}
