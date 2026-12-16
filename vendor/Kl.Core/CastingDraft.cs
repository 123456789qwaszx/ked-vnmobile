using System.Diagnostics;
using System.Text;

namespace Kl.Core;

/// <summary>화자가 바뀔 때 한 자리의 인물을 교체한다. 대사와 줄 ID는 내보낸 그대로 둔다.</summary>
internal static class CastingDraft
{
    internal static string Render(string file, string dialogue, IReadOnlyDictionary<string, string> bindings)
    {
        var output = new StringBuilder();
        string? showing = null;
        bool sceneStarted = false, inNode = false, hasSlot = false;
        int conditions = 0;
        foreach (string raw in dialogue.ReplaceLineEndings("\n").Split('\n'))
        {
            string line = raw.TrimStart();
            string indent = raw[..(raw.Length - line.Length)];
            void Command(string command) => output.Append(indent).Append("<<at start ").Append(command).Append(">>\n");

            if (line == "---")
            {
                inNode = true;
                hasSlot = false;
                showing = null;
                conditions = 0;
            }
            else if (line == "===") inNode = false;
            else if (inNode && line.StartsWith("<<", StringComparison.Ordinal))
            {
                if (line.StartsWith("<<if ", StringComparison.Ordinal)) conditions++;
                if (line.StartsWith("<<endif>>", StringComparison.Ordinal)) conditions--;
                showing = null;
            }
            else if (inNode && !line.StartsWith("//", StringComparison.Ordinal) && line.Contains(" #line:", StringComparison.Ordinal))
            {
                if (!sceneStarted)
                {
                    if (conditions != 0 && (bindings.ContainsKey("background/" + file) || bindings.ContainsKey("music/" + file)))
                        throw new InvalidDataException($"{file}에서 첫 대사가 조건문 안에 있습니다. 공통 대사를 먼저 두거나 배경과 음악을 연출에서 배치하세요.");
                    if (bindings.TryGetValue("background/" + file, out var background))
                    {
                        Command($"bg_spawn bg_main {Path.GetFileNameWithoutExtension(background)}");
                        Command("bg_fade_in bg_main 0.3s");
                    }
                    if (bindings.TryGetValue("music/" + file, out var music))
                        Command($"bgm audio/{Path.GetFileNameWithoutExtension(music)} 0.5s");
                    sceneStarted = true;
                }

                int colon = line.IndexOf(": ", StringComparison.Ordinal);
                if (colon > 0 && bindings.TryGetValue("speaker/" + line[..colon], out var face) && face != showing)
                {
                    string[] parts = face.Split('/');
                    if (!hasSlot)
                    {
                        Command("slot s1 stage00 14");
                        if (conditions == 0) hasSlot = true;
                    }
                    Command($"cast s1 {parts[2]} {parts[3]} {Path.GetFileNameWithoutExtension(parts[4])}");
                    Command("place s1 0u 1.092u 0fr");
                    Command("fade_in s1 0fr");
                    showing = face;
                }
            }
            output.Append(raw).Append('\n');
        }
        if (!sceneStarted && (bindings.ContainsKey("background/" + file) || bindings.ContainsKey("music/" + file)))
            throw new InvalidDataException($"배경이나 음악을 붙일 대사가 없습니다. {file}");
        return output.ToString(0, output.Length - 1);
    }

    // 런처가 선택한 Story Tools의 CLI만 호출한다. 외부 프로젝트의 compose.json은 넘기지 않는다.
    internal static void Compose(string executable, string staging)
    {
        var start = new ProcessStartInfo(executable)
        {
            ArgumentList = { "compose", staging, "--utf8" },
            WorkingDirectory = Path.GetDirectoryName(executable)!,
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        using var process = Process.Start(start) ?? throw new IOException("Story Tools를 실행할 수 없습니다.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(60000))
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit();
            throw new IOException("Story Tools 합성 시간이 60초를 넘었습니다.");
        }
        string error = stderr.GetAwaiter().GetResult().Trim();
        string text = stdout.GetAwaiter().GetResult().Trim();
        if (process.ExitCode != 0)
            throw new InvalidDataException($"Story Tools 합성 실패 · {(error.Length == 0 ? text : error)}");
    }
}
