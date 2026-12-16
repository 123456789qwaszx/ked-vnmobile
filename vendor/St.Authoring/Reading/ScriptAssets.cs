using Ked.Presentation.Core;
using St.Authoring.Composing;
using St.Authoring.Scripts;

namespace St.Authoring.Reading;

/// <summary>
/// 대본이 부르는 재료 하나 — 그 커맨드의 이름 칸 하나(docs/CLI.md 「재료의 목록」 · <c>st-assets/1</c>).
/// </summary>
/// <param name="Catalog">명세 표의 그 칸의 목록(<see cref="CommandArgSpec.Catalog"/>) 그대로 — <c>background</c> · <c>character</c> · <c>face</c> · <c>bgm</c> ….</param>
/// <param name="Name">대본에 적힌 그대로의 이름(대소문자도).</param>
/// <param name="Story">이야기 — <c>game/story/</c> 아래 첫 폴더의 이름. 그 폴더 밖이면 null.</param>
/// <param name="File">대본 파일 — 프로젝트에서 본 경로(구분자 <c>/</c>).</param>
/// <param name="Line">그 커맨드가 딸린 줄의 ID(<c>#line:</c> 뒤 — 앞의 <c>line:</c>은 뗐다). 줄에 딸리지 않으면 null.</param>
/// <param name="Command">커맨드의 이름.</param>
/// <param name="Character">표정 · 포즈(<c>face</c> · <c>pose</c>)일 때 그 슬롯의 인물 — 같은 커맨드의 인물 칸이나, 앞에서 그 슬롯에 세운 사람. 모르면 null.</param>
/// <param name="Pose">표정(<c>face</c>)일 때 그 인물의 옷(포즈) — 모르면 null.</param>
public sealed record AssetUse(
    string Catalog, string Name, string? Story, string File, string? Line, string Command, string? Character = null, string? Pose = null);

/// <summary>읽지 못한 대본 하나 — 나머지는 읽는다.</summary>
public sealed record AssetUseProblem(string File, string Why);

/// <summary>프로젝트 하나의 대본이 부르는 재료 — 파일의 차례, 파일 안에서는 원문의 차례.</summary>
public sealed record AssetUses(string Project, int Scripts, IReadOnlyList<AssetUse> Uses, IReadOnlyList<AssetUseProblem> Problems);

/// <summary>
/// 대본이 부르는 재료의 목록(docs/PLAN.md §2.14 · ked-story-assets M1b) — Story Assets가 이 목록과 프로젝트의 <c>assets/</c>를 맞대 본다.
/// 그 툴은 yarn을 읽지 않으므로 이 목록의 꼴(<see cref="Format"/>)이 두 저장소의 약속이다 — 뜻을 바꾸면 꼴의 수를 올린다.
///
///   읽는 것은 **플레이어가 트는 대본** — <c>&lt;프로젝트&gt;/game/story/</c> 아래(하위 폴더까지)의 <c>*.yarn</c>. 연출 층(<c>stories/*/staging</c>)이 아니다.
///   종류는 새로 짓지 않고 명세 표의 이름 칸에 붙은 목록(catalog)으로 가른다. 목록이 붙은 이름 칸이면 모두 낸다 — 받는 쪽이 모르는 목록은 넘어간다.
///   적힌 칸만 낸다 — 비었거나 생략값으로 가는 칸은 내지 않는다. 대본에 적힌 커맨드는 앵커에 붙었든 아니든 모두 본다(줄에 딸리지 않으면 줄 ID가 null).
///   표정 · 포즈의 칸은 그 슬롯의 인물(과 표정이면 옷)을 붙인다 — 같은 커맨드에 인물 칸이 있으면 그것, 없으면 앞에서 그 슬롯에 세운 사람(<see cref="SlotCast.Tally"/>).
///   셈은 파일 안 원문의 차례로만 한다 — 다른 노드에서 건너오는 진행은 모른다(슬롯의 칸에 뜨는 글과 같다).
///
/// 읽기만 한다 — 대본을 고치는 길(<c>LineEditor</c>)을 지나지 않는다.
/// </summary>
public static class ScriptAssets
{
    /// <summary>이 목록의 꼴 — 뜻을 바꾸면 수를 올린다(Story Assets가 이 글을 맞춰 본다).</summary>
    public const string Format = "st-assets/1";

    private const string FaceCatalog = "face";
    private const string PoseCatalog = "pose";
    private const string CharacterCatalog = "character";
    private const string LineIdPrefix = "line:";

    /// <summary>
    /// 그 자리(프로젝트 폴더나 그 안의 아무 자리)가 든 프로젝트의 대본이 부르는 재료. 프로젝트 밖이면 null.
    /// 대본이 하나도 없으면 빈 목록이다.
    /// </summary>
    public static AssetUses? Read(string path, StageCommandSpecTable specs)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(specs);

        if (ProjectFolder.Find(path) is not { } project)
        {
            return null;
        }

        string storyRoot = Path.Combine(ProjectFolder.GameFolder(project), ProjectFolder.GameStoryFolderName);
        List<AssetUse> uses = [];
        List<AssetUseProblem> problems = [];
        int scripts = 0;

        foreach (string file in ScriptsUnder(storyRoot, project, problems))
        {
            string relative = Path.GetRelativePath(project, file).Replace('\\', '/');
            ScriptFile script;

            try
            {
                script = ScriptFile.Load(file);
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                problems.Add(new AssetUseProblem(relative, exception.Message));
                continue;
            }

            scripts++;
            uses.AddRange(UsesIn(script.Text, relative, StoryOf(storyRoot, file), specs));
        }

        return new AssetUses(project, scripts, uses, problems);
    }

    /// <summary>yarn 글 하나가 부르는 재료 — 원문의 차례. 파일 이름(<paramref name="file"/>)과 이야기는 그대로 싣는다.</summary>
    public static IReadOnlyList<AssetUse> UsesIn(string yarnText, string file, string? story, StageCommandSpecTable specs)
    {
        ArgumentNullException.ThrowIfNull(yarnText);
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(specs);

        YarnFileRead read = YarnLineReader.ReadFile(yarnText, file, specs);
        List<(LineReadCommand Command, string? LineId)> commands = [];
        HashSet<int> seen = [];

        foreach (LineRead line in read.Lines)
        {
            string? lineId = line.LineId is { Length: > 0 } id
                ? (id.StartsWith(LineIdPrefix, StringComparison.Ordinal) ? id[LineIdPrefix.Length..] : id)
                : null;

            foreach (LineReadCommand command in line.Steps.SelectMany(s => s.Commands).Concat(line.Immediate).Concat(line.Unanchored))
            {
                commands.Add((command, lineId));
                seen.Add(command.Line);
            }
        }

        // 줄에 딸리지 않은 커맨드 — 노드 끝 · 선택지 앞에 선 것. 줄 읽기가 줄의 묶음에 넣지 않은 것을 원문에서 다시 줍는다.
        commands.AddRange(Unattached(yarnText, file, specs, seen).Select(c => (c, (string?)null)));
        commands.Sort((a, b) => a.Command.Line.CompareTo(b.Command.Line));

        SlotCast.Tally tally = new();
        List<AssetUse> uses = [];

        foreach ((LineReadCommand command, string? lineId) in commands)
        {
            if (command.Spec is not null)
            {
                uses.AddRange(UsesOf(command, lineId, file, story, tally));
            }

            tally.Apply(command);
        }

        return uses;
    }

    private static IEnumerable<AssetUse> UsesOf(LineReadCommand command, string? lineId, string file, string? story, SlotCast.Tally tally)
    {
        string? Value(string catalog) => command.Bound.FirstOrDefault(b => b.Spec?.Catalog == catalog) is { Spec: not null } b ? b.Value : null;

        foreach (BoundArg arg in command.Bound)
        {
            if (arg.Spec is not { Kind: ArgKind.Name, Catalog: { Length: > 0 } catalog } || !arg.Written || string.IsNullOrWhiteSpace(arg.Token))
            {
                continue;
            }

            string? character = null;
            string? pose = null;

            if (catalog is FaceCatalog or PoseCatalog)
            {
                // 같은 커맨드에 인물이 있으면(cast · portrait) 그것 — 옷은 그 커맨드의 포즈 칸(적지 않았으면 생략값).
                if (Value(CharacterCatalog) is { Length: > 0 } own)
                {
                    character = own;
                    pose = Value(PoseCatalog);
                }
                else if (command.Bound.FirstOrDefault(b => b.Spec?.Kind == ArgKind.Slot) is { Spec: not null } slot
                         && slot.Value is { Length: > 0 } slotKey
                         && tally.Who(slotKey) is { Background: false } who)
                {
                    character = who.Character;
                    pose = who.Pose;
                }

                if (catalog == PoseCatalog)
                {
                    pose = null;
                }
            }

            yield return new AssetUse(catalog, arg.Token.Trim(), story, file, lineId, command.Name, character, pose);
        }
    }

    // 원문에서 줄 읽기가 놓은 줄(seen) 밖의 커맨드 — at이면 그 안의 커맨드, gap · Yarn의 흐름은 지나간다.
    private static IEnumerable<LineReadCommand> Unattached(string yarnText, string file, StageCommandSpecTable specs, HashSet<int> seen)
    {
        string[] lines = yarnText.Split('\n');
        List<string> ignored = [];

        for (int i = 0; i < lines.Length; i++)
        {
            int lineNumber = i + 1;
            string line = YarnCommandTextExtractor.StripComment(lines[i]).Trim().TrimStart('﻿');

            if (seen.Contains(lineNumber) || !line.StartsWith("<<", StringComparison.Ordinal))
            {
                continue;
            }

            string source = $"{file}:{lineNumber}";

            if (!YarnCommandTextExtractor.TryParseCommand(line, source, out StageCommand command)
                || command.Name == LineBeatSchedule.GapCommandName
                || YarnCommandTextExtractor.IsYarnControl(command.Name))
            {
                continue;
            }

            if (command.Name == LineBeatSchedule.AtCommandName)
            {
                if (!LineBeatSchedule.TryReadAt(command.Args, source, out AtCommand at, out _))
                {
                    continue;
                }

                command = at.Command;
            }

            if (!specs.TryGet(command.Name, out StageCommandSpec spec))
            {
                continue;
            }

            yield return new LineReadCommand
            {
                Name = command.Name,
                Args = command.Args,
                Spec = spec,
                Bound = spec.Bind(command.Args, ignored),
                Line = lineNumber,
            };
        }
    }

    // game/story/ 아래(하위 폴더까지)의 *.yarn — 경로의 차례. 읽지 못한 폴더는 problems에 적고 넘어간다.
    private static List<string> ScriptsUnder(string storyRoot, string project, List<AssetUseProblem> problems)
    {
        if (!Directory.Exists(storyRoot))
        {
            return [];
        }

        try
        {
            return Directory.EnumerateFiles(storyRoot, "*.yarn", SearchOption.AllDirectories)
                .Where(f => f.EndsWith(".yarn", StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => Path.GetRelativePath(storyRoot, f).Replace('\\', '/'), StringComparer.Ordinal)
                .ToList();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            problems.Add(new AssetUseProblem(Path.GetRelativePath(project, storyRoot).Replace('\\', '/'), exception.Message));
            return [];
        }
    }

    private static string? StoryOf(string storyRoot, string file)
    {
        string[] parts = Path.GetRelativePath(storyRoot, file).Split(
            [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);

        return parts.Length > 1 ? parts[0] : null;
    }
}
