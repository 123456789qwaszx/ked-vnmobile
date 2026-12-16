# Ked.Presentation.Core — 복사 반입본 (정본은 ked-presentation-runtime)

`ked-presentation-runtime` 저장소 `Assets/Ked.Presentation/Core/`의 복사본이다.
**정본은 언제나 저쪽이고, 흐름은 한 방향이다: 런타임 → 이 사본.** 이 사본의 파일은 고치지 않는다 —
필요한 것은 런타임에서 먼저 정한다. 패키지화는 하지 않는다(형제 툴 `ked-motion-tool-characterRig`와 같다).

| 항목 | 값 |
|---|---|
| 원본 | `ked-presentation-runtime` `dev` @ `ce7b503b`(2026-12-14 반입). 그 앞 `f2b579d9`(2026-12-11 — N3: 옷마다 배율 · 서는 자리. 아래 「2026-12-11 반입」. 그 앞 `dev` `7847bf63`(2026-12-04 — `feat/screen-bars`를 `dev`에 합쳤다. 코어는 `f5ebc6fd`와 같다 — 그 위의 커밋은 튜닝 덤프뿐. 아래 「2026-12-04 기준 옮기기」. 그 앞 `feat/screen-bars` @ `f5ebc6fd`(2026-12-03 — 큰 카드 · `cutin_panel`의 폴드. 아래 「2026-12-03 반입」)). 그 앞 `refactor/overlay-screens` `8c89b42c` — 덮는 화면: 닫으면 그 화면의 슬롯을 걷는다 `StageState.RemoveSlot` · `insert_open` · `insert_close`. 바뀐 파일 4 · 시험 사본 `StageReducerTests`. 그 앞 `feat/depth-rig-tool` `d9f05b89`) (슬롯의 깊이 — 아래 「2026-12-02 반입」. 그 앞 `da4e591d` — 명세 표 · 줄 읽기를 런타임에서 걷은 판 — 그 둘은 이 저장소의 `src/St.Spec`으로 넘어왔다. 그 앞 `b56ae409`)) |
| 반입일 | 2026-12-14 (그 앞 2026-12-11 · 2026-12-04 · 2026-12-03, 2026-12-02, 2026-11-29, 2026-11-28 — `b56ae409`, 2026-11-23 — `ddee266e`, 2026-11-22 — `fbb7e3a2`) |
| 범위 | `Core/` 전부 — `Ease/` · `Emoji/` · `Motion/` · `Primitives/` · `Reduce/` · `State/` · `Tokens/` · `Transforms/` · `Tuning/` 소스와 `Documentation~/`(`Read/` · `Spec/`은 2026-11-29부터 저쪽에 없다 — 이 저장소의 `src/St.Spec`) |
| 제외 | `Tests/` · `*.meta` · `*.asmdef` |
| 테스트 | 순수 테스트(코어의 타입만 쓰는 것) 30개를(2026-12-03 — `CutInTests`의 폴드 몫. 2026-12-02 — `EpisodeScriptReaderTests`와 시험의 견본 곡선 `FiveLayerSamples`가 들어왔다) `tests/Ked.Presentation.Core.Tests/EditMode/`로. 저쪽에 남는 것 — 파서 표의 원문을 읽는 `StageCommandSpecTableParserTests`, 코어 밖의 타입을 쓰는 `CastRegistrySlotOnlyTests` · `CharacterRigRegistryOutsideFoldTests`(`using`에는 드러나지 않는다 — 이름공간 없이 다른 어셈블리의 타입을 쓴다) |
| 견본 | `tests/St.Authoring.Tests/Fixtures/presentation_demo_Demo_Presentation.yarn`은 런타임 `effa4c58`의 마지막 공개 데모를 바탕으로 2026-12-14에 연출 표기를 옮긴 것이다. `st upgrade`로 30곳, 층 지정 암전 5곳은 장면별로 정했다. 대사 116줄과 LineId는 그대로다. |
| 이쪽 살림 | `Ked.Presentation.Core.csproj` · `vendoring.md` (동기화 때 유지) |

선반영(이쪽에서 먼저 고친 것)은 없다. 리그 덤프는 2026-12-03부터 들인다(docs/PLAN.md §2.7 K10 — 줄마다 살아 있는 슬롯을 코어의 폴드로 세는데, 폴드가 슬롯을 세울 때 리그 스키마를 읽는다). 자리는 `src/St.Authoring/Defaults/ExportedTuning/`(`rig-schemas.json` · `base-resolution.json` · `export-report.json`)이고 손으로 고치지 않는다 — 코어를 들일 때 저쪽 `ExportedTuning/`의 것으로 통째 바꾼다. 지금 사본은 런타임 `7847bf63`의 것이다(`f2b579d9`와 같다 — 2026-12-11에 견줬다. `git show 7847bf63:ExportedTuning/<파일>` — 12-03에 화면 덮개 리그에 띠 노드 `Bars_Graphic`이 생겼다. 12-04에는 `export-report.json`의 날짜만 바뀌었다 — 리그 스키마는 `79f6f187`(2026-11-23 · character 22노드) 뒤로 바뀌지 않았다).

**2026-12-14 반입(`f2b579d9` → `ce7b503b`)** — 기존 코어와 바뀐 시험 사본에 로컬 수정이 없음을 확인했다. 코어 21개 파일이 바뀌었다(`SizeToken` · `PlacementTargetLedger` 삭제 포함). 런타임 `Assets/Ked.Presentation/Tests/EditMode/`에서 순수 시험 7개를 갱신하고 `PlacementTargetLedgerTests`를 걷었다. Unity 패리티 시험은 제외했다. 리그 덤프 셋은 동일하다. 명세 표는 숫자 깊이와 세기부터 쓰는 `stage_dim`에 맞췄다.

**2026-12-11 반입(`7847bf63` → `f2b579d9`)**: 런타임의 N3(옷마다 배율 · 서는 자리 — 저쪽 `docs/PLAN_player.md` §7.9)와 그 사이의 코어 변경 넷(`2696181a` · `026f15ff` · `77fd1a58` · `dfef9dd3`)이 함께 들어왔다. 감사 — 이쪽 사본이 `7847bf63`의 것 그대로였다(차이는 모두 저쪽에서 바뀐 파일이다 · 로컬 수정 없음). 바뀐 파일 12 — 그 사이의 일 7(`Emoji/EmojiClip.cs` · `Emoji/EmojiDefinition.cs` · `Reduce/StageReducer.Background.cs` · `Reduce/YarnCommandTextExtractor.cs` · `State/CutInState.cs` · `State/PopupState.cs` · `Tuning/BackgroundDimensionsDto.cs`)과 N3의 5(`Tuning/RoleAnchorTuningDto.cs` — 항목의 `variant` · `TryGet(인물, 옷)`, `Reduce/StageReducer.Anchor.cs` · `StageReducer.Portrait.cs` · `StageReducer.cs` — `pose`가 그 옷의 앵커로 다시 선다, `Documentation~/target-boundary.md`). 시험 사본 5를 새 본으로(`BackgroundTargetTests` · `EquivalenceHarnessCoreTests` · `PopupTests` · `StageReducerTests`, `CutInTests`는 12-03처럼 폴드 절만 잘라서 — 견본 판의 이름이 바뀌었다). 새 시험 가운데 순수한 것은 없다(`StandRequestTests` · `DialogueScriptAssetTests` · `MessengerRunTests`는 런타임의 형식을, 나머지는 유니티를 쓴다). 리그 덤프 셋은 그대로다.
소비자의 보수는 하나 — **추출기가 흐름 명령(if · jump …)을 경고하지 않게 됐다**(그 경고는 이제 `YarnCommandTextExtractor.FlowControlWarnings`가 따로 낸다). `YarnLineReaderTests`의 예제 대본 대조가 그 경고 글로 분기 파일을 가렸으므로 `FlowControlWarnings`로 바꿨다(이 시험은 예제 대본이 없어 Ignore된다). 앵커는 이 툴이 쓰지 않는다 — 내장 튜닝의 앵커 표가 비어 있어(`BuiltinTuning`) `pose`의 다시 서기는 기본값을 다시 놓을 뿐이다. 1,130 통과(코어 617).

**2026-12-04 기준 옮기기(`f5ebc6fd` → `dev` `7847bf63`)**: 런타임이 `feat/screen-bars`를 `dev`에 앞으로 감아 합쳤다(그 위에 `7847bf63` — 튜닝 덤프 `mask-motion` · `screen-flash`의 이징을 `EaseKind` 번호로). 감사 — 코어 `diff -r` 차이 0, 시험 사본도 그대로다. 리그 덤프 셋 가운데 `export-report.json`(내보낸 날짜)만 바뀌어 바꿨다. 이 툴이 쓰는 것은 바뀌지 않았다.

**2026-12-03 반입(`8c89b42c` → `f5ebc6fd`)**: 감사 — 이쪽 사본이 `8c89b42c`와 바이트까지 같았다(로컬 수정 없음). 런타임의 큰 카드(`bigcard_open` · `bigcard_close` — 저쪽 `docs/PLAN_cutin.md` §5.2)와 공개 런타임으로 온 `cutin_panel`의 폴드가 들어왔다. 바뀐 파일 3 — `Reduce/StageReducer.CutIn.cs`(`ApplyCutInPanel` · `ApplyBigCardOpen`, `bigcard_close`는 `ApplyCutInClose`) · `Reduce/StageReducer.cs`(갈래 셋) · `State/CutInState.cs`(`CutInShape` — `Panel` · `BigCardLeft` · `BigCardRight`, 생성자의 끝 인자는 생략값이 있다). 그 사이의 글이 서는 방식 · 띠 · 대사창의 틀 · 이모지 로케이터는 코어 밖이다. 시험 사본 `CutInTests`를 처음 들였다 — 저쪽 파일은 폴드 시험과 프리셋 시험(`CutInPresetDBSO` · `UnityEngine`)이 섞여 있어 그동안 통째로 빠졌다. 폴드 절(12개 — 새 것 넷: `cutin_panel` 둘 · 큰 카드 둘)만 옮기고 프리셋 절 · `큰_카드의_오른쪽은_왼쪽의_거울이다` · 쓰지 않는 `using` 둘을 뺐다 — 다시 들일 때도 이렇게 자른다. 리그 덤프 `rig-schemas.json`을 같은 커밋의 것으로 바꿨다(띠 노드). 소비자의 보수는 없다. 612 통과.

**2026-12-02 반입(`da4e591d` → `d9f05b89`)**: 런타임의 슬롯의 깊이(저쪽 `docs/PLAN_slot-depth.md`)와 그 사이의 일(DOTween 걷기 — `Ease/` 주석 · 에피소드 대본 읽기 `Script/` · 되감기)이 함께 들어왔다. 바뀐 파일 18 · 새 파일 4(`Ease/AnchorCurve.cs` · `Script/` 셋) · 걷힌 파일 1(`Tuning/StageLayerLabels.cs` — 층의 d 눈금). 깊이의 데이터는 앵커의 목록이 됐고(`DepthLevelTuningDto { anchors }`), 층의 눈금 · `SlotAttachment.LayerDepth` · 폴드의 곡선(`StageReducerTuning.LayerProfile`)이 걷혔다. 이 툴의 소비자(`St.Spec` · `St.Authoring` · `St.App` · `St.Cli`)는 그 가운데 어느 것도 쓰지 않았다 — 보수는 없다. 저쪽에 남는 시험 — 유니티를 쓰는 `DepthAnchorCurveTests` · `EaseFunctionsGoldenTests`, 런타임의 형식을 쓰는 `RollbackHistoryTests` · `RigDrawOrderTests`. 구문은 저쪽에서 확인했다 — **전체 빌드 · 시험은 소유자 확인**.

**2026-11-29 반입(`b56ae409` → `da4e591d`)**: 런타임이 명세 표 · 줄 읽기를 걷었다(소유자 — 런타임은 커맨드를 표 한 줄과 함수 하나로 더하고, 툴을 위한 표는 툴이 갖는다). `Spec/` · `Read/` · `Tuning/CommandSpecsFileDto.cs`와 그 시험 셋(`StageCommandSpecTableTests` · `YarnLineReaderTests` · `LineTimetableTests`)을 `src/St.Spec` · `tests/St.Spec.Tests`로 옮겼다 — 이제 사본이 아니라 이 저장소의 것이다. 코어에서 바뀐 파일 7(`Reduce/YarnCommandTextExtractor.cs` — 바로 실행하는 명령을 명세 표가 아니라 제 목록 `ImmediateCommands`로 가린다, `StripComment` · `StripTags`가 public(줄 읽기가 다른 어셈블리에서 부른다) · `LineBeatSchedule.cs`와 `StageReducer*.cs` 다섯은 주석만)과 시험 사본 `StageReducerTests`(주석). 저쪽에만 남던 `StageCommandSpecTableParserTests`도 걷혔다 — 명세 표와 런타임 커맨드 표를 맞대는 시험은 이제 없다. 코어 사본과 `St.Spec`의 컴파일은 .NET 8에서 확인했다(경고 0). 전체 빌드 · 시험은 소유자 확인.

**2026-11-28 반입(`27228323` → `b56ae409`)**: K9 S7 — `Spec/StageCommandSpecTable.Core.cs`(칸 스물여덟에 `Ranged`)와 시험 사본 `StageCommandSpecTableTests`. 그 사이의 `016190dc`(모션 파일 여럿 읽기)는 코어 밖이다. 617 통과.

**2026-11-28 반입(`ddee266e` → `27228323`)**: K9 S1(docs/PLAN.md §2.6) — 바뀐 파일 5(`Motion/MotionMath.cs` · `Reduce/StageReducer.Staging.cs` · `Spec/StageCommandSpec.cs` · `Spec/StageCommandSpecTable.Core.cs` · `Tuning/CommandSpecsFileDto.cs`) · 새 파일 1(`Motion/MotionPlay.cs`). 시험 사본 3을 새 본으로, `MotionPlayTokenTests`를 더했다(순수 시험 31개 — 616 통과). `motion`의 읽는 법 칸이 낱말 칸(Flag — 낱말 둘)이 되어 화면의 칸 세우기(`ArgField`)를 따라 고쳤다 — 낱말이 하나면 켜고 끄기, 여럿이면 고르기. 그 사이의 `5cc9a285`(진행 코어의 문장)는 코어 밖이다.

**2026-11-23 반입(`fbb7e3a2` → `ddee266e`)**: 감사 — 이쪽 사본이 `fbb7e3a2`와 바이트까지 같았다(로컬 수정 없음). 바뀐 파일 11 · 걷힌 `Reduce/SlideMotion.cs`. 시험 사본 7을 새 본으로, `SlideTargetTests`는 걷혔다(더한 시험 없음). 견본 데모 대본을 다시 꺼냈다(`place` + `left` · `right` · `up` · `move_reset`). 이 툴은 `SlideMotion`을 부르지 않았다 — 보수는 시험의 지어낸 대본 · 카드(`move_by` → `left` · `right`, 칸의 뜻을 보는 시험은 `place`)뿐이다. 이 툴이 쓰는 것은 `Spec/`(명세 표) · `Read/`(줄 읽기 · 시간표) · `Reduce/`(`LineBeatSchedule` · `YarnCommandTextExtractor`) · `Tokens/`(시간 토큰) · `Tuning/CommandSpecsFileDto.cs`다.

## 동기화 절차

1. **감사** — `diff -r`로 세 갈래를 가른다: ⓐ 저쪽에만 있는 파일(가져온다) ⓑ 내용이 다른
   파일(저쪽 본으로 교체) ⓒ 이쪽에만 있는 코드 멤버 — 그건 로컬 수정이다. 있어서는 안 된다.
2. **이식** — 저쪽 트리에서 `Tests/` · `*.meta` · `*.asmdef` 제외 전부 복사. 테스트는
   `Assets/Ked.Presentation/Tests/EditMode/*.cs` 중 순수한 것만 `tests/Ked.Presentation.Core.Tests/EditMode/`로.
   기준: `UnityEngine` · `UnityEditor` · `DG.` · `Ked.Presentation.Runtime/Editor/Stage/Playback` ·
   `Ked.CommandExecutor` · `Newtonsoft` · `LogAssert`를 참조하거나 저쪽 소스 파일을 읽으면 제외.
   `using`만으로는 가려지지 않는다 — 들인 뒤 빌드해서 코어에 없는 타입을 쓰는 것을 마저 뺀다.
3. **보수** — 소비자(`St.Authoring` · `St.Cli` · `St.App`)의 컴파일 · 의미 적응은 **소비자 쪽에서** 고친다.
   줄 고치기는 코어가 적는 문제 글 하나(커맨드가 남지 않은 표지 — `LineEditor.IsUnusedMarker`)에 기댄다.
   읽기만인 줄은 코어의 칸(`LineRead.Unanchored` — 대사 줄 앞의 at 없는 명령)으로 가른다.
   그 글이 바뀌면 `표지의_마지막_커맨드를_빼면_알리고_받아들인다` 시험이 실패해 알린다.
4. **고정** — 전체 빌드 + 전체 테스트. 이 표의 원본 커밋 · 반입일을 갱신한다. 저장소 뿌리 `release.json`의 `pins`도 같은 커밋으로 — `ReleaseManifestTests`가 이 표와 견준다.

## 검증

```
diff -r --exclude=Tests --exclude='*.meta' --exclude='*.asmdef' \
        --exclude=Ked.Presentation.Core.csproj --exclude=vendoring.md --exclude=bin --exclude=obj \
        <ked-presentation-runtime>/Assets/Ked.Presentation/Core src/Ked.Presentation.Core
```

차이 0줄이 동기화 완료다(줄 끝 문자는 `.gitattributes`가 LF로 맞춘다 — Windows 체크아웃끼리 견줄 때는 `--strip-trailing-cr`).

## 유니티 호환 안전핀

csproj가 원본 asmdef의 `noEngineReferences: true`와 유니티 C# 수준(LangVersion 9,
netstandard2.1)을 컴파일러 제약으로 유지한다.
