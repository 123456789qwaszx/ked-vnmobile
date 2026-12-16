using Kl.Core;

namespace Km.Ui.Work;

/// <summary>
/// 폰에 세운 런처의 도메인 하나. 보관함 · 배정 · 새 작품 만들기가 같이 쓴다.
/// 런처의 폴더(보관함 · 상태)는 앱의 저장 자리 아래 <c>launcher/</c>다. 도구를 받고 켜는 일은 폰에서 하지 않는다 —
/// 그 바깥(릴리스 · 프로세스)에는 "하지 않는다"고 답하는 것을 끼운다.
/// </summary>
public static class PhoneLauncher
{
    static (string Root, LauncherSession Session)? _kept;

    public static string Root => Path.Combine(AppInfo.DataDir, "launcher");
    public static LauncherPaths Paths => new(Root);

    public static LauncherSession Session
    {
        get
        {
            // 저장 자리가 바뀌면(시험) 새로 세운다.
            if (_kept is { } kept && kept.Root == Root) return kept.Session;
            Directory.CreateDirectory(Root);
            var session = new LauncherSession(Paths, new ToolsFile("ked", []), new NoReleases(), new NoProcesses(), new ToolVersion(0, 0, 0));
            _kept = (Root, session);
            return session;
        }
    }

    sealed class NoReleases : IReleaseSource
    {
        public Task<ListingResult> ListAsync(string tool, string? etag, CancellationToken cancellation) =>
            Task.FromResult(new ListingResult(ListingStatus.Offline, [], Detail: "폰에서는 도구를 받지 않는다"));
        public Task<string> ReadTextAsync(string location, CancellationToken cancellation) => throw new ReleaseSourceException("폰에서는 도구를 받지 않는다");
        public Task DownloadAsync(string location, string destinationPath, IProgress<DownloadProgress>? progress, CancellationToken cancellation) =>
            throw new ReleaseSourceException("폰에서는 도구를 받지 않는다");
    }

    sealed class NoProcesses : IProcessStarter
    {
        public StartResult Start(string fileName, string workingDirectory, IReadOnlyList<string> arguments) => new(null, "폰에서는 다른 프로그램을 켜지 않는다");
        public string? Open(string url) => "폰에서는 여기서 주소를 열지 않는다";
    }
}
