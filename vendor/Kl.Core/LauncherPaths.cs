namespace Kl.Core;

/// <summary>
/// 런처의 폴더(docs/SPEC.md §2). 창고와 툴은 이 안에 둔다 — 폴더째 옮기면 깐 툴도 함께 간다.
/// </summary>
public sealed class LauncherPaths
{
    public const string PartialSuffix = ".partial";

    public const string DownloadSuffix = ".part";

    public const string ManifestFileName = "release.json";

    public LauncherPaths(string root)
    {
        Root = Path.GetFullPath(root);
    }

    public string Root { get; }

    public string ToolsFile => Path.Combine(Root, "tools.json");

    public string StateFile => Path.Combine(Root, "state.json");

    public string CacheDirectory => Path.Combine(Root, "cache");

    public string LibraryDirectory => Path.Combine(Root, "library");

    public string DownloadsDirectory => Path.Combine(Root, "downloads");

    public string ToolsDirectory => Path.Combine(Root, "tools");

    public string ToolDirectory(string tool) => Path.Combine(ToolsDirectory, tool);

    public string VersionDirectory(string tool, ToolVersion version) => Path.Combine(ToolDirectory(tool), version.ToString());

    public string CacheFile(string tool) => Path.Combine(CacheDirectory, tool + ".json");

    /// <summary>견본을 두는 곳 — 런처가 정한 한 자리(docs/SPEC.md §8.5). 옛 견본도 이름을 바꿔 여기에 남는다.</summary>
    public string SamplesDirectory => Path.Combine(Root, "samples");

    /// <summary>런처의 견본 — <c>samples\sample-project</c>. 「견본 열기」가 여는 것이다.</summary>
    public string SampleProject => Path.Combine(SamplesDirectory, LauncherSession.SampleFolderName);

    /// <summary>견본을 어느 플레이어의 판에서 받았는가 — 판 한 줄(<c>0.3.0</c>). 새 판의 견본이 있는지 견준다.</summary>
    public string SampleOriginFile => Path.Combine(SamplesDirectory, LauncherSession.SampleFolderName + ".from.txt");

    /// <summary>런처 폴더에 쓸 수 있는가 — 못 쓰면 까닭을 돌려준다(예: Program Files에 풀었다).</summary>
    public string? WriteProblem()
    {
        string probe = Path.Combine(Root, $".write-probe-{Guid.NewGuid():N}");

        try
        {
            File.WriteAllText(probe, string.Empty);
            File.Delete(probe);
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return exception.Message;
        }
    }
}
