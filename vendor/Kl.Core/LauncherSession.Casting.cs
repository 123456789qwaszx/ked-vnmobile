using System.Text;

namespace Kl.Core;

public sealed partial class LauncherSession
{
    private static bool CastingError(Exception error) => ContentError(error) ||
        error is InvalidOperationException or System.ComponentModel.Win32Exception or KeyNotFoundException;

    private string? Composer()
    {
        if (_tools.Programs?.TryGetValue("st", out var program) == true &&
            ToolCard.Pick(_installed.List(program.Tool), _state.Picked(program.Tool)) is { } picked)
        {
            string command = Path.Combine(picked.Directory, program.File);
            if (File.Exists(command)) return command;
        }
        return _locations?.Read("st");
    }

    public (CastingPlan? Plan, string? Problem) LoadCasting(string project, string story)
    {
        try
        {
            EnsureProject(project);
            var source = CastingSource.Read(project, story);
            var fields = source.Fields();
            List<CastingOption> options = [];
            List<string> warnings = [];
            ProjectSource[] sources = [];
            Dictionary<string, Listing> offers = [];
            string? sourceProblem = null;
            try { sources = ReadSources(project, out _); }
            catch (Exception ex) when (ContentError(ex)) { sourceProblem = "출처를 확인하지 못했습니다 · " + ex.Message; }
            var local = ProjectContents(project);
            warnings.AddRange(local.Problems);
            foreach (var unit in local.Items.Where(Useful))
            {
                try
                {
                    foreach (string path in unit.SourceFiles(project).Order(StringComparer.Ordinal))
                    {
                        if (path.EndsWith("/character.json", StringComparison.Ordinal)) continue;
                        ContentUnit.Resolve(project, path);
                        if (CastingSource.Option(path, null) is { } option) options.Add(option);
                        else warnings.Add($"명령에 쓸 수 없는 파일 이름 · {path}");
                    }
                }
                catch (Exception e) when (CastingError(e)) { warnings.Add(e.Message); }
            }

            Dictionary<string, Dictionary<string, string>> contents = new();
            Dictionary<string, string> hashes = new();
            var library = LibraryContents(contents);
            warnings.AddRange(library.Problems);
            foreach (var item in library.Items.Where(item => Useful(item.Unit)))
            {
                try
                {
                    var files = contents[item.Id];
                    var receipt = Receipt(item.Id);
                    if (File.Exists(receipt)) offers[item.Id] = ReadCredit(receipt, item.Id);
                    Destination(project, item.Unit, out bool exists);
                    if (exists && CastingLibrary.Matches(project, files, hashes)) continue;
                    var unit = exists ? CastingLibrary.Alternate(item) : item.Unit;
                    if (exists && ContentConflict(project, unit).Problem != null)
                    {
                        var copies = files.ToDictionary(p => unit.Target + p.Key[item.Unit.Target.Length..], p => p.Value);
                        if (!CastingLibrary.Matches(project, copies, hashes))
                            warnings.Add($"별도 복사 위치에 다른 파일이 있습니다 · {unit.Target}");
                        continue;
                    }
                    foreach (string original in files.Keys)
                    {
                        if (original.EndsWith("/character.json", StringComparison.Ordinal)) continue;
                        string path = unit.Target + original[item.Unit.Target.Length..];
                        if (CastingSource.Option(path, item) is { } option) options.Add(option with { SeparateCopy = exists });
                        else warnings.Add($"보관함 · 명령에 쓸 수 없는 이름입니다. 공백·특수문자를 확인하세요 · {original}");
                    }
                }
                catch (Exception e) when (CastingError(e)) { warnings.Add(e.Message); }
            }
            var restored = source.Saved.Restore(fields, warnings, out bool review);
            foreach (var path in restored.Values)
            {
                if (!options.Any(o => o.Path == path && o.Package == null)) warnings.Add($"다시 선택할 에셋 · {path}");
            }
            string dialogue = ContentUnit.Resolve(source.Folder, "exported/yarn");
            bool exported = Directory.Exists(dialogue) && Directory.EnumerateFiles(dialogue, "*.yarn").Any();
            string? problem = source.Pages.Compare(dialogue);
            if (problem == null && exported && !fields.Where(f => f.Kind == CastingKind.Background)
                .Select(f => f.Key["background/".Length..]).ToHashSet().SetEquals(Directory.EnumerateFiles(dialogue, "*.yarn").Select(f => Path.GetFileName(f)!)))
                problem = "원고와 내보낸 장면이 다릅니다. 시나리오 편집에서 다시 저장하세요.";
            if (problem == null && exported && !HasProgression(source))
                problem = "재생 데이터가 없습니다. 시나리오 편집에서 다시 저장하세요.";
            if (problem != null) warnings.Add(problem);
            return (new(project, story, source.Revision, fields, options, restored, warnings, exported, Composer() != null,
                source.Saved.Outputs.Count > 0, review, source.Saved.Status(source, restored), problem)
            { Sources = sources, SourceProblem = sourceProblem, Offers = offers, Previous = review ? null : source.Saved.Previous(fields, options, warnings) }, null);
        }
        catch (Exception e) when (CastingError(e)) { return (null, e.Message); }

        static bool Useful(ContentUnit unit) => unit.IsPortrait || unit.Target.StartsWith("assets/audio/", StringComparison.Ordinal)
            || unit.Target.StartsWith("assets/backgrounds/", StringComparison.Ordinal);
    }

    public CastingResult SaveCasting(CastingPlan plan, IReadOnlyDictionary<string, CastingOption> selections, bool compose, bool confirmReview = false)
        => WriteCasting(plan, selections, compose ? Composer() is { } exe ? path => CastingDraft.Compose(exe, path)
            : _ => throw new InvalidDataException("도구 관리에서 Story Tools를 설치하세요.") : null, confirmReview);

    internal CastingResult WriteCasting(CastingPlan plan, IReadOnlyDictionary<string, CastingOption> selections, Action<string>? compose, bool confirmReview = false)
    {
        try
        {
            var source = CastingSource.Read(plan.Project, plan.Story);
            if (source.Revision != plan.Revision)
                throw new InvalidDataException("원고 또는 배정표가 바뀌었습니다. 다시 열어 주세요.");
            if (source.Pages.Problem != null) throw new InvalidDataException(source.Pages.Problem);
            var current = source.Fields();
            var restored = source.Saved.Restore(current, [], out bool review);
            if (review && !confirmReview) throw new InvalidDataException("연결하지 못한 이전 배정을 확인하세요.");
            var fields = current.ToDictionary(f => f.Key);
            var bindings = new Dictionary<string, string>();
            var packages = new Dictionary<string, LibraryItem>(StringComparer.OrdinalIgnoreCase);
            foreach (var (key, option) in selections)
            {
                ContentUnit.CheckPath(option.Path);
                if (!fields.TryGetValue(key, out var field) || !plan.Options.Contains(option) ||
                    CastingSource.Option(option.Path, option.Package)?.Kind != field.Kind)
                    throw new InvalidDataException($"배정할 수 없는 항목입니다. {key}");
                if (option.Package is { } package)
                {
                    string target = option.ImportTarget!;
                    if (!packages.TryAdd(target, package) && packages[target] != package)
                        throw new InvalidDataException($"같은 에셋의 다른 버전을 함께 꺼낼 수 없습니다. {package.Unit.Name}");
                }
                else if (!File.Exists(ContentUnit.Resolve(plan.Project, option.Path)))
                    throw new InvalidDataException($"에셋이 사라졌습니다. {option.Path}");
                bindings.Add(key, option.Path);
            }

            using var batch = new CastingBatch(plan.Project);
            foreach (var (relative, package) in packages)
            {
                var receipt = Receipt(package.Id);
                if ((File.Exists(receipt) ? ReadCredit(receipt, package.Id) : null) != plan.Offers.GetValueOrDefault(package.Id))
                    throw new InvalidDataException("에셋의 이용 조건이 바뀌었습니다. 배정 창을 다시 열어 주세요.");
                string target = Destination(plan.Project, new ContentUnit(relative), out bool exists);
                if (exists) throw new InvalidDataException(ExistingContent);
                ContentUnit.RejectLink(_paths.LibraryDirectory);
                using var input = File.OpenRead(ContentUnit.Resolve(_paths.LibraryDirectory, package.FileName));
                string staged = Path.Combine(batch.Root, relative);
                ContentPackage.Read(input, verify: true, staged, package);
                batch.Add(staged, target);
            }
            foreach (var option in selections.Values.Distinct())
                CastingMedia.Check(option.Package == null ? plan.Project : batch.Root, option);

            TrackImports(plan.Project, batch, packages);
            var outputs = new Dictionary<string, string>(source.Saved.Outputs);
            int scenes = compose == null ? 0 : PrepareDraft(source, batch, bindings, outputs, compose);
            string settings = Path.Combine(batch.Root, "casting.json");
            var ids = current.Where(f => f.Kind == CastingKind.Portrait).ToDictionary(f => f.Key, f => f.Detail);
            var applied = compose == null ? source.Saved.AppliedBindings : bindings;
            // 같은 배정을 다시 합성해도 직전 변경 기록은 남긴다.
            bool changed = restored.Count != bindings.Count || restored.Any(p => bindings.GetValueOrDefault(p.Key) != p.Value);
            var previous = source.Previous == null || review ? null : changed ? restored : plan.Previous?.ToDictionary();
            File.WriteAllBytes(settings, new CastingFile(CastingFile.Version, bindings, outputs, ids, applied, previous).Write());
            batch.Add(settings, source.Settings, source.Previous == null ? null : CastingFile.Hash(source.Previous));
            if (CastingSource.Read(plan.Project, plan.Story).Revision != source.Revision)
                throw new InvalidDataException("작업 중 원고 또는 배정표가 바뀌었습니다.");
            batch.Commit();
            return new(null, packages.Count, scenes);
        }
        catch (Exception e) when (CastingError(e)) { return new(e.Message); }
    }

    private static bool HasProgression(CastingSource source)
    {
        string folder = ContentUnit.Resolve(source.Project, $"game/story/{source.Story}");
        return Directory.Exists(folder) && Directory.EnumerateFiles(folder, "*.progression.json").Any();
    }

    private static int PrepareDraft(CastingSource source, CastingBatch batch, Dictionary<string, string> bindings,
        Dictionary<string, string> outputs, Action<string> compose)
    {
        string dialogue = ContentUnit.Resolve(source.Folder, "exported/yarn");
        string staging = ContentUnit.Resolve(source.Folder, "staging");
        string game = ContentUnit.Resolve(source.Project, $"game/story/{source.Story}");
        if (!Directory.Exists(dialogue) || !HasProgression(source))
            throw new InvalidDataException("먼저 Story Director에서 저장해 대사와 재생 데이터를 내보내세요.");
        if (File.Exists(Path.Combine(staging, "compose.json")))
            throw new InvalidDataException("별도 합성 경로를 쓰는 작품입니다. 배정만 저장하고 연출은 Story Tools에서 편집하세요.");

        string[] names = Directory.EnumerateFiles(dialogue, "*.yarn").Select(f => Path.GetFileName(f)).ToArray();
        var expected = source.Fields().Where(f => f.Kind == CastingKind.Background).Select(f => f.Key["background/".Length..]).ToHashSet();
        if (names.Length == 0 || !expected.SetEquals(names))
            throw new InvalidDataException("원고와 내보낸 장면이 다릅니다. Story Director에서 다시 저장하세요.");
        foreach (string folder in new[] { staging, game })
            if (Directory.Exists(folder) && Directory.EnumerateFiles(folder, "*.yarn").Any(f => !expected.Contains(Path.GetFileName(f))))
                throw new InvalidDataException("기존 연출에 별도 장면이나 보관본이 있습니다. 배정만 저장하세요.");

        // 복제한 대사와 초안만으로 합성한다. 실제 작품에는 성공한 결과만 반영한다.
        File.WriteAllText(Path.Combine(batch.Root, KedProject.FileName), """{"format":"ked-project/1"}""");
        string tempStory = Path.Combine(batch.Root, "stories", source.Story);
        string tempStage = Directory.CreateDirectory(Path.Combine(tempStory, "staging")).FullName;
        string tempGame = Path.Combine(batch.Root, "game/story", source.Story);
        string tempDialogue = Directory.CreateDirectory(Path.Combine(tempStory, "exported/yarn")).FullName;
        Dictionary<string, string> hashes = new();
        foreach (string name in names)
        {
            string input = ContentUnit.Resolve(dialogue, name);
            byte[] bytes = File.ReadAllBytes(input);
            hashes.Add(name, CastingFile.Hash(bytes));
            File.WriteAllBytes(Path.Combine(tempDialogue, name), bytes);
            string draft = CastingDraft.Render(name, File.ReadAllText(Path.Combine(tempDialogue, name)), bindings);
            File.WriteAllText(Path.Combine(tempStage, name), draft, new UTF8Encoding(false));
        }
        if (source.Pages.Compare(tempDialogue) is { } stale) throw new InvalidDataException(stale);
        // Director 저장으로 게임 대사와 합성 기록만 갱신될 수 있다.
        // 이전 연출이 온전하고 새 대사로 재현되는 출력만 인계받는다.
        VerifyRefresh(source, batch.Root, tempDialogue, staging, game, names, outputs, compose);
        compose(tempStage);
        foreach (string name in names)
        {
            if (CastingBatch.Fingerprint(ContentUnit.Resolve(dialogue, name)) != hashes[name])
                throw new InvalidDataException($"합성 중 대사가 변경되었습니다. {name}");
            Queue("staging/", tempStage, staging, name, hashes[name]);
            Queue("game/", tempGame, game, name, hashes[name]);
        }
        const string record = ".composed.json";
        // 기존 합성 기록은 대사본만 합친 경우에 한해 인계받는다.
        Queue("staging/", tempStage, staging, record, null, isRecord: true);
        return names.Length;

        void Queue(string prefix, string from, string to, string name, string? plain, bool isRecord = false)
        {
            string key = prefix + name;
            string origin = Path.Combine(from, name);
            string target = Path.Combine(to, name);
            string? oldHash = CastingBatch.Fingerprint(target);
            string newHash = CastingBatch.Fingerprint(origin) ?? throw new InvalidDataException($"합성 결과가 없습니다. {name}");
            bool managed = outputs.TryGetValue(key, out string? known);
            bool compatible = managed ? oldHash == known : isRecord
                ? names.All(n => CastingBatch.Fingerprint(Path.Combine(game, n)) == hashes[n])
                : oldHash == plain;
            if (oldHash != null && oldHash != newHash && !compatible)
                throw new InvalidDataException($"직접 편집한 파일을 보호했습니다. {key} · 배정만 저장할 수 있습니다.");
            outputs[key] = newHash;
            if (newHash != oldHash) batch.Add(origin, target, oldHash);
        }
    }

    private static void VerifyRefresh(CastingSource source, string root, string dialogue, string staging, string game,
        string[] names, Dictionary<string, string> outputs, Action<string> compose)
    {
        const string record = ".composed.json";
        if (outputs.Count == 0 ||
            names.All(n => CastingBatch.Fingerprint(Path.Combine(game, n)) == outputs.GetValueOrDefault("game/" + n))
            && CastingBatch.Fingerprint(Path.Combine(staging, record)) == outputs.GetValueOrDefault("staging/" + record))
            return;

        string check = Directory.CreateDirectory(Path.Combine(root, ".refresh")).FullName;
        File.WriteAllText(Path.Combine(check, KedProject.FileName), """{"format":"ked-project/1"}""");
        string story = Path.Combine(check, "stories", source.Story);
        string stage = Directory.CreateDirectory(Path.Combine(story, "staging")).FullName;
        string copy = Directory.CreateDirectory(Path.Combine(story, "exported/yarn")).FullName;
        foreach (string name in names)
        {
            string original = ContentUnit.Resolve(staging, name);
            if (!File.Exists(original)) return;
            byte[] bytes = File.ReadAllBytes(original);
            if (CastingFile.Hash(bytes) != outputs.GetValueOrDefault("staging/" + name)) return;
            File.WriteAllBytes(Path.Combine(stage, name), bytes);
            File.Copy(Path.Combine(dialogue, name), Path.Combine(copy, name));
        }
        compose(stage);
        Dictionary<string, string> verified = new();
        foreach (string name in names)
        {
            string? hash = CastingBatch.Fingerprint(Path.Combine(check, "game/story", source.Story, name));
            if (hash == null || hash != CastingBatch.Fingerprint(Path.Combine(game, name))) return;
            verified.Add("game/" + name, hash);
        }
        string? current = CastingBatch.Fingerprint(Path.Combine(stage, record));
        if (current == null || current != CastingBatch.Fingerprint(Path.Combine(staging, record))) return;
        outputs["staging/" + record] = current;
        foreach (var pair in verified) outputs[pair.Key] = pair.Value;
    }
}
