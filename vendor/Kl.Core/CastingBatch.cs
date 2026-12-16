namespace Kl.Core;

/// <summary>같은 볼륨에서 검증을 끝내고 원본이 그대로인 파일만 교체한다. 중간 실패 시 역순으로 복원한다.</summary>
internal sealed class CastingBatch : IDisposable
{
    private readonly List<(string Source, string Target, string? OldHash)> _writes = [];
    private bool _keep;
    public string Root { get; }

    internal CastingBatch(string project)
    {
        Root = Directory.CreateDirectory(Path.Combine(project, $".ked-cast-{Guid.NewGuid():N}")).FullName;
    }

    internal void Add(string path, string destination, string? oldHash = null)
        => _writes.Add((path, destination, oldHash));

    internal static string? Fingerprint(string path)
    {
        ContentUnit.RejectLink(path);
        return File.Exists(path) ? CastingFile.Hash(File.ReadAllBytes(path)) : null;
    }

    internal void Commit()
    {
        Stack<Action> undo = new();
        try
        {
            foreach (var (source, target, oldHash) in _writes)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                if (oldHash != null)
                {
                    if (Fingerprint(target) != oldHash) throw new IOException($"작업 중 파일이 바뀌었습니다. {target}");
                    string backup = Path.Combine(Root, Guid.NewGuid().ToString("N"));
                    File.Replace(source, target, backup);
                    undo.Push(() => File.Move(backup, target, overwrite: true));
                }
                else if (Directory.Exists(source))
                {
                    Directory.Move(source, target);
                    undo.Push(() => Directory.Move(target, source));
                }
                else
                {
                    File.Move(source, target);
                    undo.Push(() => File.Move(target, source));
                }
            }
        }
        catch
        {
            List<string> errors = [];
            while (undo.TryPop(out var restore))
            {
                try { restore(); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { errors.Add(e.Message); }
            }
            if (errors.Count > 0)
            {
                _keep = true;
                throw new IOException($"복구하지 못한 파일이 있습니다. {Root} · {string.Join(" · ", errors)}");
            }
            throw;
        }
    }

    public void Dispose()
    {
        if (!_keep && Directory.Exists(Root)) Directory.Delete(Root, recursive: true);
    }
}
