# 작업 규칙

KED 모바일(폰 · 태블릿 편집 앱)의 저장소다. 새 세션은 먼저 `README.md`, `docs/DECISIONS.md`, `docs/PREP-PLAN.md`,
`docs/build/README.md`(본 제작의 지금)를 읽는다. 제작 준비의 기록은 `docs/prep/`에 있다.

## 지킬 것

- **브랜치는 `dev`다.** 거기에 바로 작업하고 푸시한다. 풀 리퀘스트는 소유자가 청할 때만 만든다.
- **정한 것은 바꾸지 않는다.** `docs/PLAN.md`의 M1~M12, `docs/PLATFORM.md`의 S1~S14, `docs/DECISIONS.md`의 D와
  `docs/screen-review/original/Q1-00.html` 5절의 채택 셋이다. 바꿔야 할 까닭이 보이면 바꾸지 말고 까닭을 적어 알린다.
- **해 본 것과 해 보지 않은 것을 나눠 적는다.** 여기서 지어 본 것, 화면 없이 시험한 것, 폰에서 본 것은 서로 다르다.
  폰에서 본 것은 소유자가 적어 보낸 것뿐이다.
- **단계가 끝나면 `docs/build/`에 적는다.** 한 일, 해 본 것과 해 보지 않은 것, 소유자가 할 일.
- **들여온 도메인(`vendor/`)은 고치지 않는다.** 원래 저장소가 주인이다. 고칠 것이 있으면 원래 저장소에서 고치고 다시
  들인다. 사본마다 `vendoring.md`에 원본 커밋 · 반입일 · 범위를 적는다.
- **공개 저장소다.** 비밀값, 사람의 이름이나 연락처, 서버 저장소(비공개)의 안쪽을 넣지 않는다.
  `signing/`의 키는 시험용으로 일부러 공개한 것이고 배포에 쓰지 않는다.
- **문서의 글투.** 한다체로 짧게 쓴다. 정한 것 · 제안 · 미정을 밝힌다.

## 코드

- PC 툴과 같은 규칙이다. `Nullable` · `TreatWarningsAsErrors` · `LangVersion latest`, 패키지 판은
  `Directory.Packages.props` 한곳에서. MVVM 라이브러리는 쓰지 않는다.
- 화면은 `src/Km.Ui`에 두고 껍데기(`Km.Android` · `Km.Desktop`)에는 그 기기에서만 되는 것만 둔다.
- 화면을 모르는 것(글, 기록, 저장)은 화면과 떼어 두고 `tests/Km.Tests`에서 시험한다.
- 푸시 전에 `dotnet test tests/Km.Tests`와 `dotnet build src/Km.Android -c Release`를 돌린다.
- 폰에서만 드러나는 일은 Claude가 볼 수 없다. 앱이 스스로 적어 두고(멈춘 까닭, 시험의 기록) 소유자가 복사해 보낼 수
  있게 짓는다.

## 화면 시안

`docs/screen-review/`에 있다. `original/`은 고치지 않는다. 수정본은 `rev1/`처럼 따로 두고 `README.md`에 결과를 적는다.
지금 볼 대본 시안은 `rev2/Q1-01.html`이다. `rev1/Q1-02.html`을 고치면 `tools/embed-q102.py`를 돌려 대본 시안들 안의 사본을 맞춘다.
