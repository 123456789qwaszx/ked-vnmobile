using System.Text.Json;

namespace Kl.Core;

// 선택한 이야기의 재생본에서 정적인 참조만 찾는다. 동적 참조는 검토 시 추가 재료를 포함할 수 있다.
internal sealed class DistributionStory(string root, string story)
{
    internal HashSet<string> Commands { get; } = new(StringComparer.Ordinal);
    private readonly HashSet<string> _nodes = new(StringComparer.Ordinal);
    private readonly HashSet<string> _calls = new(StringComparer.Ordinal);
    private readonly HashSet<string> _lines = new(StringComparer.Ordinal);
    private readonly HashSet<string> _motions = new(StringComparer.Ordinal);
    private readonly HashSet<string> _emojis = new(StringComparer.Ordinal);
    private readonly HashSet<string> _motionCalls = new(StringComparer.Ordinal);
    private readonly HashSet<string> _emojiCalls = new(StringComparer.Ordinal);
    private readonly HashSet<string> _characters = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _assets = new(StringComparer.OrdinalIgnoreCase);
    internal SortedSet<string> Files { get; } = new(StringComparer.Ordinal);
    internal SortedSet<string> Warnings { get; } = new(StringComparer.Ordinal);
    internal int Episodes { get; private set; }
    internal int Lines => _lines.Count;

    internal static IEnumerable<string> Walk(string root, string path)
    {
        string folder = ContentUnit.Resolve(root, path);
        if (!Directory.Exists(folder)) yield break;
        foreach (var entry in Directory.EnumerateFileSystemEntries(folder).Order(StringComparer.Ordinal))
        {
            string name = Path.GetFileName(entry);
            if (name.StartsWith('.')) continue;
            ContentUnit.RejectLink(entry);
            if (Directory.Exists(entry))
            {
                foreach (var child in Walk(root, path + "/" + name)) yield return child;
            }
            else yield return path + "/" + name;
        }
    }

    private JsonDocument Json(string relative)
    {
        using var stream = File.OpenRead(ContentUnit.Resolve(root, relative));
        return JsonDocument.Parse(stream);
    }

    internal void Inspect(bool allAssets)
    {
        ContentUnit.CheckPath(story);
        if (story.Contains('/')) throw new InvalidDataException("이야기 이름을 확인하세요.");
        string folder = "game/story/" + story;
        foreach (string file in Walk(root, folder))
            if (file.EndsWith(".yarn", StringComparison.OrdinalIgnoreCase) ||
                file.EndsWith(KedProject.ProgressionSuffix, StringComparison.OrdinalIgnoreCase) ||
                file.EndsWith(".motions.json", StringComparison.OrdinalIgnoreCase)) Files.Add(file);
        foreach (var name in new[] { "game/motions.json", "game/emojis.json" })
            if (File.Exists(ContentUnit.Resolve(root, name))) Files.Add(name);

        foreach (string file in Files)
        {
            if (file.EndsWith(".yarn", StringComparison.OrdinalIgnoreCase)) ReadYarn(file);
            else if (file.EndsWith(KedProject.ProgressionSuffix, StringComparison.OrdinalIgnoreCase)) ReadChapter(file);
            else
            {
                using var data = Json(file);
                bool emoji = file == "game/emojis.json";
                foreach (var entry in data.RootElement.GetProperty(emoji ? "emojis" : "motions").EnumerateArray())
                {
                    string name = Text(entry, "name");
                    (emoji ? _emojis : _motions).Add(name);
                    if (emoji && entry.TryGetProperty("rigs", out var rigs))
                        foreach (var rig in rigs.EnumerateArray())
                            if (rig.TryGetProperty("sprite", out var sprite) && sprite.GetString() is { Length: > 0 } key)
                                _assets.Add($"assets/emojis/{key}.png");
                }
            }
        }
        if (Episodes == 0 || _nodes.Count == 0) throw new InvalidDataException("진행 파일과 합성된 대본을 먼저 준비하세요.");
        foreach (string key in _motionCalls.Except(_motions)) Warnings.Add($"모션 목록에서 찾지 못했습니다 · {key}");
        foreach (string key in _emojiCalls.Except(_emojis)) Warnings.Add($"이모지 목록에서 찾지 못했습니다 · {key}");
        foreach (string node in _calls)
            if (!_nodes.Contains(node)) throw new InvalidDataException($"연결된 Yarn 노드를 찾을 수 없습니다 · {node}");

        foreach (string file in Walk(root, "assets"))
        {
            if (!AllowedAsset(file)) continue;
            bool portrait = file.Split('/') is ["assets", "portraits", var actor, ..] && _characters.Contains(actor);
            if (!_assets.Remove(file) && !portrait && !allAssets) continue;
            if (file.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                using var settings = Json(file);
                if (settings.RootElement.ValueKind != JsonValueKind.Object) throw new InvalidDataException(file);
            }
            else CastingMedia.Check(root, new(file.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)
                    ? CastingKind.Music : CastingKind.Background, file, file));
            Files.Add(file);
        }
        if (_assets.Count > 0) throw new InvalidDataException("참조한 파일이 없습니다 · " + string.Join(", ", _assets.Take(5)));
        foreach (string name in _characters)
            if (!Files.Any(f => f.StartsWith($"assets/portraits/{name}/", StringComparison.OrdinalIgnoreCase)
                && f.EndsWith(".png", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException($"캐릭터 그림이 없습니다 · {name}");
    }

    private static bool AllowedAsset(string file)
    {
        bool png = file.EndsWith(".png", StringComparison.OrdinalIgnoreCase);
        return file.Split('/') switch
        {
            ["assets", "portraits", _, "character.json"] => true,
            ["assets", "portraits", _, _, _] => png,
            ["assets", "backgrounds" or "cutin-panels" or "popups" or "emojis", _] => png,
            ["assets", "audio", ..] => file.EndsWith(".wav", StringComparison.OrdinalIgnoreCase),
            _ => false
        };
    }

    private static string Text(JsonElement obj, string key) =>
        obj.GetProperty(key).GetString() is { Length: > 0 } text ? text : throw new InvalidDataException($"값이 비어 있습니다 · {key}");

    private void ReadChapter(string file)
    {
        using var doc = Json(file);
        var chapter = doc.RootElement;
        string start = Text(chapter, "StartEpisodeId");
        Dictionary<string, string[]> graph = new(StringComparer.Ordinal);
        foreach (var node in chapter.GetProperty("Nodes").EnumerateArray())
        {
            string id = Text(node, "EpisodeId");
            if (node.TryGetProperty("DialogueEntryId", out var entry) && entry.GetString() is { Length: > 0 } title)
                _calls.Add(title);
            string[] targets = node.TryGetProperty("NextOptions", out var options)
                ? options.EnumerateArray().Select(o => Text(o, "TargetEpisodeId")).ToArray() : [];
            if (!graph.TryAdd(id, targets)) throw new InvalidDataException($"중복 에피소드 · {id}");
        }
        foreach (var target in graph.Values.SelectMany(t => t).Append(start))
            if (!graph.ContainsKey(target)) throw new InvalidDataException($"분기 대상이 없습니다 · {target}");
        Stack<string> pending = new([start]);
        HashSet<string> visited = new(StringComparer.Ordinal);
        while (pending.TryPop(out var current))
            if (visited.Add(current)) foreach (var next in graph[current]) pending.Push(next);
        foreach (var id in graph.Keys.Except(visited)) Warnings.Add($"시작점에서 연결되지 않은 에피소드 · {id}");
        Episodes += graph.Count;
    }

    private void ReadYarn(string file)
    {
        Dictionary<string, (string Actor, string Pose)> slots = new();
        bool inNode = false;
        foreach (string raw in File.ReadLines(ContentUnit.Resolve(root, file)))
        {
            string line = raw.Trim();
            if (line.StartsWith("//", StringComparison.Ordinal)) continue;
            if (line.StartsWith("title:", StringComparison.Ordinal))
            {
                string name = line[6..].Trim();
                if (inNode || name.Length == 0 || !_nodes.Add(name))
                    throw new InvalidDataException($"Yarn 노드가 겹치거나 닫히지 않았습니다 · {file} · {name}");
                slots.Clear();
                inNode = true;
            }
            if (line == "===") inNode = false;
            int tag = line.LastIndexOf(" #line:", StringComparison.Ordinal);
            if (tag >= 0 && !_lines.Add(line[(tag + 7)..].Split(' ')[0]))
                throw new InvalidDataException($"대사 ID가 중복됩니다 · {line[(tag + 7)..]}");
            if (!line.StartsWith("<<", StringComparison.Ordinal) || line.IndexOf(">>", StringComparison.Ordinal) is not > 2) continue;
            var args = line[2..line.IndexOf(">>", StringComparison.Ordinal)].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (args is ["at", _, var command, ..])
            {
                Commands.Add(command);
                args = args[2..];
            }
            else if (args is ["at", ..]) throw new InvalidDataException($"앵커 명령이 비어 있습니다 · {file}");

            switch (args)
            {
                case ["motion", _, var motion, ..]: _motionCalls.Add(motion); break;
                case ["emoji", _, var emoji, ..]: _emojiCalls.Add(emoji); break;
                case ["jump" or "detour", var target]: _calls.Add(target); break;
                case ["bg_spawn" or "bg_sprite" or "bigcard_open", _, var picture, ..]: _assets.Add($"assets/backgrounds/{picture}.png"); break;
                case ["cutin_open" or "cutin_panel", _, var panel, ..]: _assets.Add($"assets/cutin-panels/{panel}.png"); break;
                case ["popup", _, var popup, ..]: _assets.Add($"assets/popups/{popup}.png"); break;
                case ["bgm" or "sfx" or "voice", var sound, ..]:
                    _assets.Add("assets/" + (sound.StartsWith("audio/", StringComparison.Ordinal) ? sound : "audio/" + sound) + ".wav");
                    break;
                case ["cast", var slot, var actor, ..]:
                    string pose = args.ElementAtOrDefault(3) ?? "a";
                    slots[slot] = (actor, pose);
                    Portrait(actor, pose, args.ElementAtOrDefault(4));
                    break;
                case ["portrait", var subject, ..]: Portrait(subject, args.ElementAtOrDefault(2) ?? "a", args.ElementAtOrDefault(3)); break;
                case ["pose", var who, var next, ..] when slots.TryGetValue(who, out var prior):
                    slots[who] = (prior.Actor, next);
                    break;
                case ["face" or "face_swap", var who, var face, ..] when slots.TryGetValue(who, out var cast):
                    Portrait(cast.Actor, cast.Pose, face);
                    break;
            }
        }
        if (inNode) throw new InvalidDataException($"Yarn 노드가 닫히지 않았습니다 · {file}");
    }

    private void Portrait(string actor, string pose, string? face)
    {
        _characters.Add(actor);
        if (face != null) _assets.Add($"assets/portraits/{actor}/{pose}/{face}.png");
    }
}
