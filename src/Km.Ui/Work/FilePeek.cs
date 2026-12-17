namespace Km.Ui.Work;

/// <summary>두 쪽이 다른 한 군데. 줄은 보이기 좋게 다듬은 것이다. <c>More</c>는 다 보이지 않은 줄의 수다.</summary>
public sealed record PeekHunk(IReadOnlyList<string> Mine, IReadOnlyList<string> Theirs, int MineMore, int TheirsMore);

/// <summary>
/// 파일 하나의 두 쪽을 견준 것. 고르기 전에, 되찾기 전에 내용을 보려는 것이다 (PLATFORM S5 — 사람이 고른다).
/// 글이면 다른 줄을, 그림이면 두 그림을, 그 밖이면 크기를 보인다. 크기가 null이면 그쪽에는 파일이 없다.
/// </summary>
public sealed record FilePeek(PeekKind Kind, long? MineSize, long? TheirsSize, string? MineFile, string? TheirsFile,
    IReadOnlyList<PeekHunk> Hunks, int MoreHunks, string? Note);

public enum PeekKind { Text, Image, Other }

/// <summary>두 파일을 견준다. 화면을 모른다. 서버도 라이브러리도 파일의 내용을 읽지 않으므로 이것은 앱의 일이다.</summary>
public static class FilePeeks
{
    const int MaxTextBytes = 2 * 1024 * 1024;
    const int MaxHunks = 12;
    const int MaxLines = 8;
    const int MaxLineLength = 160;

    /// <summary><paramref name="mine"/>과 <paramref name="theirs"/>는 파일의 자리다. 없는 쪽은 null이거나 없는 파일이다.</summary>
    public static FilePeek Compare(string? mine, string? theirs, string path)
    {
        var (a, b) = (Existing(mine), Existing(theirs));
        var (sizeA, sizeB) = (a?.Length, b?.Length);
        try
        {
            if (Path.GetExtension(path).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg")
                return new(PeekKind.Image, sizeA, sizeB, a?.FullName, b?.FullName, [], 0, null);
            if ((a is null || IsText(a)) && (b is null || IsText(b)) && (a ?? b) is not null)
            {
                var hunks = Diff(Lines(a), Lines(b), out var more);
                var note = hunks.Count > 0 ? null
                    : a is not null && b is not null ? "보이는 글은 같다. 줄 끝이나 빈칸만 다르다."
                    : "빈 파일이다.";
                return new(PeekKind.Text, sizeA, sizeB, a?.FullName, b?.FullName, hunks, more, note);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new(PeekKind.Other, sizeA, sizeB, null, null, [], 0, "읽지 못했다. " + e.Message);
        }
        return new(PeekKind.Other, sizeA, sizeB, null, null, [], 0, (a ?? b) is null ? "두 쪽 모두 파일이 없다." : "글이나 그림이 아닌 파일이다. 크기만 견준다.");
    }

    static FileInfo? Existing(string? file) => file is not null && new FileInfo(file) is { Exists: true } info ? info : null;

    // 크지 않고, 앞머리에 0이 없으면 글로 본다.
    static bool IsText(FileInfo file)
    {
        if (file.Length > MaxTextBytes) return false;
        using var stream = file.OpenRead();
        Span<byte> head = stackalloc byte[4096];
        var read = stream.Read(head);
        return head[..read].IndexOf((byte)0) < 0;
    }

    static string[] Lines(FileInfo? file) => file is null ? [] : File.ReadAllText(file.FullName).Split('\n');

    /// <summary>
    /// 줄 단위로 견줘 다른 곳을 낸다. 앞뒤의 같은 줄을 먼저 걷고 가운데만 견준다 — 고친 곳은 대개 몇 줄이다.
    /// 가운데가 너무 크면 한 덩어리로 낸다. 줄 끝의 빈칸은 다르다고 보지 않는다.
    /// </summary>
    public static IReadOnlyList<PeekHunk> Diff(string[] mine, string[] theirs, out int moreHunks)
    {
        var a = Array.ConvertAll(mine, line => line.TrimEnd());
        var b = Array.ConvertAll(theirs, line => line.TrimEnd());
        var head = 0;
        while (head < a.Length && head < b.Length && a[head] == b[head]) head++;
        var tail = 0;
        while (tail < a.Length - head && tail < b.Length - head && a[^(tail + 1)] == b[^(tail + 1)]) tail++;
        var (n, m) = (a.Length - head - tail, b.Length - head - tail);
        List<(List<string> Mine, List<string> Theirs)> found = [];
        if (n == 0 && m == 0) { moreHunks = 0; return []; }

        if ((long)n * m > 1_000_000)
        {
            found.Add(([.. a.Skip(head).Take(n)], [.. b.Skip(head).Take(m)]));
        }
        else
        {
            // 가장 긴 같은 줄의 차례를 찾아, 그 사이에 낀 줄들을 다른 곳으로 묶는다.
            var table = new int[n + 1, m + 1];
            for (var i = n - 1; i >= 0; i--)
                for (var j = m - 1; j >= 0; j--)
                    table[i, j] = a[head + i] == b[head + j] ? table[i + 1, j + 1] + 1 : Math.Max(table[i + 1, j], table[i, j + 1]);
            (List<string> Mine, List<string> Theirs)? open = null;
            for (int i = 0, j = 0; i < n || j < m;)
            {
                if (i < n && j < m && a[head + i] == b[head + j])
                {
                    if (open is { } done) { found.Add(done); open = null; }
                    i++; j++;
                    continue;
                }
                open ??= ([], []);
                if (j >= m || i < n && table[i + 1, j] >= table[i, j + 1]) open.Value.Mine.Add(a[head + i++]);
                else open.Value.Theirs.Add(b[head + j++]);
            }
            if (open is { } last) found.Add(last);
        }

        // 빈 줄만 다른 곳은 보이지 않는다.
        found.RemoveAll(hunk => hunk.Mine.All(string.IsNullOrWhiteSpace) && hunk.Theirs.All(string.IsNullOrWhiteSpace));
        moreHunks = Math.Max(0, found.Count - MaxHunks);
        return [.. found.Take(MaxHunks).Select(hunk => new PeekHunk(Shown(hunk.Mine), Shown(hunk.Theirs),
            Math.Max(0, Kept(hunk.Mine).Count - MaxLines), Math.Max(0, Kept(hunk.Theirs).Count - MaxLines)))];
    }

    static List<string> Kept(List<string> lines) => [.. lines.Where(line => !string.IsNullOrWhiteSpace(line))];

    static List<string> Shown(List<string> lines) => [.. Kept(lines).Take(MaxLines).Select(Tidy)];

    // 대사 파일의 줄 끝에 붙는 줄 번호 표(#line:…)는 읽는 데 방해라 뗀다. 긴 줄은 자른다.
    static string Tidy(string line)
    {
        line = line.Trim();
        var tag = line.LastIndexOf(" #line:", StringComparison.Ordinal);
        if (tag > 0) line = line[..tag];
        // 원고 파일의 대사 줄("text": "…")은 대사만 보인다.
        const string key = "\"text\": \"";
        if (line.StartsWith(key, StringComparison.Ordinal))
        {
            line = line[key.Length..].TrimEnd(',');
            if (line.EndsWith('"')) line = line[..^1];
            line = line.Replace("\\\"", "\"").Replace("\\n", " ");
        }
        return line.Length > MaxLineLength ? line[..MaxLineLength] + "…" : line;
    }
}
