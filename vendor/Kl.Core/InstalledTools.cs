namespace Kl.Core;

/// <summary>깔린 판 하나 — <c>tools/&lt;tool&gt;/&lt;판&gt;/</c>과 그 안의 <c>release.json</c>.</summary>
public sealed record InstalledVersion(ToolVersion Version, string Directory, ReleaseManifest Manifest);

/// <summary>
/// 깔린 것을 읽는다. 진실은 폴더다(docs/SPEC.md §2) — 폴더의 이름이 판 번호이고 그 안의 <c>release.json</c>이 읽히면 깔린 것이다.
/// 까는 중인 폴더(<c>.partial</c>)와 읽히지 않는 폴더는 없는 것으로 본다.
/// </summary>
public sealed class InstalledTools(LauncherPaths paths)
{
    /// <summary>판이 높은 차례.</summary>
    public IReadOnlyList<InstalledVersion> List(string tool)
    {
        string toolDirectory = paths.ToolDirectory(tool);

        if (!Directory.Exists(toolDirectory))
        {
            return [];
        }

        List<InstalledVersion> found = [];

        foreach (string directory in Directory.GetDirectories(toolDirectory))
        {
            if (!ToolVersion.TryParse(Path.GetFileName(directory), out ToolVersion version))
            {
                continue;
            }

            try
            {
                string json = File.ReadAllText(Path.Combine(directory, LauncherPaths.ManifestFileName));

                if (ReleaseManifest.Parse(json, tool, version).Manifest is { } manifest)
                {
                    found.Add(new InstalledVersion(version, directory, manifest));
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // release.json이 없다 — 런처가 깐 것이 아니다.
            }
        }

        found.Sort((left, right) => right.Version.CompareTo(left.Version));
        return found;
    }
}
