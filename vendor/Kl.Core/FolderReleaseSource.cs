namespace Kl.Core;

/// <summary>
/// 폴더를 릴리스의 자리로 읽는다(docs/SPEC.md §4.3) — <c>&lt;폴더&gt;/&lt;tool&gt;/v0.1.0/release.json</c>과 그 곁의 zip.
/// 진짜 릴리스가 서기 전에 런처를 짓고, 시험이 네트워크 없이 돈다. 환경 변수 <c>KED_LAUNCHER_SOURCE</c>가 켠다.
/// </summary>
public sealed class FolderReleaseSource(string root) : IReleaseSource
{
    public const string EnvironmentVariable = "KED_LAUNCHER_SOURCE";

    public Task<ListingResult> ListAsync(string tool, string? etag, CancellationToken cancellation)
    {
        string toolDirectory = Path.Combine(root, tool);

        if (!Directory.Exists(toolDirectory))
        {
            return Task.FromResult(new ListingResult(ListingStatus.NotFound, [], Detail: toolDirectory));
        }

        List<ReleaseEntry> entries = [];

        foreach (string directory in Directory.GetDirectories(toolDirectory))
        {
            string tag = Path.GetFileName(directory);
            string manifest = Path.Combine(directory, LauncherPaths.ManifestFileName);

            if (!ToolVersion.TryParseTag(tag, out ToolVersion version) || !File.Exists(manifest))
            {
                continue;
            }

            Dictionary<string, string> assets = Directory.GetFiles(directory)
                .ToDictionary(file => Path.GetFileName(file), file => file, StringComparer.Ordinal);

            entries.Add(new ReleaseEntry(version, tag, directory, manifest, assets));
        }

        entries.Sort((left, right) => right.Version.CompareTo(left.Version));
        return Task.FromResult(new ListingResult(ListingStatus.Fresh, entries));
    }

    public Task<string> ReadTextAsync(string location, CancellationToken cancellation)
    {
        try
        {
            return Task.FromResult(File.ReadAllText(location));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new ReleaseSourceException(exception.Message, exception);
        }
    }

    public async Task DownloadAsync(string location, string destinationPath, IProgress<DownloadProgress>? progress, CancellationToken cancellation)
    {
        try
        {
            await using FileStream source = File.OpenRead(location);
            await using FileStream destination = File.Create(destinationPath);
            await StreamCopy.RunAsync(source, destination, source.Length, progress, cancellation).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new ReleaseSourceException(exception.Message, exception);
        }
    }
}

internal static class StreamCopy
{
    public static async Task RunAsync(Stream source, Stream destination, long? total, IProgress<DownloadProgress>? progress, CancellationToken cancellation)
    {
        byte[] buffer = new byte[81920];
        long received = 0;
        int read;

        while ((read = await source.ReadAsync(buffer, cancellation).ConfigureAwait(false)) > 0)
        {
            await destination.WriteAsync(buffer.AsMemory(0, read), cancellation).ConfigureAwait(false);
            received += read;
            progress?.Report(new DownloadProgress(received, total));
        }
    }
}
