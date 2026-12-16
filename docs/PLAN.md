# ked 폰 앱 — 계획

> **저장소에 넣은 뒤 바뀐 것 (2026-12-16).** 아래 본문은 받은 그대로다. 그 뒤에 정해졌거나 확인된 것만 여기 적는다.
>
> - Q3은 정해졌다. 폰 앱 저장소는 `ked-vnmobile`(공개), 서버 저장소는 `ked-vnserver`(비공개)다. 작업 브랜치는 둘 다 `dev`다.
> - Q1(화면)은 `docs/screen-review/`에서 진행한다. 지금까지 정한 것은 [`DECISIONS.md`](DECISIONS.md)에 있다.
> - §8의 셋(한글 입력 · 앱 사이 넘기기 · 도메인의 Android 빌드)의 진행은 [`PREP-PLAN.md`](PREP-PLAN.md)와 [`prep/`](prep/)의 회차 기록에 적는다.
> - 플랫폼 결정의 정본은 런처 저장소의 `docs/PLATFORM.md`다. 여기 [`PLATFORM.md`](PLATFORM.md)는 2026-12-16의 사본이다.

2026-12-17 · 상태: **구조를 정했다. 돌려 봐야 아는 것 셋(§8)을 폰에서 돌려 봤고 깨진 조건은 없다. 화면 검토(Q1)와 진짜 Player로 넘기기가 남았다. 본 제작은 시작하지 않았다.**

플랫폼 쪽 결정(서버 · 계정 · 동기화)은 런처의 [`docs/PLATFORM.md`](https://github.com/123456789qwaszx/ked-launcher/blob/main/docs/PLATFORM.md) 「서버 · 계정 · 기기 사이 동기화」에 있다. 여기에는 폰 앱의 범위와 구조만 둔다.

## 0. 한 문장

**폰과 태블릿에서 원고를 쓰고 · 연출을 붙이고 고치고 · 재료를 관리하고 · 마켓에서 받고 올리고 · 만든 것을 본다. PC와는 서버로 오간다.**

## 1. 왜 런처를 그대로 옮기지 않는가

- 런처의 중심 일은 zip을 받아 exe를 풀고 실행하는 것이다. 폰은 Windows exe를 돌리지 못하고, 앱이 서로의 폴더를 보지 못한다.
- 그래서 폰에서는 「런처와 툴 다섯」이 아니라 **툴이 화면으로 들어간 편집 앱 하나와 Player 앱 하나**가 된다. 런처의 설치와 판 관리는 없고, 프로젝트 목록이 편집 앱의 첫 화면이 된다.
- 통째로 옮기지 않는다. 시스템마다 폰에 필요한지를 따로 정한다(§3).

## 2. 정한 것 (소유자 2026-12-16)

| | 결정 | 까닭 |
|---|---|---|
| M1 | 폰에서 **만든다**. 감상만이 아니다. | |
| M2 | 폰과 태블릿 둘 다 지원한다. | |
| M3 | 범위는 원고 쓰기 · 연출 · 리소스 관리 · 마켓과 보관함 · Player다. | |
| M4 | 연출은 폰에 넣는다. 연출 고치기 화면(줄 목록 · 종류 필터 · 타임라인)과 배역 · 장면 배정, 연출 초안 적용이다. | 처음에는 PC에서만 하기로 했다가 같은 날 바꿨다(§2.1). |
| M5 | 모션은 폰에 없다. Character Rig 전부와 Story Tools의 줄마다 모션 그래프다. | 폰으로 하지 않는다. |
| M6 | 마켓과 보관함의 일 넷을 모두 넣는다. 둘러보고 담기 · 보관함 보기 · 등록하기 · 새 작품 만들기. | 플랫폼의 중심이 공유하고 조합해 작품을 완성하는 경험이다. 고르고 담는 일이라 좁은 화면에 맞는다. |
| M7 | 새 저장소로 한다. | 런처도 따로 세웠다(런처 PLAN D1). |
| M8 | 편집 앱(Avalonia)과 Player 앱(Unity)을 따로 둔다. 폰에서는 연출을 고칠 때 앱을 오가고, 태블릿에서는 화면 분할로 나란히 둔다. | §6에서 길 셋을 견주고 골랐다. |
| M9 | Player는 작품을 편집 앱에서만 받는다. 계정과 동기화는 편집 앱 한 곳에 둔다. | 연출 고치기 때문에 편집 앱에서 Player로 가는 길은 어차피 짓는다. PC에서도 Player는 계정을 모른다. |
| M10 | 도메인은 손으로 사본을 옮긴다. 나중에 패키지로 바꾼다. | 지금 Ked.Presentation.Core를 들이는 방식과 같다. |
| M11 | PC와는 서버로 오간다. | PLATFORM.md S1. |
| M12 | Android 먼저. iOS는 미룬다. | PLATFORM.md S9. |

### 2.1 같은 날 바뀐 것

- **연출의 자리.** 처음에는 폰의 범위를 원고 쓰기 · 리소스 관리 · Player로 잡고, 연출 고치기와 배정 · 연출 초안 적용은 PC에서만 하기로 했다. 그 뒤 모션만 빼고 연출을 폰에 넣기로 바꿨다(M4 · M5).
- 이 변경으로 「폰은 원고와 에셋만 쓰고 연출 파일은 건드리지 않는다」는 조건이 없어졌다. 두 기기가 같은 연출 파일을 고칠 수 있고, 충돌은 PLATFORM.md S5가 받는다.
- 「연출이 붙은 이야기의 대사를 폰에서 고쳤을 때 바로 보는가」는 물을 필요가 없어졌다. 합치기가 폰에서 돈다.
- 앱을 따로 둔다는 결정(M8)은 연출이 빠진다는 전제에서 한 번 정했고, 연출이 들어온 뒤 다시 열어 같은 결론으로 정했다.

### 2.2 정한 것에서 따라오는 조건

- **도메인은 원래 저장소가 주인이다.** 폰 저장소에서 새로 쓰거나 갈라 고치지 않는다. PC와 폰이 같은 프로젝트 폴더를 똑같이 읽고 써야 오갈 수 있다(M11).
- 들인 도메인마다 `vendoring.md`를 둔다. 원본 커밋 · 반입일 · 범위를 적고, 사본은 고치지 않는다(M10).
- 폰 저장소에 두는 것은 폰 · 태블릿 화면, 폰 쪽 바깥 구현(§4.3의 인터페이스에 끼우는 것), 폰의 저장 위치다.
- Player만 깔아서는 볼 수 없다(M9). 공개 플랫폼에서 감상만 하는 사람이 생기면 서버에서 받는 길을 그때 더한다.
- 타임라인을 좁은 화면에서 쓸 수 있게 다시 설계해야 한다(M2 · M4).

## 3. 시스템마다 — 폰에 드는가

| 시스템 | 폰에서 | 어떻게 |
|---|---|---|
| 원고 쓰기 | 든다 | `Vn.Authoring`은 그대로 쓰고 화면은 새로 짓는다. |
| 연출 고치기 | 든다 | `St.Authoring` · `St.Spec`은 그대로 쓰고 화면은 새로 짓는다. 줄 목록 · 종류 필터 · 타임라인. 줄마다 모션 그래프는 뺀다(M5). |
| 배정 · 연출 초안 적용 | 든다 | `Kl.Core`의 배정(`Casting*`)과 `St.Authoring`의 합성. PC에서는 `st.exe`를 켜서 부르던 것을 직접 부른다. |
| 리소스 관리 | 든다 | `Sa.Core`는 그대로 쓰고 화면은 새로 짓는다. 폰의 사진 · 파일에서 가져오는 부분이 더해진다. |
| 마켓 · 보관함 | 든다 | `Kl.Core`의 마켓 · 보관함 · 꾸러미. 서버의 등록과 받기에 잇는다(PLATFORM.md S11). |
| 프로젝트 목록과 열기 | 든다 | `Kl.Core`의 프로젝트 부분. |
| 서버와 맞추기 | 든다 | 서버 저장소의 라이브러리를 사본으로 들인다(PLATFORM.md S12). |
| Player | 든다 (다른 앱) | `ked-presentation-runtime`의 Android 빌드. 편집 앱에서 넘겨받는 약속이 새로 필요하다(§4.4). |
| 모션 | 빠진다 | M5. `Mt.Authoring` · `Mt.Graph`는 들이지 않는다. |
| 도구 받기 · 갈기 · 실행 | 빠진다 | 폰에서 성립하지 않는다(§1). 앱의 업데이트가 대신한다. |
| Windows ZIP 내보내기 | 빠진다 | PC의 일이다. |

들이는 도메인은 `Vn.Authoring` · `St.Authoring` · `Sa.Core` · `Kl.Core` 넷이고, 이들이 참조하는 `Ked.Progression` · `St.Spec` · `Ked.Presentation.Core`가 따라온다. `Ked.Presentation.Core`는 Story Tools가 런타임에서 들인 사본을 다시 받는 꼴이 된다.

## 4. 지금 — 저장소에서 확인한 것 (2026-12-16)

공개 저장소 다섯을 받아 읽었다. 폰에서 빌드하거나 돌려 본 것은 없다.

### 4.1 도메인과 화면

| 저장소 | 커밋 | 도메인 (Avalonia를 모른다) | 화면 (데스크톱 창) |
|---|---|---|---|
| ked-story-director | 4988917 | `Vn.Authoring` 약 24,100줄 | `Vn.App` 약 37,800줄 |
| ked-story-tools | 33eceb5 | `St.Authoring` 약 9,600줄 | `St.App` 약 12,300줄 |
| ked-motion-tool-characterRig | c8b87c2 | `Mt.Authoring` 약 10,600줄 · `Mt.Graph` 약 2,500줄 | `Mt.App` 약 17,700줄 |
| ked-story-assets | 67ad90c | `Sa.Core` 약 3,600줄 | `Sa.App` 약 5,900줄 |
| ked-launcher | 7cea4a3 | `Kl.Core` 약 6,500줄 | `Kl.App` 약 4,900줄 |

- 도메인 프로젝트는 Avalonia 패키지를 참조하지 않는다. csproj의 주석도 그렇게 적고 있다.
- 도메인 넷(`Vn.Authoring` · `St.Authoring` · `Sa.Core` · `Kl.Core`)은 바깥 패키지를 쓰지 않고 자기 저장소 안의 프로젝트만 참조한다.
- 화면 프로젝트는 전부 `WinExe`이고 `Avalonia.Desktop`과 `Window`를 전제한다. 폰 화면은 새로 지어야 한다.
- 줄 수는 `.cs` 파일을 센 것이다(시험 제외). 크기를 가늠하는 용도다.

### 4.2 Avalonia와 폰

- Avalonia 앱은 iOS와 Android를 빌드 대상으로 둘 수 있다([지원 플랫폼](https://docs.avaloniaui.net/docs/supported-platforms)).
- Avalonia 12에서 Android와 iOS 대상은 .NET 10만 지원한다([12의 바뀐 점](https://docs.avaloniaui.net/docs/avalonia12-breaking-changes)). 툴은 이미 net10.0이다.

### 4.3 툴이 서로를 부르는 자리

PC에서는 exe를 켜서 부른다. 폰에서는 앱 안의 직접 호출로 바꿔야 한다. 자리는 이미 인터페이스로 빠져 있다.

| 인터페이스 | 어디 | PC의 진짜 구현 |
|---|---|---|
| `IStOutside` | `Vn.Authoring/Composing` | `StOutside` — `st.txt`로 `st`를 찾아 프로세스로 돌린다. |
| `IPlayerOutside` | `Vn.Authoring/Playing` · `St.Authoring/Playing` | `PlayerOutside` — Player를 켠다. |
| `IScriptQuery` | `Sa.Core` | `StScriptQuery` — `st assets <프로젝트> --json --utf8`. |

### 4.4 Player와 미리보기

- 지금 규약은 `ked-player/1` 하나다. Windows x64, `--project` `--story` 인수, 작품 폴더 경로, 작품 루트의 `player.lock`과 `player-request.json`(런처 `docs/PLAYER-TEMPLATE.md`).
- Story Tools의 실시간 미리보기(`St.Authoring/Playing/LivePreviewClient.cs`)는 셋에 기댄다.
  - 편집기와 Player가 **같은 프로젝트 폴더**를 본다.
  - PC의 공용 자리(`LocalApplicationData/Ked/preview/<프로젝트 경로의 해시>.json`)에 적힌 **발견 파일**로 서로를 찾는다.
  - **소켓**으로 「이 줄의 이 시각」을 보낸다(`seek` · `cancel` · `ping`).
- 폰에서 앱이 둘이면 앞의 둘이 되지 않는다. 그래서 편집 앱이 고친 것을 같은 기기의 Player에 넘기는 약속을 새로 짓는다(M8 · M9).

### 4.5 PC 폴더를 전제하는 도메인 파일

> 2026-12-17: 코드에서 다시 확인한 표가 [`prep/P3.md`](prep/P3.md)의 「원래 저장소에서 고칠 PC 전제」에 있다. 열기 · 목록 ·
> 고쳐 저장 · 합치기의 길에는 PC 전제가 없었다. 원래 저장소에 새로 내야 할 자리는 `Kl.Core/CastingDraft.cs` 하나다.
> 아래 목록은 2026-12-16에 적은 그대로다.

`Environment.SpecialFolder` 등으로 PC의 자리를 읽는 곳이다. 폰에서 쓰려면 **원본 저장소에서** 고친다.

- `Vn.Authoring`: `Playing/ProgramLocation.cs` · `Playing/PlayerLink.cs` · `Composing/StComposer.cs`
- `St.Authoring`: `Settings/ToolSettings.cs` · `Playing/StLocation.cs` · `Playing/PlayerOutside.cs` · `Playing/PlayerLink.cs` · `Playing/LivePreviewClient.cs`
- `Sa.Core`: `StScriptQuery.cs` · `PlayerLink.cs`
- `Kl.Core`: `ProgramLocations.cs`

## 5. 원래 저장소에서 할 일

폰 저장소에 담기지 않는 일이다.

| 저장소 | 일 |
|---|---|
| ked-presentation-runtime | Player의 Android 빌드. 편집 앱에서 작품과 「이 줄의 이 시각」을 넘겨받는 폰용 규약. |
| ked-story-director · ked-story-tools · ked-story-assets · ked-launcher | §4.5의 PC 폴더 전제를 원본에서 고친다. 갈라 고치지 않는다. |
| ked-launcher | 계정, 마켓의 등록과 받기, 서버와 맞추기(PLATFORM.md S7 · S11). |
| 서버 저장소 (새로, 비공개) | 서버 · 약속(명세) · 동기화 라이브러리(PLATFORM.md S12 · S13). |

## 6. 편집 화면과 Player의 관계 — 견준 길 셋

연출이 폰에 들어온 뒤(M4) 다시 견주었다.

| 길 | 얻는 것 | 치르는 것 |
|---|---|---|
| **가. 따로 둔다** — 고른 것(M8) | 도메인을 net10.0 그대로 쓴다. 화면은 Avalonia다. | 폰에서는 고칠 때마다 앱을 오간다. 고친 것을 Player에 넘기는 약속을 새로 짓는다. 앱 둘의 판을 맞춰야 한다. |
| 나. Unity 앱 하나 | 폴더와 무대의 문제가 사라진다. | 화면 전부를 Unity로 새로 짓는다. 도메인(LangVersion latest · net10.0)을 Unity가 읽게 낮춘다. PC와 화면이 두 벌이 된다. 원고의 긴 한글 입력이 위험으로 남는다. |
| 다. 앱 하나, Avalonia 화면 안에 Unity 무대 | 같은 앱이라 폴더 · 발견 파일 · 소켓이 그대로 통한다. 편집 화면 옆에 무대가 뜬다. | 되는지 확인되지 않았다. 아래. |

「다」에 대해 찾아본 것:

- Avalonia는 `NativeControlHost`로 Android의 네이티브 뷰를 화면 안에 넣을 수 있다([문서](https://docs.avaloniaui.net/docs/guides/platforms/android/embed-native-views)). 그렇게 넣은 뷰는 항상 맨 위에 그려진다([모바일 안내](https://avaloniaui.net/platforms/mobile)).
- Unity 문서는 Unity as a Library가 Xamarin과 호환되지 않는다고 적고 있다([문서](https://docs.unity.com/en-us/engine/7000.0/manual/platform-specific/android/developing/unityasa-library)).
- .NET MAUI 앱에 Unity를 넣은 공개 예제는 있다([UnityUaal.Maui](https://github.com/matthewrdev/UnityUaal.Maui)).
- Avalonia에 Unity를 넣은 사례는 찾지 못했다.

확인 없이는 「다」를 고를 수 없었고, 확인을 먼저 하지 않고 「가」로 정했다.

## 7. 열려 있는 것

| | 물음 | 지금 |
|---|---|---|
| Q1 | 화면마다 폰에 무엇을 어떻게 두는가. Story Director([대본] · [구성] · 하이어아키 · 글 서식), Story Tools(줄 목록 · 종류 필터 · 타임라인), 배정, Story Assets, 마켓과 보관함. | 하나씩 검토한다. 아직 시작하지 않았다. |
| Q2 | 편집 앱이 Player에 넘기는 방법. | **제안이 폰에서 통했다(2026-12-17, 받는 쪽 흉내로).** 파일은 묶어서 주소로, 「이 줄의 이 시각」은 넘기는 Intent에 실어, 답은 Player가 닫힐 때. 칸은 PC의 `player-request.json`과 같다. 나눠 놓고 바늘을 따라오게 하는 것만 소켓으로 남긴다. [`prep/P4-player-handoff.md`](prep/P4-player-handoff.md). 진짜 Player로 해 본 뒤 정한다. |
| Q3 | 폰 저장소의 이름과 공개 여부. | 정했다. `ked-vnmobile`, 공개. 서버는 `ked-vnserver`, 비공개. |
| Q4 | 사본을 패키지로 바꾸는 때. | 나중(M10). |

## 8. 돌려 봐야 아는 것

2026-12-17에 셋을 폰에서 돌려 봤다(삼성 SM-M446K · Android 16, 시험판 0.1.4). **깨진 조건은 없고 다시 연 결정도 없다.**
회차마다의 기록은 [`prep/`](prep/)에 있다.

| | 결과 | 걸려 있던 것 |
|---|---|---|
| Avalonia의 Android 한글 입력 | 됐다. 긴 문단 고치기, 고르기와 복사, 줄 바꾸기, 키보드 여닫기, 앱 전환, 키보드 위의 띠. 줄마다 칸에서 Enter 9번에 키보드가 내려갔다 올라온 적이 없다. [P2](prep/P2.md) | M8은 그대로다. 줄마다 칸(D11)도 그대로다. |
| 도메인의 Android 빌드 | 됐다. 일곱 프로젝트가 고치지 않은 채로 폰에서 돈다. 견본을 열고, 고쳐 저장하고, 합쳤다. 합치기 36ms. [P3](prep/P3.md) | M10은 그대로다. 원래 저장소를 고칠 일이 지금은 없다. |
| 앱 사이 넘기기 | 편집 앱 쪽은 됐다. 받는 쪽 흉내 앱에 넘기고 돌아왔고, 폰에서 화면을 나눠 옆에 띄웠다. [P4](prep/P4-player-handoff.md) | M9는 그대로다. Q2의 제안이 통했다. |

**아직 남은 것은 하나다.**

- **진짜 Player로 넘기기.** 받는 쪽이 흉내였다. Unity Player가 Android용으로 지어지고 같은 약속을 받아야 M8 · M9가 끝까지 확인된다.

폰 한 대에서 본 것이다. 다른 키보드 앱, 태블릿, 긴 작품에서는 아직 보지 않았다.
