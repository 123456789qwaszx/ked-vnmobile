namespace St.Authoring.Reading;

/// <summary>
/// 프로젝트의 그림 · 소리 이름(플레이어 계획 P4 G6 · P5 S4 — 런타임 docs/PLAN_player.md §5.2). 플레이어가 읽는 <c>&lt;프로젝트&gt;/assets/</c>를 훑어,
/// 이름을 고르는 칸의 후보(<see cref="ValueCandidates"/>)에 더한다. 후보 목록이 이미 있던 칸만이다 — 배경 · 컷인 판 · 팝업의 그림, 캐스팅의 인물,
/// 배경 음악 · 효과음 · 목소리, 이모지(N1 — <c>game/emojis.json</c>의 이름). 손으로 적는 칸에 목록을 새로 짓지는 않는다.
/// 이름이 가리키는 그림 · 소리(도감 — N1)는 <see cref="ProjectBook"/>이 안다 — 훑기는 거기 하나다.
///
///   키는 플레이어의 것과 같다 — 그림은 종류 폴더 아래의 경로(확장자 없음 · 하위 폴더도 키의 일부 · 구분자 <c>/</c>), 인물은 <c>portraits/</c> 바로 아래의 폴더 이름,
///   소리는 <c>assets/</c>에서 본 경로(<c>audio/&lt;이름&gt;</c> — WAV만 · 확장자 없음).
///   프로젝트 밖의 대본이거나 폴더가 없으면 비어 있다. 읽지 못한 폴더는 건너뛴다 — 후보일 뿐이다.
/// </summary>
public static class ProjectPictures
{
    /// <summary>사람이 넣는 그림이 든 곳 — 프로젝트의 뿌리 아래.</summary>
    public const string AssetsFolderName = "assets";

    /// <summary>초상이 든 곳 — 그 아래의 폴더 하나가 인물 하나다.</summary>
    public const string PortraitsFolderName = "portraits";

    /// <summary>그림의 확장자 — 플레이어는 PNG만 읽는다.</summary>
    public const string PictureExtension = ".png";

    /// <summary>소리가 든 곳 — <c>assets/</c> 바로 아래. 소리의 키는 이 이름으로 시작한다(<c>audio/&lt;이름&gt;</c>).</summary>
    public const string AudioFolderName = "audio";

    /// <summary>소리의 확장자 — 플레이어는 WAV만 읽는다(플레이어 0.3).</summary>
    public const string SoundExtension = ".wav";

    /// <summary>그 대본이 든 프로젝트의 이름 — 목록(catalog)마다, 이름 차례. 프로젝트 밖이면 빈 표. 훑는 것은 도감(<see cref="ProjectBook"/>)이다.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> NamesFor(string scriptPath)
    {
        ArgumentNullException.ThrowIfNull(scriptPath);
        return ProjectBook.For(scriptPath).Names();
    }
}
