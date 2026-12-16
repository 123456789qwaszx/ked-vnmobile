# KED 모바일

KED 비주얼 노벨 제작 도구의 폰 · 태블릿 편집 앱이다. Android가 먼저다.
제작 준비(돌려 봐야 아는 것 셋)는 2026-12-17에 끝났고 지금은 **본 제작**이다. 단계와 지금의 상태는 [`docs/build/`](docs/build/)에 있다.

| 문서 | 내용 |
|---|---|
| [`docs/PLAN.md`](docs/PLAN.md) | 폰 앱의 범위와 구조 (M1~M12) |
| [`docs/PLATFORM.md`](docs/PLATFORM.md) | 서버 · 계정 · 동기화 (S1~S14). 런처 저장소에 있는 정본의 사본이다. |
| [`docs/PREP-PLAN.md`](docs/PREP-PLAN.md) | 제작 준비의 회차 (P0~P5) |
| [`docs/DECISIONS.md`](docs/DECISIONS.md) | 이 저장소에서 정한 것과 까닭 |
| [`docs/build/`](docs/build/) | 본 제작의 단계와 지금의 상태. 폰에서 볼 것은 [`CHECK.md`](docs/build/CHECK.md), 남은 결정은 [`NEXT.md`](docs/build/NEXT.md) |
| [`docs/prep/`](docs/prep/) | 제작 준비의 회차 기록 (P0~P5) |
| [`docs/screen-review/`](docs/screen-review/) | 화면 시안과 그 수정본, 통과 기준의 결과 |

## 폰에 깔기

`dev`에 푸시하면 GitHub가 설치 파일을 지어 [릴리스](../../releases)에 올린다. 폰에서 가장 위의 시험판을 열어
`.apk`를 받아 깐다. 앞의 시험판 위에 덮어 깔린다. 처음 깔 때는 폰이 "출처를 알 수 없는 앱"을 허용하겠느냐고 묻는다.

시험용 키로 서명한 것이라 다른 사람에게 주는 용도가 아니다([`docs/DECISIONS.md`](docs/DECISIONS.md) D3).

## 지금 들어 있는 것

| 화면 | 내용 |
|---|---|
| 프로젝트 목록 | 첫 화면. 기기에 있는 프로젝트, 「이어서 쓰기」, 견본 받기. 아래 메뉴는 프로젝트 · 마켓 · 보관함 · 계정. |
| 프로젝트 홈과 아래 메뉴 | 대본 · 연출 · 배정 · 재료. 뒤로 가기는 메뉴의 화면 → 홈 → 목록. |
| 대본 | 줄마다 칸, Enter로 새 줄, 키보드 위의 화자 띠, 전체 화면 목차, 쓰던 곳, 멈추면 저장 · 줄을 떠나면 합치기, 연출 점과 딱지. |
| 연출 | 줄 목록(종류별 수 · 다시 볼 것), 한 줄의 타임라인, 낱말에 연출 걸기, 지연과 길이, 박자 옮기기. |
| 배정 | 화자마다 인물, 장면마다 배경과 음악. 배정대로 연출 초안 넣기. |
| 재료 | 인물 · 그림 · 소리 보기, 폰의 파일에서 가져오기, 빼기(휴지통), 대본과 맞댄 검사. |
| 보관함 · 새 작품 | 작품의 원고와 재료를 보관함에 담고, 보관함의 원고와 재료로 새 작품을 만든다. 꾸러미 파일(.kedpack)을 들이고 내보낸다. |
| 계정 · 마켓 · 등록 | 서버의 주소를 적고 브라우저에서 로그인한다. 마켓에서 남이 등록한 원고와 재료를 찾아 보관함에 받고, 보관함의 꾸러미를 마켓에 등록한다. 서버가 떠 있어야 쓴다. |
| 넓은 화면 | 폭이 840 이상이면 두 기둥이다. 대본은 목차와, 연출은 줄 목록과 나란히 선다. |
| Player로 넘기기 | 대본의 ▶(그 줄부터 · 미리 보기)와 연출의 「이 시각 확인」. Player가 준비되기 전에는 받는 쪽 흉내 앱으로 넘긴다. |
| 시험 화면 | 목록 맨 아래의 「시험 화면」. 제작 준비 때의 P2 한글 입력 · P3 도메인 · P4 넘기기. |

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
