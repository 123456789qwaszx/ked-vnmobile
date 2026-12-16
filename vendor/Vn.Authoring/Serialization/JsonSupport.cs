using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Vn.Authoring.Chapters;
using Vn.Authoring.Model;
using Vn.Authoring.Script;
using Vn.Authoring.Text;
using Vn.Authoring.Strings;

namespace Vn.Authoring.Serialization;

internal static class JsonSupport
{
    internal static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static JsonObject ParseObject(string json, string kind)
    {
        try
        {
            return JsonNode.Parse(json) as JsonObject
                ?? throw new InvalidDataException(string.Format(Msg.File_RootOfFileIsnT, kind));
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException(string.Format(Msg.File_CanTReadFile, kind, exception.Message), exception);
        }
    }

    // ── 엄격한 읽기 (2026-11-18 · old-shapes O8) ─────────────────────────────────
    // 툴이 늘 쓰는 칸이 빠졌거나 모양이 다르면 받지 않는다 — 대신 값을 채우지도, 모르는 항목을 건너뛰지도 않는다. 기본값이라 쓰지 않는
    // 칸만 없어도 된다(Optional…). ⛔ 그 전에는 빠진 이름 · 자리 · 종류에 대신 값을 넣고 객체 아닌 항목은 건너뛰었다.

    /// <summary>문자열 칸 — 빈 글자도 받는다(툴이 빈 채로 쓰는 칸).</summary>
    internal static string RequiredString(JsonNode? node, string what) =>
        node is JsonValue value && value.GetValueKind() == JsonValueKind.String
            ? (string)value!
            : throw new InvalidDataException(string.Format(Msg.File_IsMissingOrNotString, what, Josa.이가(what)));

    /// <summary>비지 않은 문자열 칸 — Id · 이름 · 열쇠.</summary>
    internal static string RequiredText(JsonNode? node, string what) =>
        RequiredString(node, what) is { } text && !string.IsNullOrWhiteSpace(text)
            ? text
            : throw new InvalidDataException(string.Format(Msg.File_IsEmpty, what, Josa.이가(what)));

    /// <summary>없어도 되는 문자열 칸 — 있으면 문자열이어야 한다.</summary>
    internal static string? OptionalString(JsonNode? node, string what) => node is null ? null : RequiredString(node, what);

    internal static double RequiredNumber(JsonNode? node, string what) =>
        node is JsonValue value && value.GetValueKind() == JsonValueKind.Number && double.IsFinite((double)value)
            ? (double)value
            : throw new InvalidDataException(string.Format(Msg.File_IsMissingOrNotNumber, what, Josa.이가(what)));

    internal static double? OptionalNumber(JsonNode? node, string what) => node is null ? null : RequiredNumber(node, what);

    internal static int RequiredInt(JsonNode? node, string what) =>
        node is JsonValue value && value.GetValueKind() == JsonValueKind.Number && value.TryGetValue(out int number)
            ? number
            : throw new InvalidDataException(string.Format(Msg.File_IsMissingOrNotInteger, what, Josa.이가(what)));

    /// <summary>켤 때만 쓰는 깃발 — 없으면 꺼짐, 있으면 <c>true</c>여야 한다(툴은 <c>false</c>를 쓰지 않는다).</summary>
    internal static bool Flag(JsonNode? node, string what) =>
        node is null
            ? false
            : node is JsonValue value && value.GetValueKind() == JsonValueKind.True
                ? true
                : throw new InvalidDataException(string.Format(Msg.File_IsWrittenAsTrueOnly, what, Josa.은는(what)));

    internal static JsonObject RequiredObject(JsonNode? node, string what) =>
        node as JsonObject ?? throw new InvalidDataException(string.Format(Msg.File_IsMissingOrNotObject, what, Josa.이가(what)));

    /// <summary>객체 배열 — 없으면 빈 것(비면 쓰지 않는 칸), 배열이 아니거나 객체 아닌 항목이 있으면 받지 않는다.</summary>
    internal static IEnumerable<JsonObject> Objects(JsonNode? node, string what)
    {
        if (node is null)
        {
            return [];
        }

        if (node is not JsonArray array)
        {
            throw new InvalidDataException(string.Format(Msg.File_IsnTArray, what, Josa.이가(what)));
        }

        return array.Select(item => item as JsonObject ?? throw new InvalidDataException(string.Format(Msg.File_HasItemThatIsnT, what))).ToList();
    }

    /// <summary>늘 쓰는 객체 배열 — 없으면 받지 않는다.</summary>
    internal static IEnumerable<JsonObject> RequiredObjects(JsonNode? node, string what) =>
        node is null ? throw new InvalidDataException(string.Format(Msg.File_IsMissing, what, Josa.이가(what))) : Objects(node, what);

    public static string ToDeterministicText(JsonObject root)
    {
        return root.ToJsonString(WriteOptions)
            .Replace("\r\n", "\n", StringComparison.Ordinal);
    }

    public static void WriteAtomic(string path, string text)
    {
        string fullPath = Path.GetFullPath(path);
        string? directory = Path.GetDirectoryName(fullPath);

        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string temporary = fullPath + ".tmp";

        try
        {
            File.WriteAllText(temporary, EnsureTrailingLf(text), new UTF8Encoding(false));
            File.Move(temporary, fullPath, overwrite: true);
        }
        catch
        {
            // 교체에 실패한 임시 파일이 다음 저장을 방해하지 않게 정리한다.
            try
            {
                File.Delete(temporary);
            }
            catch
            {
                // 원래 저장 예외를 보존한다.
            }

            throw;
        }
    }

    public static string EnsureTrailingLf(string text)
    {
        string normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n');
        return normalized.EndsWith('\n') ? normalized : normalized + "\n";
    }

    public static void ValidateProject(StoryProject project)
    {
        ArgumentNullException.ThrowIfNull(project);

        HashSet<string> speakerNames = new(StringComparer.Ordinal);

        foreach (Speaker speaker in project.Speakers)
        {
            if (string.IsNullOrWhiteSpace(speaker.Name) || !speakerNames.Add(speaker.Name))
            {
                throw new InvalidDataException(string.Format(Msg.File_SpeakerNameIsEmptyOr, speaker.Name));
            }
        }

        HashSet<string> fileIds = new(StringComparer.Ordinal);
        HashSet<string> nodeIds = new(StringComparer.Ordinal);
        HashSet<string> paths = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> chapterIds = project.Chapters.Select(chapter => chapter.ChapterId).ToHashSet(StringComparer.Ordinal);
        HashSet<string> boardNames = new(StringComparer.Ordinal);

        foreach (StoryFile file in project.Files)
        {
            if (!fileIds.Add(file.Id))
            {
                throw new InvalidDataException(string.Format(Msg.File_StoryFileIdIsDuplicated, file.Id));
            }

            // 판은 챕터의 판이다 — 판은 챕터와 함께 서고 바뀌고 지워진다(2026-11-18 · old-shapes O3). 챕터가 아닌 판은 옛 데이터라 받지 않는다.
            if (!chapterIds.Contains(file.Name) || !boardNames.Add(file.Name))
            {
                throw new InvalidDataException(string.Format(Msg.File_BoardIsnTChapterS, file.Name, Josa.은는(file.Name)));
            }

            string relativePath = ProjectStore.NormalizeRelativeStoryPath(file.RelativePath);

            if (!paths.Add(relativePath))
            {
                throw new InvalidDataException(string.Format(Msg.File_StoryFilePathIsDuplicated, relativePath));
            }

            if (file.NotePins.Count > 0)
            {
                NotePin.Validate(file, file.NotePins, EpisodeNaming.ChapterOfBoard(project, file));
            }

            // 작가용 요소도 프로젝트 전체에서 카드 또는 다른 요소와 같은 ID를 쓰지 않는다.
            foreach (BoardItem item in file.BoardItems)
            {
                if (item is null || !nodeIds.Add(item.Id) ||
                    (item.SceneId is { } scene && !ChapterSceneNotes.IsOwned(EpisodeNaming.ChapterOfBoard(project, file).Episodes, scene)))
                {
                    throw new InvalidDataException(string.Format(Msg.File_InvalidBoardItem, file.Name));
                }
            }

            foreach (StoryNode node in file.Nodes)
            {
                if (!nodeIds.Add(node.Id))
                {
                    throw new InvalidDataException(string.Format(Msg.File_NodeIdIsDuplicatedAcross, node.Id));
                }

                if (node is DialogueNode dialogue)
                {
                    ValidateDialogueNode(project, dialogue);
                }
            }
        }

        ValidateEpisodeCards(project);

        if (project.StartNodeId is not null && project.FindNode(project.StartNodeId) is null)
        {
            throw new InvalidDataException(
                string.Format(Msg.File_CanTFindStartNode, project.StartNodeId));
        }
    }

    /// <summary>
    /// 에피소드와 카드는 한 칸에 서고 함께 지워진다(2026-11-18 · old-shapes O4) — 그래서 에피소드마다 그 챕터의 판에 카드가 <b>하나</b>,
    /// 에피소드 카드는 그 챕터의 에피소드를 표식(<see cref="DialogueNode.MarkedEpisodeId"/>)으로 가리키고 이름도 그 EpisodeId다(O5 — Yarn 노드
    /// 이름은 EpisodeId에서 짓는다), 분기 카드는 표식이 없다. 에피소드는 늘 장면에 속한다(O7 — 장면ID가 비지 않는다).
    /// 그렇지 않은 프로젝트(옛 데이터 · 손으로 고친 파일)는 받지 않는다.
    /// </summary>
    private static void ValidateEpisodeCards(StoryProject project)
    {
        foreach (Chapters.ChapterDocument chapter in project.Chapters)
        {
            if (chapter.Episodes.FirstOrDefault(episode => string.IsNullOrWhiteSpace(episode.SceneId)) is { } sceneless)
            {
                throw new InvalidDataException(string.Format(Msg.File_EpisodeOfChapterHasNo, chapter.ChapterId, sceneless.EpisodeId));
            }

            HashSet<string> episodes = chapter.Episodes.Select(episode => episode.EpisodeId).ToHashSet(StringComparer.Ordinal);
            HashSet<string> marked = new(StringComparer.Ordinal);
            StoryFile? board = project.Files.FirstOrDefault(file => string.Equals(file.Name, chapter.ChapterId, StringComparison.Ordinal));

            foreach (DialogueNode card in board?.Nodes.OfType<DialogueNode>() ?? [])
            {
                bool fits = card.IsBranchCard
                    ? card.MarkedEpisodeId is null
                    : card.MarkedEpisodeId is { } mark && string.Equals(card.Name, mark, StringComparison.Ordinal) &&
                      episodes.Contains(mark) && marked.Add(mark);

                if (!fits)
                {
                    throw new InvalidDataException(
                        string.Format(Msg.File_CardOnBoardDoesnT, chapter.ChapterId, card.Name, Josa.이가(card.Name)));
                }
            }

            if (episodes.FirstOrDefault(episode => !marked.Contains(episode)) is { } lonely)
            {
                throw new InvalidDataException(string.Format(Msg.File_EpisodeOfChapterHasNo2, chapter.ChapterId, lonely));
            }
        }
    }

    private static void ValidateScript(DialogueNode node)
    {
        ScriptDocument script = node.Script;
        HashSet<string> lineIds = new(StringComparer.Ordinal);

        foreach (ScriptLine line in script.Lines)
        {
            if (string.IsNullOrWhiteSpace(line.Id))
            {
                throw new InvalidDataException(string.Format(Msg.File_ScriptOfHasEmptyLineId, node.Id));
            }

            if (!lineIds.Add(line.Id))
            {
                throw new InvalidDataException(string.Format(Msg.File_LineIdIsDuplicatedInScript, node.Id, line.Id));
            }
        }

        HashSet<string> locales = new(StringComparer.Ordinal);

        foreach (ScriptLocale locale in script.Locales)
        {
            if (!locales.Add(locale.Locale))
            {
                throw new InvalidDataException(
                    string.Format(Msg.File_LocaleIsDuplicatedInScript, node.Id, locale.Locale));
            }

            foreach (string lineId in locale.Entries.Keys)
            {
                if (!lineIds.Contains(lineId))
                {
                    throw new InvalidDataException(
                        string.Format(Msg.File_LocaleInScriptOfPoints, node.Id, locale.Locale, lineId));
                }
            }
        }
    }

    /// <summary>
    /// 카드의 대본이 성립하는지, 같은 LineId에 확장이 두 벌 붙지 않았는지 본다. (카드는 제 대본을 든다 — 가리키는 대본이 있는지 보던 검사는
    /// S2에 걷혔다.)
    /// </summary>
    private static void ValidateDialogueNode(
        StoryProject project,
        DialogueNode node)
    {
        ValidateScript(node);

        HashSet<string> lineIds = new(StringComparer.Ordinal);

        foreach (DialogueLineExtension extension in node.LineExtensions)
        {
            if (!lineIds.Add(extension.LineId))
            {
                throw new InvalidDataException(
                    string.Format(Msg.File_LineIdEntryIsDuplicatedIn, node.Id, extension.LineId));
            }
        }

        // 분기는 같은 판의 분기 카드에만 잇는다 — 잇는 길이 모두 그것만 받는다(2026-11-18 · old-shapes O2 · 판은 O8). 다른 것을 가리키면 받지 않는다.
        StoryFile? home = project.FindFileContainingNode(node.Id);

        foreach (string target in node.LineExtensions.SelectMany(extension => extension.DetourTargetNodeIds))
        {
            if (project.FindNode(target) is not DialogueNode { IsBranchCard: true } ||
                !ReferenceEquals(project.FindFileContainingNode(target), home))
            {
                throw new InvalidDataException(
                    string.Format(Msg.File_BranchOfDialogueNodePointsTo, node.Id, target));
            }
        }
    }
}
