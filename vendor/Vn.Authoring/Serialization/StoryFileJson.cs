using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Vn.Authoring.Model;
using Vn.Authoring.Strings;

namespace Vn.Authoring.Serialization;

/// <summary>StoryFile 하나와 그 파일이 소유하는 노드를 결정적으로 직렬화한다.</summary>
public static class StoryFileJson
{
    // 실제로 쓴 기능에 맞춘 최소 버전. 구판에서 모르는 데이터를 버리고 덮어쓰지 않게 한다.
    public const int CurrentFormatVersion = 7;
    private const int SceneItemVersion = 6;
    private const int PinVersion = 5;
    private const int ItemVersion = 4;
    private const int NarrativeVersion = 3;

    private static int VersionFor(StoryFile file)
    {
        if (file.BoardItems.Any(i => i.AccentColor.HasValue) || file.NotePins.Any(p => p.AccentColor.HasValue))
            return CurrentFormatVersion;
        if (file.BoardItems.Any(i => i.SceneId is not null) || file.NotePins.Any(p => p.Target.MemoId is not null))
            return SceneItemVersion;
        return file.NotePins.Count > 0 ? PinVersion : file.BoardItems.Count > 0 ? ItemVersion : NarrativeVersion;
    }

    private static readonly JsonSerializerOptions ItemOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) }
    };

    public const string FileExtension = ".vnstory.json";

    public static string Write(StoryFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        ValidateNodeIds(file);
        return JsonSupport.ToDeterministicText(WriteObject(file));
    }

    public static StoryFile Read(string json)
    {
        JsonObject root = JsonSupport.ParseObject(json, "StoryFile");
        int version = JsonSupport.RequiredInt(root["formatVersion"], "formatVersion");

        var file = ReadObject(root);
        if (version != VersionFor(file))
        {
            throw new InvalidDataException(
                string.Format(Msg.File_StoryFileFormatVersionIsnT, version, CurrentFormatVersion));
        }

        return file;
    }

    internal static JsonObject WriteObject(StoryFile file)
    {
        var nodes = new JsonArray();
        foreach (StoryNode node in file.Nodes)
        {
            nodes.Add(StoryNodeJson.Write(node));
        }

        BoardItem.Validate(file, file.BoardItems);
        NotePin.Validate(file, file.NotePins);
        var root = new JsonObject
        {
            ["formatVersion"] = VersionFor(file),
            ["fileId"] = file.Id,
            ["name"] = file.Name,
            ["nodes"] = nodes
        };
        if (file.BoardItems.Count > 0)
        {
            root["boardItems"] = JsonSerializer.SerializeToNode(file.BoardItems, ItemOptions);
        }

        if (file.NotePins.Count > 0)
        {
            root["notePins"] = JsonSerializer.SerializeToNode(file.NotePins, ItemOptions);
        }

        return root;
    }

    internal static StoryFile ReadObject(JsonObject root)
    {
        if (root["nodes"] is not JsonArray nodes)
        {
            throw new InvalidDataException(Msg.File_StoryFileHasNoNodesArray);
        }

        string id = JsonSupport.RequiredText(root["fileId"], Msg.File_FileIdOfStoryFile);
        string name = JsonSupport.RequiredText(root["name"], string.Format(Msg.File_NameOfStoryFile, id));
        var file = new StoryFile(id, name);
        HashSet<string> nodeIds = new(StringComparer.Ordinal);

        foreach (JsonObject nodeJson in JsonSupport.Objects(nodes, string.Format(Msg.File_NodesOfStoryFile, id)))
        {
            StoryNode node = StoryNodeJson.Read(nodeJson);

            if (!nodeIds.Add(node.Id))
            {
                throw new InvalidDataException(string.Format(Msg.File_NodeIdIsDuplicatedWithin, id, node.Id));
            }

            file.Nodes.Add(node);
        }

        ReadItems("boardItems", file.BoardItems, Msg.File_InvalidBoardItem);
        ReadItems("notePins", file.NotePins, Msg.File_InvalidNotePin);
        BoardItem.Validate(file, file.BoardItems);
        NotePin.Validate(file, file.NotePins);
        return file;

        void ReadItems<T>(string key, List<T> destination, string errorMessage)
        {
            if (!root.TryGetPropertyValue(key, out JsonNode? items))
            {
                return;
            }

            try
            {
                if (items is not JsonArray { Count: > 0 })
                {
                    throw new InvalidDataException(string.Format(errorMessage, name));
                }

                destination.AddRange(items.Deserialize<List<T>>(ItemOptions)!);
            }
            catch (JsonException error)
            {
                throw new InvalidDataException(string.Format(errorMessage, name), error);
            }
        }
    }

    private static void ValidateNodeIds(StoryFile file)
    {
        HashSet<string> nodeIds = new(StringComparer.Ordinal);
        foreach (StoryNode node in file.Nodes)
        {
            if (!nodeIds.Add(node.Id))
            {
                throw new InvalidDataException(
                    string.Format(Msg.File_NodeIdIsDuplicatedWithin, file.Id, node.Id));
            }
        }
    }
}
