namespace Kl.Core;

/// <summary>
/// 런처의 한 번 — 화면이 부르는 것은 이것 하나다. 아는 툴 · 깔린 판 · 받을 판 · 고른 판을 쥐고,
/// 새로 고침 · 받기 · 고르기 · 지우기 · 실행을 한다. 어느 것도 던지지 않고 결과로 답한다.
/// </summary>
public sealed partial class LauncherSession
{
    public const string SelfTool = "ked-launcher";

    /// <summary>플레이어의 묶음에 든 견본 프로젝트 — 깐 판의 폴더 바로 아래(런타임 docs/PLAN_player.md §5.4).</summary>
    public const string SampleFolderName = "sample-project";

    /// <summary>플레이어의 자리 파일 — 런처로 깔지 않은 플레이어(소스에서 지은 것)를 「재생」이 찾는 곳(docs/SPEC.md §6.1).</summary>
    public const string PlayerLocationName = "player";

    private readonly LauncherPaths _paths;
    private readonly ToolsFile _tools;
    private readonly ReleaseCatalog _catalog;
    private readonly InstalledTools _installed;
    private readonly ToolInstaller _installer;
    private readonly ToolRunner _runner;
    private readonly PlayerLink _player;
    private readonly IProcessStarter _starter;
    private readonly LauncherState _state;
    private readonly ProgramLocations? _locations;
    private readonly Dictionary<string, string> _locationProblems = new(StringComparer.Ordinal);
    private readonly ToolVersion _launcherVersion;
    private readonly Dictionary<string, ToolReleases> _releases = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();
    private readonly Func<DateTimeOffset> _clock;
    private ToolReleases _self;

    public LauncherSession(
        LauncherPaths paths,
        ToolsFile tools,
        IReleaseSource source,
        IProcessStarter starter,
        ToolVersion launcherVersion,
        Func<DateTimeOffset>? clock = null,
        ProgramLocations? locations = null)
    {
        _paths = paths;
        _tools = tools;
        _starter = starter;
        _locations = locations;
        _launcherVersion = launcherVersion;
        _clock = clock ?? (() => DateTimeOffset.Now);
        _catalog = new ReleaseCatalog(source, paths, clock);
        _installed = new InstalledTools(paths);
        _installer = new ToolInstaller(source, paths);
        _runner = new ToolRunner(starter);
        _player = new PlayerLink(starter);
        _state = LauncherState.Load(paths.StateFile);

        WriteProblem = paths.WriteProblem();

        if (WriteProblem is null)
        {
            _installer.CleanLeftovers();
        }

        foreach (string tool in tools.Tools)
        {
            _releases[tool] = _catalog.Cached(tool);
        }

        _self = _catalog.Cached(SelfTool);

        // 자리 파일이 없거나 죽은 자리를 가리키면 메운다 — 살아 있는 자리는 덮지 않는다(마지막에 켠 것이 이긴다).
        WriteLocations(onlyMissing: true);
    }

    /// <summary>
    /// 런처 폴더(<paramref name="root"/>)의 <c>tools.json</c>을 읽어 연다. 릴리스의 자리는 GitHub —
    /// 환경 변수 <see cref="FolderReleaseSource.EnvironmentVariable"/>가 있으면 그 폴더다.
    /// </summary>
    /// <exception cref="LauncherConfigException"><c>tools.json</c>을 읽지 못했다.</exception>
    public static LauncherSession Open(string root, ToolVersion launcherVersion)
    {
        LauncherPaths paths = new(root);
        ToolsFile tools = ToolsFile.Read(paths.ToolsFile);

        IReleaseSource source = Environment.GetEnvironmentVariable(FolderReleaseSource.EnvironmentVariable) is { Length: > 0 } folder
            ? new FolderReleaseSource(folder)
            : new GitHubReleaseSource(tools.Owner, launcherVersion);

        return new LauncherSession(
            paths, tools, source, new SystemProcessStarter(), launcherVersion,
            locations: new ProgramLocations(ProgramLocations.DefaultDirectory()));
    }

    public ToolVersion LauncherVersion => _launcherVersion;

    /// <summary>처음 쓰는 사람의 안내(<c>tools.json</c>의 <c>guide</c>) — 없으면 <c>null</c>.</summary>
    public string? Guide => _tools.Guide;

    /// <summary>런처 폴더에 쓸 수 없는 까닭 — 있으면 받기가 막힌다.</summary>
    public string? WriteProblem { get; }

    /// <summary>런처 자신의 더 새 판 — 없으면 <c>null</c>.</summary>
    public ToolVersion? NewerLauncher
    {
        get
        {
            lock (_gate)
            {
                return _self.Latest is { } latest && latest.Version > _launcherVersion ? latest.Version : null;
            }
        }
    }

    /// <summary>카드 — <c>tools.json</c>의 차례.</summary>
    public IReadOnlyList<ToolCard> Cards()
    {
        Dictionary<string, IReadOnlyList<InstalledVersion>> installed = _tools.Tools.ToDictionary(tool => tool, _installed.List, StringComparer.Ordinal);

        Dictionary<string, ReleaseManifest> picked = new(StringComparer.Ordinal);

        foreach ((string tool, IReadOnlyList<InstalledVersion> versions) in installed)
        {
            if (ToolCard.Pick(versions, _state.Picked(tool)) is { } version)
            {
                picked[tool] = version.Manifest;
            }
        }

        IReadOnlyDictionary<string, IReadOnlyList<PinMismatch>> mismatches = PinCheck.Run(picked);

        lock (_gate)
        {
            return _tools.Tools
                .Select(tool => ToolCard.Build(
                    tool,
                    installed[tool],
                    _state.Picked(tool),
                    _releases[tool],
                    mismatches.TryGetValue(tool, out IReadOnlyList<PinMismatch>? found) ? found : [],
                    _tools.GuideOf(tool),
                    LocationNotices(tool, installed[tool]),
                    _tools.Roles?.FirstOrDefault(pair => pair.Value == tool).Key))
                .ToList();
        }
    }

    /// <summary>모든 툴(과 런처 자신)의 릴리스를 다시 묻는다. 한 툴이 닿지 않아도 나머지는 간다.</summary>
    public async Task RefreshAsync(CancellationToken cancellation)
    {
        List<string> names = [.. _tools.Tools, SelfTool];
        ToolReleases[] results = await Task.WhenAll(names.Select(name => _catalog.RefreshAsync(name, cancellation))).ConfigureAwait(false);

        // 새로 고침은 화면의 스레드 밖에서 끝난다 — 그동안 화면이 카드를 읽거나 받기를 누를 수 있다.
        lock (_gate)
        {
            for (int i = 0; i < names.Count; i++)
            {
                if (names[i] == SelfTool)
                {
                    _self = results[i];
                }
                else
                {
                    _releases[names[i]] = results[i];
                }
            }
        }
    }

    /// <summary>선택한 업데이트를 모두 적용했을 때 같은 부품을 서로 다른 커밋에서 가져오는 툴을 확인한다.</summary>
    public IReadOnlyList<string> PreviewUpdates(IReadOnlyList<ToolChange> changes)
    {
        Dictionary<string, ReleaseManifest> after = new(StringComparer.Ordinal);
        foreach (string tool in _tools.Tools)
        {
            if (ToolCard.Pick(_installed.List(tool), _state.Picked(tool)) is { } installed)
            {
                after[tool] = installed.Manifest;
            }
        }

        lock (_gate)
        {
            foreach (ToolChange change in changes)
            {
                if (_releases.TryGetValue(change.Tool, out ToolReleases? releases) && releases.Latest is { } latest && latest.Version == change.Version)
                {
                    after[change.Tool] = latest;
                }
            }
        }

        return PinCheck.Run(after)
            .Where(pair => changes.Any(change => change.Tool == pair.Key))
            .SelectMany(pair => pair.Value.Select(mismatch =>
                $"{PinCheck.PartLabel(mismatch.Part)} 버전 차이 · {string.Join(" ↔ ", mismatch.Others.Select(other => other.Name).Append(after[pair.Key].Name).Order(StringComparer.Ordinal))}"))
            .Distinct().ToList();
    }

    public RemoveResult RemoveOldVersion(ToolChange change)
    {
        ToolCard? card = Cards().FirstOrDefault(item => item.Tool == change.Tool);
        if (card is null || card.Picked != change.Picked || !card.CleanupVersions.Contains(change.Version))
        {
            return new RemoveResult(false, "설치 버전이 바뀌어 정리를 건너뛰었습니다.");
        }
        return Remove(change.Tool, change.Version);
    }

    /// <summary>받을 수 있는 최신 판을 깐다 — 끝나면 그 판을 고른다.</summary>
    public async Task<InstallResult> InstallAsync(string tool, IProgress<DownloadProgress>? progress, CancellationToken cancellation, ToolChange? expected = null)
    {
        if (WriteProblem is { } problem)
        {
            return new InstallResult(InstallOutcome.Failed, $"런처 폴더에 쓸 수 없다 — {problem}");
        }

        ToolReleases? releases;

        lock (_gate)
        {
            _releases.TryGetValue(tool, out releases);
        }

        if (releases is not { Entry: { } entry, Latest: { } manifest, ManifestJson: { } json })
        {
            return new InstallResult(InstallOutcome.Failed, "받을 판을 모른다 — 새로 고친 뒤 다시");
        }

        if (expected is not null && (tool != expected.Tool || manifest.Version != expected.Version ||
            ToolCard.Pick(_installed.List(tool), _state.Picked(tool))?.Version != expected.Picked))
        {
            return new InstallResult(InstallOutcome.Failed, "버전이 바뀌었습니다. 다시 확인하세요.");
        }

        InstallResult result = await _installer.InstallAsync(tool, entry, manifest, json, progress, cancellation).ConfigureAwait(false);

        if (result.Ok)
        {
            _state.Pick(tool, manifest.Version);
            WriteLocations(tool);
        }

        return result;
    }

    /// <summary>「실행」이 열 판을 고른다 — 깔린 판만.</summary>
    public void Pick(string tool, ToolVersion version)
    {
        if (_installed.List(tool).Any(i => i.Version == version))
        {
            _state.Pick(tool, version);
            WriteLocations(tool);
        }
    }

    /// <summary>판 하나를 지운다. 고른 판이었으면 남은 것 가운데 가장 높은 판이 골라진다.</summary>
    public RemoveResult Remove(string tool, ToolVersion version)
    {
        RemoveResult result = _installer.Remove(tool, version);

        if (result.Ok && _state.Picked(tool) == version)
        {
            _state.Pick(tool, null);
        }

        if (result.Ok)
        {
            // 지운 판을 가리키던 자리는 남은 판으로 옮긴다. 남은 판이 없으면 그대로 둔다 — 읽는 쪽이 "찾지 못했다"로 본다.
            WriteLocations(tool);
        }

        return result;
    }

    /// <summary>
    /// 고른 판의 실행 파일 자리를 PC에 적는다(docs/SPEC.md §6.1) — <c>tools.json</c>의 <c>programs</c>에 적힌 것만.
    /// 깔거나 판을 고르거나 지울 때는 그 툴의 것을 덮어쓰고, 켤 때는 없는 것 · 죽은 자리만 메운다.
    /// </summary>
    private void WriteLocations(string? tool = null, bool onlyMissing = false)
    {
        if (_locations is null || _tools.Programs is null)
        {
            return;
        }

        foreach ((string name, ProgramFile program) in _tools.Programs)
        {
            if (tool is not null && program.Tool != tool)
            {
                continue;
            }

            if (onlyMissing && _locations.Read(name) is not null)
            {
                continue;
            }

            if (ToolCard.Pick(_installed.List(program.Tool), _state.Picked(program.Tool)) is not { } picked)
            {
                continue;
            }

            string executable = Path.Combine(picked.Directory, program.File);

            if (!File.Exists(executable))
            {
                // 이 판에 그 파일이 없다 — 카드가 알린다(LocationNotices).
                continue;
            }

            if (_locations.Write(name, executable) is { } problem)
            {
                _locationProblems[name] = problem;
            }
            else
            {
                _locationProblems.Remove(name);
            }
        }
    }

    /// <summary>그 툴의 자리에 대해 카드가 알릴 것 — 고른 판에 그 파일이 없다 · 자리를 적지 못했다.</summary>
    private List<string> LocationNotices(string tool, IReadOnlyList<InstalledVersion> installed)
    {
        List<string> notices = [];

        if (_locations is null || _tools.Programs is null || ToolCard.Pick(installed, _state.Picked(tool)) is not { } picked)
        {
            return notices;
        }

        foreach ((string name, ProgramFile program) in _tools.Programs)
        {
            if (program.Tool != tool)
            {
                continue;
            }

            if (!File.Exists(Path.Combine(picked.Directory, program.File)))
            {
                notices.Add($"이 판에는 {program.File} 파일이 없다 — 다른 툴이 찾지 못한다({name}.txt에 자리를 적지 않았다)");
            }
            else if (_locationProblems.TryGetValue(name, out string? problem))
            {
                notices.Add($"{program.File} 파일의 자리를 PC에 적지 못했다 — {problem}");
            }
        }

        return notices;
    }

    public RunResult Run(string tool)
        => ToolCard.Pick(_installed.List(tool), _state.Picked(tool)) is { } picked
            ? _runner.Run(picked)
            : new RunResult(false, "깔린 판이 없다");

    // ── 프로젝트(docs/SPEC.md §8.4 · §8.5) ─────────────────────────────────

    /// <summary>연 프로젝트 폴더 — 마지막에 연 것이 맨 앞이다(지금 보이는 프로젝트).</summary>
    public IReadOnlyList<string> RecentProjects => _state.Projects;

    /// <summary>
    /// 지금 보이는 프로젝트를 폴더에서 다시 읽는다 — 진실은 폴더다(이야기를 더하거나 빼면 다음에 읽을 때 따라온다).
    /// 연 프로젝트가 없으면 <c>null</c>. 폴더가 사라졌거나 읽지 못하면 까닭이 든 결과.
    /// </summary>
    public ProjectRead? Project() => _state.Projects.Count > 0 ? KedProject.Read(_state.Projects[0]) : null;

    /// <summary>
    /// 프로젝트를 연다 — 고른 폴더에서 위로 올라가며 <c>ked-project.json</c>을 찾는다(이야기 폴더를 골라도 그 프로젝트가 열린다).
    /// 읽었으면 맨 앞에 기억한다. 프로젝트가 아니면 기억하지 않고 까닭을 돌려준다.
    /// </summary>
    public ProjectRead OpenProject(string folder)
    {
        if (KedProject.Find(folder) is not { } project)
        {
            return new ProjectRead(null, $"프로젝트가 아니다 — 이 폴더와 그 위에 {KedProject.FileName}이 없다: {folder}");
        }

        ProjectRead read = KedProject.Read(project);

        if (read.Project is not null)
        {
            _state.TouchProject(project, _clock());
        }

        return read;
    }

    /// <summary>
    /// 「다시 찾기…」 — 사라진 프로젝트의 옮긴 자리를 연다. 열었으면 옛 자리는 목록에서 잊는다(폴더는 건드리지 않는다). 못 열면 옛 자리는 그대로다.
    /// </summary>
    public ProjectRead RelocateProject(string missing, string folder)
    {
        bool pinned = _state.IsPinned(missing);
        string? selected = _state.SelectedStory(missing);
        ProjectRead read = OpenProject(folder);

        if (read.Project is { } project && !string.Equals(project.Folder, missing, StringComparison.OrdinalIgnoreCase))
        {
            if (pinned)
            {
                _state.PinProject(project.Folder, true);
            }
            if (selected is not null && _state.SelectedStory(project.Folder) is null && project.Stories.Any(story => story.Name == selected))
            {
                _state.SelectStory(project.Folder, selected);
            }
            _state.ForgetProject(missing);
        }

        return read;
    }

    /// <summary>마지막으로 닫을 때의 창 — 모르면 <c>null</c>(가운데에 기본 크기로 뜬다).</summary>
    public WindowPlacement? Window => _state.Window;

    /// <summary>닫을 때의 창을 기억한다 — 다음에 켜면 그 자리 · 크기로 뜬다.</summary>
    public void RememberWindow(WindowPlacement placement) => _state.RememberWindow(placement);

    /// <summary>지금 — 목록의 "마지막으로 연 때"를 말로 옮길 때 견준다.</summary>
    public DateTimeOffset Now => _clock();

    /// <summary>깔린 툴(플레이어를 넣어)이 하나라도 있는가 — 없으면 빈 목록이 「툴」로 먼저 안내한다.</summary>
    public bool HasInstalledTools => _tools.Tools.Any(tool => _installed.List(tool).Count > 0);

    /// <summary>그 프로젝트를 목록에서 잊는다 — 폴더는 건드리지 않는다.</summary>
    public void ForgetProject(string folder) => _state.ForgetProject(folder);

    public void PinProject(string folder, bool pin) => _state.PinProject(folder, pin);

    /// <summary>
    /// 프로젝트 목록 — 기억하는 프로젝트마다 한 줄, 마지막에 연 차례. 폴더마다 다시 읽는다(진실은 폴더다) — 사라졌거나 못 읽으면 그 까닭이 줄에 든다.
    /// </summary>
    public IReadOnlyList<ProjectRow> ProjectRows()
    {
        List<ProjectRow> rows = [];

        foreach (string folder in _state.Projects)
        {
            string fallback = Path.GetFileName(Path.TrimEndingDirectorySeparator(folder));
            bool sample = IsSample(folder);

            DateTimeOffset? opened = _state.Opened(folder);

            ProjectRead read = Directory.Exists(folder) ? KedProject.Read(folder) : new ProjectRead(null, ProjectRow.MissingProblem);
            ProjectView? project = read.Project;
            string? story = _state.SelectedStory(folder) ?? _state.Played(folder);
            rows.Add(new ProjectRow(folder, project?.Name ?? fallback, read.Problem,
                project is null ? null : MatchPlayer(project), opened, sample, project is null ? null : NewerSample(project))
            {
                IsPinned = _state.IsPinned(folder),
                Story = story,
                StoryMissing = project is not null && story is not null && !project.Stories.Any(item => item.Name == story),
                LastUsed = _state.LastUsed(folder),
            });
        }

        return rows.OrderByDescending(row => row.IsPinned).ToList();
    }

    /// <summary>폴더를 탐색기로 연다 — 열지 못하면 까닭.</summary>
    public string? ShowFolder(string folder)
        => Directory.Exists(folder) ? _starter.Open(folder) : $"폴더가 없다 — {folder}";

    /// <summary>
    /// 지금 프로젝트의 이야기를 플레이어에서 처음부터 튼다(<see cref="PlayerLink"/>). 작품이 지정한 Player가 우선이다. 기본값이면 런처가 고른 판을 쓰고,
    /// 깔지 않았으면 PC의 자리 파일이 가리키는 것이다(소스에서 지은 플레이어를 한 번 켠 PC).
    /// </summary>
    public PlayResult Play(string story, string? folder = null)
    {
        if (_state.Projects.Count == 0)
        {
            return new PlayResult(PlayOutcome.Failed, "연 프로젝트가 없다");
        }

        var project = Project()?.Project;
        if ((folder is not null && folder != _state.Projects[0])
            || project?.Stories.Any(item => item.Name == story && item.HasGame) != true)
        {
            return new PlayResult(PlayOutcome.Failed, $"{story} — 재생 데이터를 찾을 수 없다");
        }

        var choice = SelectionOf(project, true, out var executable);
        if (choice.Problem != null) return new PlayResult(PlayOutcome.Failed, choice.Problem);
        PlayResult result = _player.PlayStory(project.Folder, story, executable ?? PlayerExecutable(), choice.Template != null);

        if (result.Ok)
        {
            _state.SetPlayed(_state.Projects[0], story);
            _state.RecordUse(_state.Projects[0], Now);
        }

        return result;
    }

    public string? PlayerTool => _tools.ToolOf(ToolsFile.PlayerRole);
    public bool HasExternalPlayer => InstalledPlayer is null && _locations?.Read(PlayerLocationName) is not null;

    public bool SupportsStoryCreation(string tool, bool available = false)
    {
        if (!available)
        {
            return ToolCard.Pick(_installed.List(tool), _state.Picked(tool))?.Manifest.CanCreateStory == true;
        }
        lock (_gate)
        {
            return _releases.GetValueOrDefault(tool)?.Latest?.CanCreateStory == true;
        }
    }

    /// <summary>폴더와 원고는 편집기가 만든다. 설치나 입력을 기다리는 동안 바뀐 대상은 열지 않는다.</summary>
    public RunResult CreateStory(string projectFolder, string name, bool existingFolder = false)
    {
        if (Project()?.Project is not { } project || project.Folder != projectFolder)
        {
            return new(false, "작업 중인 프로젝트가 바뀌었습니다.");
        }
        if (KedProject.StoryProblem(project, name, existingFolder) is { } problem)
        {
            return new(false, problem);
        }
        if (_tools.ToolOf(ToolsFile.WriterRole) is not { } writer ||
            ToolCard.Pick(_installed.List(writer), _state.Picked(writer)) is not { Manifest.CanCreateStory: true } picked)
        {
            return new(false, "새 이야기 만들기를 지원하는 Story Director가 필요합니다.");
        }
        string path = Path.Combine(project.Folder, KedProject.StoriesFolderName, name);
        RunResult result = _runner.Run(picked, existingFolder ? "--init-story" : "--create-story", path);
        if (result.Ok)
        {
            _state.RecordUse(project.Folder, Now);
        }
        return result;
    }

    public bool SelectStory(string folder, string name)
    {
        if (Project()?.Project is not { } project || project.Folder != folder || !project.Stories.Any(item => item.Name == name))
        {
            return false;
        }

        _state.SelectStory(folder, name);
        _state.RecordUse(folder, Now);
        return true;
    }

    /// <summary>
    /// 지금 작업대 — 연 프로젝트와 툴 줄(쓰기 · 재료 · 연출 · 몸짓 — <c>tools.json</c>의 <c>roles</c>에 있는 것만)과 「▶ 재생」.
    /// 연 프로젝트가 없거나 읽지 못하면 <c>null</c>.
    /// </summary>
    public WorkbenchView? Workbench()
    {
        if (Project()?.Project is not { } project)
        {
            return null;
        }

        // 옛 기록은 최초 선택에만 쓴다. 사라진 원고를 다른 이야기로 대신 열지 않는다.
        string? selected = _state.SelectedStory(project.Folder);
        ProjectStory? focus = selected is null
            ? WorkbenchView.FocusStory(project, _state.Played(project.Folder))
            : project.Stories.FirstOrDefault(story => story.Name == selected);

        if (selected is null && focus is not null)
        {
            _state.SelectStory(project.Folder, focus.Name);
        }

        Dictionary<string, ToolCard> cards = Cards().ToDictionary(card => card.Tool, StringComparer.Ordinal);
        List<WorkbenchTool> tools = [];

        foreach ((string role, string label) in WorkbenchView.Order)
        {
            if (_tools.ToolOf(role) is not { } tool)
            {
                continue;
            }

            (string? path, string what, string? problem) = WorkbenchView.Target(role, project, focus);
            cards.TryGetValue(tool, out ToolCard? card);
            tools.Add(new WorkbenchTool(role, label, tool, card?.Title ?? tool, card?.Picked, path, what, problem));
        }

        WorkbenchPlay play = focus is null && project.Stories.Count > 0
            ? new WorkbenchPlay(null, false, $"선택한 이야기 ‘{selected}’을 찾을 수 없다")
            : PlayOf(project, focus);
        return new WorkbenchView(project, tools, focus, play);
    }

    private WorkbenchPlay PlayOf(ProjectView project, ProjectStory? focus)
    {
        var choice = SelectedPlayer(project);
        string player = choice.Template?.Label ?? (InstalledPlayer is { } version ? $"플레이어 {version}" : PlayerExecutable() is not null ? "플레이어" : "플레이어가 없다");

        return focus switch
        {
            null => new WorkbenchPlay(null, false, "이야기가 아직 없다"),
            { HasGame: false } => new WorkbenchPlay(focus.Name, false, $"{focus.Name} — 재생 데이터가 없다"),
            _ when choice.Problem != null => new WorkbenchPlay(focus.Name, false, choice.Problem),
            _ => new WorkbenchPlay(focus.Name, true, $"{player} · {focus.Name}"),
        };
    }

    /// <summary>
    /// 툴 줄의 단추 — 지금 작업대의 프로젝트로 그 일의 툴을 연다(<see cref="WorkbenchView.Target"/>). 열지 않는 까닭이 있으면 열지 않고 그것을 돌려준다.
    /// </summary>
    public RunResult OpenTool(string role, string? file = null, WorkbenchView? expected = null)
    {
        if (Workbench() is not { } bench || bench.Tools.FirstOrDefault(tool => tool.Role == role) is not { } button)
        {
            return new RunResult(false, "연 프로젝트가 없다");
        }

        if (expected is not null && (expected.Project.Folder != bench.Project.Folder || expected.Play.Story != bench.Play.Story
            || (file is null && expected.Tools.FirstOrDefault(tool => tool.Role == role)?.Path != button.Path)))
        {
            return new RunResult(false, "열 대상이 바뀌었다 — 새로 고침 후 다시 선택한다");
        }

        RunResult Record(RunResult result)
        {
            if (result.Ok)
            {
                _state.RecordUse(bench.Project.Folder, Now);
            }
            return result;
        }

        if (file is not null)
        {
            return bench.Choices(role).Contains(file)
                ? Record(OpenWith(role, file))
                : new RunResult(false, "선택한 파일을 찾을 수 없다");
        }

        if (button.Problem is { } problem)
        {
            return new RunResult(false, problem);
        }

        if (button.Path is { } path)
        {
            return Record(OpenWith(role, path));
        }

        if (role == ToolsFile.WriterRole)
        {
            return new(false, "새 이야기의 이름을 먼저 정하세요.");
        }

        return ToolCard.Pick(_installed.List(button.Tool), _state.Picked(button.Tool)) is { } picked
            ? Record(role == ToolsFile.RiggerRole
                ? _runner.Run(picked, "--project=" + bench.Project.Folder)
                : _runner.Run(picked))
            : new RunResult(false, "도구 관리에서 해당 도구를 먼저 설치하세요.");
    }

    private string? PlayerExecutable()
    {
        if (_tools.ToolOf(ToolsFile.PlayerRole) is { } tool
            && ToolCard.Pick(_installed.List(tool), _state.Picked(tool)) is { } picked
            && ToolRunner.Executable(picked, out _) is { } executable)
        {
            return executable;
        }

        return _locations?.Read(PlayerLocationName);
    }

    /// <summary>
    /// 그 일을 맡은 툴(<c>tools.json</c>의 <c>roles</c>)을 열 것의 경로와 함께 연다 — 「쓰기」는 이야기의 프로젝트 파일, 「연출」은
    /// 이야기 폴더, 「몸짓」은 저작본. 툴은 받은 것을 연 채 뜬다(인자를 받기 전의 판은 그냥 뜬다).
    /// </summary>
    public RunResult OpenWith(string role, string path)
    {
        if (_tools.ToolOf(role) is not { } tool)
        {
            return new RunResult(false, $"이 런처의 tools.json에 그 일({role})을 맡은 툴이 없다");
        }

        return ToolCard.Pick(_installed.List(tool), _state.Picked(tool)) is { } picked
            ? _runner.Run(picked, path)
            : new RunResult(false, "도구 관리에서 해당 도구를 먼저 설치하세요.");
    }

    /// <summary>그 일을 맡은 툴의 이름 — 깔린 판의 이름, 없으면 저장소 이름. 맡은 툴이 없으면 <c>null</c>.</summary>
    public string? ToolTitle(string role)
    {
        if (_tools.ToolOf(role) is not { } tool)
        {
            return null;
        }

        return ToolCard.Pick(_installed.List(tool), _state.Picked(tool))?.Manifest.Name ?? tool;
    }

    /// <summary>깐 플레이어(고른 판)의 판 — 깔리지 않았으면 <c>null</c>.</summary>
    public ToolVersion? InstalledPlayer
        => _tools.ToolOf(ToolsFile.PlayerRole) is { } tool ? ToolCard.Pick(_installed.List(tool), _state.Picked(tool))?.Version : null;

    /// <summary>
    /// 프로젝트가 맞춘 플레이어의 판(<c>player</c> 칸)과 깐 플레이어를 견준 한 줄 — "맞음"이거나 "새 판이 필요함". 칸이 없으면 <c>null</c>.
    /// </summary>
    public PlayerMatch? MatchPlayer(ProjectView project)
    {
        var choice = SelectedPlayer(project);
        if (choice.Problem != null) return new(false, choice.Problem, "Player 확인 필요") { Label = "Player 확인 필요" };
        if (choice.Template is { } template) return new(true, template.Label, template.Label);
        return project.Player is { } wanted ? PlayerMatch.Of(wanted, InstalledPlayer) : null;
    }

    /// <summary>
    /// 「견본 열기」(docs/SPEC.md §8.5) — 견본은 런처가 정한 한 자리(<c>samples\sample-project</c>)에 둔다. 있으면 그것을 열고,
    /// 없으면 깐 플레이어(고른 판) 곁의 견본을 그 자리에 복사해 연다. 깐 폴더 안의 견본은 손대지 않는 본보기다(판을 갈면 잃는다) —
    /// 고쳐 볼 것은 이 사본이다. 있는 견본은 덮지 않는다 — 새 판의 견본은 <see cref="RenewSample"/>.
    /// </summary>
    public ProjectRead OpenSample()
    {
        if (Directory.Exists(_paths.SampleProject))
        {
            return OpenProject(_paths.SampleProject);
        }

        return BundledSample(out ToolVersion version) is not { } bundled
            ? new ProjectRead(null, "견본을 열려면 도구 관리에서 Player를 먼저 설치하세요.")
            : CopySample(bundled, version);
    }

    /// <summary>
    /// 연 프로젝트가 런처의 견본이고, 깐 플레이어(고른 판)의 견본이 그것을 받은 판보다 새것이면 그 판 — 프로젝트의 머리가 「견본 새로 받기」를 세운다.
    /// 받은 판을 모르면(판을 적은 파일이 없다) 새것으로 본다. 그 밖에는 <c>null</c>.
    /// </summary>
    public ToolVersion? NewerSample(ProjectView project)
    {
        if (!IsSample(project.Folder) || BundledSample(out ToolVersion version) is null)
        {
            return null;
        }

        return SampleOrigin() is { } origin && origin >= version ? null : version;
    }

    /// <summary>그 폴더가 런처의 견본인가.</summary>
    public bool IsSample(string folder)
        => string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)), _paths.SampleProject, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 「견본 새로 받기」 — 지금 견본을 지우지 않고 이름만 바꿔 같은 곳에 남기고(<c>sample-project (옛것 날짜)</c> — 고친 것을 잃지 않는다),
    /// 깐 플레이어의 견본을 그 자리에 새로 받아 연다. 플레이어가 견본을 틀고 있으면 하지 않는다.
    /// </summary>
    public ProjectRead RenewSample()
    {
        if (BundledSample(out ToolVersion version) is not { } bundled)
        {
            return new ProjectRead(null, "견본을 열려면 도구 관리에서 Player를 먼저 설치하세요.");
        }

        if (!Directory.Exists(_paths.SampleProject))
        {
            return CopySample(bundled, version);
        }

        if (PlayerLink.IsRunning(_paths.SampleProject))
        {
            return new ProjectRead(null, "플레이어가 견본을 틀고 있다 — 플레이어를 닫고 다시 누른다");
        }

        string kept = KeptSampleFolder();

        try
        {
            Directory.Move(_paths.SampleProject, kept);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new ProjectRead(null, $"지금 견본을 옮기지 못했다 — 툴이 그 안의 파일을 쥐고 있을 수 있다(툴을 닫고 다시 누른다): {exception.Message}");
        }

        ProjectRead read = CopySample(bundled, version);

        if (read.Project is null)
        {
            // 새로 받지 못했으면 옛 견본을 제자리로 — 받다 만 사본은 런처 폴더 안의 것이라 걷는다.
            try
            {
                if (Directory.Exists(_paths.SampleProject))
                {
                    Directory.Delete(_paths.SampleProject, recursive: true);
                }

                Directory.Move(kept, _paths.SampleProject);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return new ProjectRead(null, $"{read.Problem} — 옛 견본은 {Path.GetFileName(kept)}에 있다: {exception.Message}");
            }

            return read;
        }

        return read with { Kept = kept };
    }

    // 깐 플레이어(고른 판) 곁의 견본 — 없으면 null.
    private string? BundledSample(out ToolVersion version)
    {
        version = default;

        if (_tools.ToolOf(ToolsFile.PlayerRole) is not { } tool
            || ToolCard.Pick(_installed.List(tool), _state.Picked(tool)) is not { } picked)
        {
            return null;
        }

        version = picked.Version;
        string bundled = Path.Combine(picked.Directory, SampleFolderName);
        return Directory.Exists(bundled) ? bundled : null;
    }

    private ProjectRead CopySample(string bundled, ToolVersion version)
    {
        if (KedProject.CopySample(bundled, _paths.SampleProject) is { } problem)
        {
            return new ProjectRead(null, $"견본을 받지 못했다 — {problem}");
        }

        try
        {
            File.WriteAllText(_paths.SampleOriginFile, version + "\n");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // 판을 못 적으면 다음에 "새 견본이 있다"가 한 번 더 뜰 뿐이다 — 견본은 받았다.
        }

        return OpenProject(_paths.SampleProject);
    }

    private ToolVersion? SampleOrigin()
    {
        try
        {
            return File.Exists(_paths.SampleOriginFile) && ToolVersion.TryParse(File.ReadAllText(_paths.SampleOriginFile).Trim(), out ToolVersion origin)
                ? origin
                : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;   // 못 읽으면 모르는 것 — 새 견본이 있는 것으로 본다
        }
    }

    // 옛 견본이 갈 이름 — sample-project (옛것 2026-12-11), 겹치면 뒤에 수를 붙인다.
    private string KeptSampleFolder()
    {
        string stem = $"{SampleFolderName} (옛것 {_clock():yyyy-MM-dd})";
        string candidate = Path.Combine(_paths.SamplesDirectory, stem);

        for (int n = 2; Directory.Exists(candidate) || File.Exists(candidate); n++)
        {
            candidate = Path.Combine(_paths.SamplesDirectory, $"{stem} {n}");
        }

        return candidate;
    }

    /// <summary>빈 프로젝트의 틀을 그 폴더에 세우고 연다 — 깐 플레이어가 있으면 그 판을 <c>player</c> 칸에 적는다.</summary>
    public ProjectRead NewProject(string folder)
    {
        string? player = InstalledPlayer is { } version ? PlayerMatch.Short(version) : null;

        return KedProject.Create(folder, player) is { } problem
            ? new ProjectRead(null, $"프로젝트를 만들지 못했다 — {problem}")
            : OpenProject(folder);
    }

    /// <summary>주소를 브라우저로 연다 — 릴리스 노트 · 설명서 · 런처의 새 판.</summary>
    public string? OpenPage(string url) => _starter.Open(url);

    /// <summary>런처 자신의 릴리스 쪽.</summary>
    public string? SelfPage
    {
        get
        {
            lock (_gate)
            {
                return _self.Entry?.PageUrl is { } url && url.StartsWith("https://", StringComparison.Ordinal) ? url : null;
            }
        }
    }
}
