using System.Text.Json.Nodes;
using Ked.Presentation.Core;
using St.Authoring.Composing;
using Vn.Authoring.Composing;

namespace Km.Ui.Domain;

/// <summary>
/// 폰 쪽의 바깥 구현. PC에서는 <c>st</c>를 프로세스로 켜서 합치지만(Vn.Authoring의 StOutside),
/// 폰에서는 같은 앱 안의 St.Authoring을 바로 부른다 (PLAN §4.3). <c>st compose</c>가 표준 출력에 쓰는
/// JSON 가운데 StComposer가 읽는 것(files · errors)만 같은 꼴로 돌려준다.
/// </summary>
public sealed class InProcessStOutside : IStOutside
{
    public string? FindSt(out string why)
    {
        why = string.Empty;
        return "st (앱 안)";
    }

    public StRun Run(string executable, IReadOnlyList<string> arguments, TimeSpan limit)
    {
        if (arguments is not ["compose", var staging, ..]) return new StRun(2, string.Empty, "쓰는 법: compose");
        try
        {
            var folder = Path.GetFullPath(staging);
            if (!Directory.Exists(folder)) throw new DirectoryNotFoundException($"연출 층 폴더가 없다 — {folder}");
            var settings = ComposeSettings.Load(folder) ?? throw new InvalidDataException($"{ComposeSettings.FileName}이 없다");
            var outcome = ComposeFolder.Run(folder, settings, force: false, dryRun: false, StageCommandSpecTable.Default);

            var files = new JsonArray();
            foreach (var f in outcome.Files)
            {
                files.Add(new JsonObject
                {
                    ["layer"] = f.Layer,
                    ["name"] = f.Name,
                    ["change"] = f.Change switch { FileChange.Written => "written", FileChange.Removed => "removed", _ => "held" },
                    ["reason"] = f.Reason,
                });
            }
            var errors = new JsonArray();
            foreach (var error in outcome.Result.Errors) errors.Add(error);
            var json = new JsonObject { ["files"] = files, ["errors"] = errors }.ToJsonString();
            return new StRun(outcome.Result.Ok && !outcome.Held ? 0 : 1, json, string.Empty);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return new StRun(1, string.Empty, $"거절: {e.Message}");
        }
    }
}
