# KED 모바일

KED 비주얼 노벨 제작 도구의 폰 · 태블릿 편집 앱이다. Android가 먼저다.
지금은 **제작 준비 단계**다. 본 제작을 시작하기 전에 돌려 봐야 아는 것 셋을 확인하고 화면을 정한다.

| 문서 | 내용 |
|---|---|
| [`docs/PLAN.md`](docs/PLAN.md) | 폰 앱의 범위와 구조 (M1~M12) |
| [`docs/PLATFORM.md`](docs/PLATFORM.md) | 서버 · 계정 · 동기화 (S1~S14). 런처 저장소에 있는 정본의 사본이다. |
| [`docs/PREP-PLAN.md`](docs/PREP-PLAN.md) | 제작 준비의 회차 (P0~P5) |
| [`docs/DECISIONS.md`](docs/DECISIONS.md) | 이 저장소에서 정한 것과 까닭 |
| [`docs/prep/`](docs/prep/) | 회차마다 한 일, 해 본 것과 해 보지 않은 것, 소유자가 할 일 |
| [`docs/screen-review/`](docs/screen-review/) | 화면 시안과 그 수정본, 통과 기준의 결과 |

## 폰에 깔기

`dev`에 푸시하면 GitHub가 설치 파일을 지어 [릴리스](../../releases)에 올린다. 폰에서 가장 위의 시험판을 열어
`.apk`를 받아 깐다. 앞의 시험판 위에 덮어 깔린다. 처음 깔 때는 폰이 "출처를 알 수 없는 앱"을 허용하겠느냐고 묻는다.

시험용 키로 서명한 것이라 다른 사람에게 주는 용도가 아니다([`docs/DECISIONS.md`](docs/DECISIONS.md) D3).

## 지금 들어 있는 것

| 화면 | 무엇을 보나 |
|---|---|
| 첫 화면 | 앱이 열리고 글자 한 줄이 보인다 (P1). 판과 기기 정보, 지난번에 멈춘 까닭. |
| P2 한글 입력 | 줄마다 칸과 글 칸 하나, Enter로 다음 줄(세 방식), 키보드 위의 띠, 글자를 고르면 서식 띠. 「과제」에서 결과를 적고 복사한다. |
| P3 도메인 | 견본 프로젝트를 열고 · 한 줄을 고쳐 저장하고 · 합친다. |
| P4 넘기기 | 견본과 「이 줄의 이 시각」을 Player 앱에 넘기고 답을 받는다. Player가 준비되기 전에는 「Player 흉내」 앱에 넘긴다. |

## 짓기

.NET SDK 10.0.1xx가 있어야 한다. Android용은 `dotnet workload install android`와 Android SDK(플랫폼 36 · 빌드 도구 36.0.0)가 더 든다.

```bash
dotnet test tests/Km.Tests
```

```bash
dotnet run --project src/Km.Desktop
```

```bash
dotnet build src/Km.Android -c Release
```

| 자리 | 내용 |
|---|---|
| `src/Km.Ui` | 화면. Android용과 PC용이 같이 쓴다. |
| `src/Km.Android` | Android용 껍데기 |
| `src/Km.Desktop` | PC용 껍데기. 같은 화면을 폰 크기의 창으로 띄운다. |
| `src/Km.PlayerStub` | P4의 받는 쪽 흉내. Unity Player가 Android용으로 지어지면 지운다. |
| `tests/Km.Tests` | 화면을 띄우지 않고 화면의 동작을 확인하는 시험 |
| `vendor/` | 원래 저장소에서 손으로 옮긴 도메인의 사본. 여기서 고치지 않는다. |
| `signing/` | 시험용 서명 키 |
