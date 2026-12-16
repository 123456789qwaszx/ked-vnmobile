using System.IO.Compression;
using System.Security.Cryptography;

namespace Kl.Core;

public enum InstallOutcome
{
    Installed,

    /// <summary>그 판은 이미 깔려 있다.</summary>
    AlreadyInstalled,

    Canceled,

    Failed,
}

public sealed record InstallResult(InstallOutcome Outcome, string? Reason = null)
{
    public bool Ok => Outcome is InstallOutcome.Installed or InstallOutcome.AlreadyInstalled;
}

public sealed record RemoveResult(bool Ok, string? Reason = null);

/// <summary>
/// 툴의 한 판을 깐다 · 지운다(docs/SPEC.md §5). 받기 → 지문 → 풀기 → 여는 파일 확인 → <c>release.json</c> 쓰기 →
/// 폴더의 이름 바꾸기. 마지막 한 번이 "깔렸다"이고, 그 앞에서 멈추면 흔적을 치운다. 옛 판은 건드리지 않는다.
/// </summary>
public sealed class ToolInstaller(IReleaseSource source, LauncherPaths paths)
{
    /// <summary>런처 v1이 보는 플랫폼.</summary>
    public const string Platform = "win-x64";

    public async Task<InstallResult> InstallAsync(
        string tool,
        ReleaseEntry entry,
        ReleaseManifest manifest,
        string manifestJson,
        IProgress<DownloadProgress>? progress,
        CancellationToken cancellation)
    {
        if (!manifest.Packages.TryGetValue(Platform, out ReleasePackage? package))
        {
            return Failed("이 PC용 꾸러미가 없다");
        }

        if (!entry.Assets.TryGetValue(package.Asset, out string? location))
        {
            return Failed($"릴리스에 {package.Asset}이 붙어 있지 않다");
        }

        string target = paths.VersionDirectory(tool, manifest.Version);

        if (Directory.Exists(target))
        {
            return new InstallResult(InstallOutcome.AlreadyInstalled);
        }

        string partial = target + LauncherPaths.PartialSuffix;
        string download = Path.Combine(paths.DownloadsDirectory, $"{tool}-{package.Asset}{LauncherPaths.DownloadSuffix}");

        try
        {
            Directory.CreateDirectory(paths.DownloadsDirectory);
            await source.DownloadAsync(location, download, progress, cancellation).ConfigureAwait(false);

            if (package.Sha256 is { } expected)
            {
                string actual = await HashAsync(download, cancellation).ConfigureAwait(false);

                if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                {
                    return Failed("받은 파일이 릴리스의 것과 다르다(지문이 다르다)");
                }
            }

            DeleteDirectory(partial);
            Directory.CreateDirectory(partial);

            if (Extract(download, partial, cancellation) is { } extractProblem)
            {
                return Failed(extractProblem);
            }

            if (!File.Exists(Path.Combine(partial, package.Run)))
            {
                return Failed($"꾸러미에 여는 파일 {package.Run}이 없다");
            }

            await File.WriteAllTextAsync(Path.Combine(partial, LauncherPaths.ManifestFileName), manifestJson, cancellation).ConfigureAwait(false);
            cancellation.ThrowIfCancellationRequested();
            Directory.Move(partial, target);
            return new InstallResult(InstallOutcome.Installed);
        }
        catch (OperationCanceledException)
        {
            return new InstallResult(InstallOutcome.Canceled);
        }
        catch (ReleaseSourceException exception)
        {
            return Failed($"받지 못했다 — {exception.Message}");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return Failed(exception.Message);
        }
        finally
        {
            DeleteFile(download);
            DeleteDirectory(partial);
        }
    }

    /// <summary>그 판의 폴더를 지운다. 툴이 도는 중이면 지우지 못한다 — 반쯤 지운 채로 두지 않으려고 먼저 폴더의 이름을 바꿔 본다.</summary>
    public RemoveResult Remove(string tool, ToolVersion version)
    {
        string target = paths.VersionDirectory(tool, version);

        if (!Directory.Exists(target))
        {
            return new RemoveResult(true);
        }

        string doomed = target + LauncherPaths.PartialSuffix;

        try
        {
            DeleteDirectory(doomed);
            Directory.Move(target, doomed);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new RemoveResult(false, "지우지 못했다 — 툴이 열려 있으면 닫고 다시");
        }

        DeleteDirectory(doomed);
        return new RemoveResult(true);
    }

    /// <summary>끊긴 받기 · 깔기가 남긴 것을 치운다 — 켤 때 한 번.</summary>
    public void CleanLeftovers()
    {
        try
        {
            if (Directory.Exists(paths.DownloadsDirectory))
            {
                foreach (string file in Directory.GetFiles(paths.DownloadsDirectory, "*" + LauncherPaths.DownloadSuffix))
                {
                    DeleteFile(file);
                }
            }

            if (Directory.Exists(paths.ToolsDirectory))
            {
                foreach (string toolDirectory in Directory.GetDirectories(paths.ToolsDirectory))
                {
                    foreach (string partial in Directory.GetDirectories(toolDirectory, "*" + LauncherPaths.PartialSuffix))
                    {
                        DeleteDirectory(partial);
                    }
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // 치우지 못한 것은 다음에 켤 때 다시 본다.
        }
    }

    /// <summary>zip을 푼다. 항목 하나라도 폴더 밖을 가리키면 아무것도 믿지 않는다 — 까닭을 돌려준다.</summary>
    private static string? Extract(string zipPath, string destination, CancellationToken cancellation)
    {
        string root = Path.GetFullPath(destination) + Path.DirectorySeparatorChar;

        using ZipArchive archive = ZipFile.OpenRead(zipPath);

        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            // Windows에서 만든 zip은 '\'를 쓰기도 한다 — 어느 쪽이든 폴더의 경계로 읽는다.
            string name = entry.FullName.Replace('\\', '/');

            if (name.Length == 0 || name.StartsWith('/') || name.Contains(':') || name.Split('/').Contains(".."))
            {
                return $"꾸러미의 항목이 푸는 폴더 밖을 가리킨다: {entry.FullName}";
            }
        }

        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            cancellation.ThrowIfCancellationRequested();

            string name = entry.FullName.Replace('\\', '/');
            string path = Path.GetFullPath(Path.Combine(root, name));

            if (!path.StartsWith(root, StringComparison.Ordinal))
            {
                return $"꾸러미의 항목이 푸는 폴더 밖을 가리킨다: {entry.FullName}";
            }

            if (name.EndsWith('/'))
            {
                Directory.CreateDirectory(path);
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            entry.ExtractToFile(path, overwrite: true);
        }

        return null;
    }

    private static async Task<string> HashAsync(string path, CancellationToken cancellation)
    {
        await using FileStream stream = File.OpenRead(path);
        byte[] hash = await SHA256.HashDataAsync(stream, cancellation).ConfigureAwait(false);
        return Convert.ToHexStringLower(hash);
    }

    private static InstallResult Failed(string reason) => new(InstallOutcome.Failed, reason);

    private static void DeleteFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // 켤 때 CleanLeftovers가 다시 본다.
        }
    }

    private static void DeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // 켤 때 CleanLeftovers가 다시 본다.
        }
    }
}
