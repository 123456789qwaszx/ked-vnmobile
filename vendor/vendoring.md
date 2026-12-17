# 들여온 것 — 손 사본의 기록

원래 저장소에서 손으로 옮긴 사본이다(PLAN M10 · §2.2). **정본은 언제나 원래 저장소이고 흐름은 한 방향이다: 원래 저장소 → 이 사본.**
이 폴더의 파일은 고치지 않는다. 고칠 것이 있으면 원래 저장소에서 먼저 고치고 다시 들인다. 패키지로 바꾸는 것은 나중이다(PLAN Q4).

기록을 폴더마다 두지 않고 이 파일 하나에 모았다. 사본 폴더가 원본 폴더와 바이트까지 같게 남아 아래 「검증」이 그대로 돈다.
`Ked.Presentation.Core/vendoring.md`와 `Ked.Progression/UPSTREAM.md`는 원래 저장소가 쓴 기록이고 사본의 일부다.

## 사본

반입일은 따로 적지 않은 것은 모두 2026-12-16이다.

| 사본 | 원본 | 커밋 | 범위 |
|---|---|---|---|
| `Vn.Authoring/` | `ked-story-director` `src/Vn.Authoring/` | `main` @ `4988917a` | 폴더 전부 |
| `Ked.Progression/` | `ked-story-director` `src/Ked.Progression/` | `main` @ `4988917a` | 폴더 전부. 이것도 런타임에서 들인 사본이다(`UPSTREAM.md`). Vn.Authoring이 이 사본에 맞춰 지어지므로 런타임이 아니라 여기서 들였다. |
| `St.Authoring/` | `ked-story-tools` `src/St.Authoring/` | `main` @ `33eceb59` | 폴더 전부 |
| `St.Spec/` | `ked-story-tools` `src/St.Spec/` | `main` @ `33eceb59` | 폴더 전부 |
| `Ked.Presentation.Core/` | `ked-story-tools` `src/Ked.Presentation.Core/` | `main` @ `33eceb59` | 폴더 전부. 이것도 런타임에서 들인 사본이다(`vendoring.md`, 런타임 `dev` @ `ce7b503b`). |
| `Sa.Core/` | `ked-story-assets` `src/Sa.Core/` | `main` @ `67ad90cc` | 폴더 전부 |
| `Kl.Core/` | `ked-launcher` `src/Kl.Core/` | `main` @ `7cea4a30` | 폴더 전부 |
| `sample-project/` | `ked-presentation-runtime` `sample-project/` | `dev` @ `a8063598` | 폴더 전부. 견본 「모래 시장」. |
| `Ked.Server.Client/` | `ked-vnserver` `src/Ked.Server.Client/` | `dev` @ `f10554d` | 폴더 전부. **반입일 2026-12-17**(같은 날 네 번 — 작품을 맞추는 `WorkSync`가 든 판, 서버가 준 목록을 검사하게 고친 판, 고르지 않은 쪽을 남기고 되찾게 한 판으로 다시 들였다). 서버의 약속을 부르고 작품을 맞추는 라이브러리다. 서버 저장소는 비공개이고, 이 폴더만 공개돼도 되게 지은 것이다(PLATFORM S12 · S13) — 서버의 안쪽 · 주소 · 비밀이 없다. |

제외한 것: `bin/` · `obj/`. 견본에서는 `*.meta`도 뺐다.
들이지 않은 것: 시험 프로젝트, 화면 프로젝트(`*.App`), `st` 명령줄, `Mt.Authoring` · `Mt.Graph`(PLAN M5).

## 이쪽 살림

- `vendoring.md` (이 파일).
- 사본의 `.csproj`는 원본 그대로다. 서로를 `..\` 로 가리키므로 폴더를 나란히 둬야 한다.
- 빌드 규칙은 저장소 뿌리의 `Directory.Build.props`가 준다. 원래 저장소들의 것과 같은 내용이다.
- 견본은 빌드할 때 한 덩이로 묶여 `Km.Ui` 안에 들어간다(`src/Km.Ui/Km.Ui.csproj`의 `ZipSampleProject`).

## 검증

원래 저장소를 위에 적은 커밋으로 받아 놓고 견준다. 차이 0줄이 맞는 것이다.

```bash
diff -r --exclude=bin --exclude=obj <ked-story-director>/src/Vn.Authoring vendor/Vn.Authoring
```

나머지 여섯도 같은 꼴이다. 견본은 `--exclude='*.meta'`를 더한다.

2026-12-16에 여덟 폴더를 모두 견줘 차이 0줄을 확인했다.

## 다시 들일 때

1. 원래 저장소의 바뀐 것을 읽는다. 폰이 부르는 것(`src/Km.Ui/Domain/`)이 걸리는지 본다.
2. 사본 폴더를 통째로 갈아 끼운다. 파일 단위로 고르지 않는다.
3. `dotnet test tests/Km.Tests`와 `dotnet build src/Km.Android -c Release`를 돌린다.
4. 위 표의 커밋과 반입일을 고친다.

PC와 폰이 같은 프로젝트 폴더를 똑같이 읽고 써야 하므로(PLAN §2.2), 넷은 같은 날의 판으로 같이 들인다.
