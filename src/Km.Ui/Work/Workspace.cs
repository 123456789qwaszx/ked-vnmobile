using Km.Ui.Domain;

namespace Km.Ui.Work;

/// <summary>프로젝트 안의 이야기 하나. 이름은 <c>stories/</c> 아래의 폴더 이름이다.</summary>
public sealed record StoryEntry(string Name, string Folder, bool HasStaging);

/// <summary>기기에 있는 프로젝트 하나. <see cref="Id"/>는 저장 자리 아래의 폴더 이름이다.</summary>
public sealed record ProjectEntry(string Id, string Folder, string Name, IReadOnlyList<StoryEntry> Stories, string? Problem);

/// <summary>
/// 기기에 있는 프로젝트들. PC에서는 런처가 쥐는 일이다(프로젝트 목록 · 열기). 폰에서는 편집 앱의 첫 화면이 된다 (PLAN §1).
/// 프로젝트 폴더를 읽는 것은 런처의 도메인(Kl.Core)이 한다. 화면을 모른다.
/// </summary>
public static class Workspace
{
    public static string Root
    {
        get
        {
            var dir = Path.Combine(AppInfo.DataDir, "projects");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    public static IReadOnlyList<ProjectEntry> List() =>
        [.. Directory.EnumerateDirectories(Root).Select(Read).OfType<ProjectEntry>().OrderBy(p => p.Name, StringComparer.CurrentCulture).ThenBy(p => p.Id, StringComparer.Ordinal)];

    /// <summary>프로젝트 폴더가 아니면 null. 프로젝트 파일이 있는데 읽지 못하면 까닭을 담아 돌려준다.</summary>
    public static ProjectEntry? Read(string folder)
    {
        if (!File.Exists(Path.Combine(folder, Kl.Core.KedProject.FileName))) return null;
        var id = Path.GetFileName(Path.TrimEndingDirectorySeparator(folder));
        var read = Kl.Core.KedProject.Read(folder);
        if (read.Project is not { } project) return new ProjectEntry(id, folder, id, [], read.Problem ?? "읽지 못했다");
        var stories = project.Stories.Select(s => new StoryEntry(s.Name, s.Folder, s.HasStaging)).ToList();
        return new ProjectEntry(id, folder, project.Name, stories, null);
    }

    public static ProjectEntry? Find(string id) => Read(Path.Combine(Root, id));

    /// <summary>앱에 넣어 둔 견본을 새 프로젝트로 푼다. 있는 것을 덮지 않는다.</summary>
    public static ProjectEntry AddSample()
    {
        var folder = Path.Combine(Root, "sample-project");
        for (var n = 2; Directory.Exists(folder); n++) folder = Path.Combine(Root, "sample-project-" + n);
        DomainProbe.ExtractSampleTo(folder);
        return Read(folder) ?? throw new IOException("견본을 풀었는데 프로젝트로 읽히지 않는다");
    }
}
