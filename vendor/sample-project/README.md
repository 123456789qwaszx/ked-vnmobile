# sample-project — 견본 프로젝트

플레이어(빌드한 실행 파일)와 유니티 에디터의 재생이 읽는 **유니티 바깥의 프로젝트 폴더**의 견본이다 — 예제 「모래 시장」 하나를 싣는다
(`docs/PLAN_player.md` §4 · §7.4).

```
sample-project/
  ked-project.json                   프로젝트 파일 — 이 폴더가 프로젝트임을 알린다
  .gitignore                         player.log · player-request.json · player.lock · *.tmp
  .gitattributes                     yarn · json은 줄 끝이 LF다(툴이 바이트의 지문을 적는다)
  stories/dune_bazaar/               예제 「모래 시장」의 이야기 폴더 — 아래 절
    dune_bazaar.vnproject.json · story/   Story Director의 원고
    exported/                        Director가 저장할 때마다 다시 쓴다(진행 JSON · 대사 층 yarn/)
    staging/                         Story Tools의 연출 층
  assets/                            그림 — 플레이어가 읽는다(사람이 넣는다 · docs/PLAN_player.md §5.2)
    backgrounds/<키>.png             배경 다섯
    portraits/<인물>/<옷>/<표정>.png  인물 일곱
    portraits/<인물>/character.json  인물의 설정 — 배율 · 자리(이모지의 자리도 여기에 적는다)
    emojis/<키>.png                  이모지 그림 28장(손으로 그린 것)
    cutin-panels/<키>.png            컷인 판 넷
    audio/<이름>.wav                 소리 넷 — 배경 음악 하나 · 효과음 셋(플레이어 0.3부터 읽는다)
  motions/                           Character Rig의 저작본 — 어휘 몸짓 · 이모지(cards). 이모지의 그림은 assets/emojis/에서 읽는다
    cards.game.json                  저장하면 game/motions.json · emojis.json을 다시 쓴다(자리 파일)
  game/                              플레이어가 읽는 자리 — 툴이 쓴다
    motions.json · emojis.json       어휘 몸짓(g01 ~ g16) · 이모지 23종 — motions/cards에서 낸다
    story/dune_bazaar/               예제의 진행 JSON · 게임용 Yarn(대사 + 연출)
  art-src/make_shapes.py             예제의 그림(도형)을 assets/에 내는 스크립트 — 인물 · 배경 · 컷인 판의 정본
  art-src/make_sounds.py             예제의 소리를 assets/audio/에 내는 스크립트 — 소리의 정본(파이썬 기본 도구만 · 같은 바이트가 나온다)
```

- 싣는 이야기는 「모래 시장」 하나다(2026-12-10 — 처음에 두었던 시험 대본 `realtest`는 걷었다. 원작 인물의 키를 쓰던 대본이라 그림이 없는 PC에서는 서지 않았다).
- 그림은 `assets/`에서 읽는다(플레이어 0.2부터). 그림 파일을 바꿔 저장하면 켜 둔 플레이어가 0.5초 안에 다시 읽고 지금 줄을 다시 튼다. 소리는 `assets/audio/`의 WAV다(플레이어 0.3부터) — 대본에는 `audio/<이름>`으로 적는다. 「모래 시장」은 시장의 배경 음악(`audio/bazaar_theme`)을 첫 줄에서 틀고, 장면이 바뀔 때(`audio/sfx_whoosh`) · 놀랄 때(`audio/sfx_surprise`) · 선택지가 뜨기 전에(`audio/sfx_chime`) 효과음을 낸다. 소리를 바꿔 저장해도 켜 둔 플레이어가 따라온다.
- 인물의 크기와 서는 자리는 `assets/portraits/<인물>/character.json`에 적는다(플레이어 0.2부터 — 꼴은 `docs/PLAN_player.md` §5.2). 없으면 배율 1 · 자리 0으로 선다. 고쳐 저장하면 켜 둔 플레이어가 따라온다.
- 재생하면 이 폴더에 `player.log`(플레이어의 기록 — 정보 · 경고 · 오류)가 생긴다. 켤 때마다 새로 쓴다. Git에는 올리지 않는다(`*.log`).
- 재생하는 동안 0.5초마다 `game/`과 `assets/`를 다시 훑는다 — 파일을 고치거나, 넣거나, 빼면 따라온다. 진행 JSON은 내용이 바뀌었을 때만 다시 싣는다.

### Player 0.6에서 타임라인 미리 보기

이 견본은 숫자 깊이 표기를 사용한다. Story Tools 0.3.0 이상에서 `stories/dune_bazaar/staging`을 열고 상회 천막 장면의 `line:db01_074`를 고른다. 아래 **타이밍 → 실시간 연결**을 누르고 0초와 0.8초 사이의 눈금을 끌어 본다. 기존 재생은 끝나며 시각 미리 보기에서는 소리와 저장이 꺼진다.

### 0.2의 프로젝트를 0.3으로

0.3은 소리를 프로젝트의 `assets/audio/`에서 읽는다(WAV만). 그림은 0.2와 같다 — 소리를 쓰지 않는 프로젝트는 `ked-project.json`의 `player`만 `"0.3"`으로 고치면 된다.
소리를 쓰면 `assets/audio/<이름>.wav`에 넣고 대본에 `audio/<이름>`으로 적는다(`bgm` · `sfx` · `voice`). ogg · mp3는 WAV로 바꿔 넣는다.

### 0.1의 프로젝트를 0.2로

플레이어 0.1은 그림을 플레이어 안에 구운 것에서 읽었고, 0.2는 프로젝트의 `assets/`에서만 읽는다. 0.1의 프로젝트(받아 둔 견본의 사본도)를 0.2로 틀면
그림이 나오지 않고 "`assets/` 폴더가 없다"는 알림이 한 줄 뜬다. 옮기는 도구는 없다 — 손으로 옮긴다.

1. 프로젝트에 `assets/`를 만들고 그 아래에 그림을 넣는다 — `backgrounds/<키>.png` · `portraits/<인물>/<옷>/<표정>.png` · `emojis/<키>.png` ·
   `cutin-panels/<키>.png` · `popups/<키>.png`. 키는 대본에 적은 이름 그대로다(`docs/PLAN_player.md` §5.2). 견본의 그림은 플레이어 0.2 곁의 `sample-project/assets/`에 있다 — 그대로 복사해도 된다.
2. 크기 · 자리를 맞춘 인물이 있으면 `assets/portraits/<인물>/character.json`을 적는다(없으면 배율 1 · 자리 0).
3. `ked-project.json`의 `player`를 `"0.2"`로 고친다 — 런처의 "새 판이 필요함"이 "맞음"이 된다.
4. Character Rig의 이모지 저작본은 그림을 `assets/emojis/`에서 읽는다(프로젝트 안이면) — 전의 `motions/art/` 같은 사본은 지워도 된다.

## 줄로 가기

플레이어가 이 폴더를 읽고 있을 때, 이 폴더 바로 아래에 `player-request.json`을 쓰면 그 줄로 간다(0.5초 안쪽).

```json
{ "line": "line:db01_044" }
```

- `{ "story": "dune_bazaar" }`는 그 이야기의 첫 챕터를 처음부터 튼다.
- 켤 때는 `--line <줄 ID>` · `--story <이야기>`로 같은 일을 한다.

## 세워 보기 (플레이어 0.5부터)

대본의 줄 없이 인물을 배경 앞에 세운다 — 인물의 배율 · 자리(`assets/portraits/<인물>/character.json`)를 맞출 때 쓴다. Story Assets의 「플레이어에 세워 보기」가 이 요청을 쓴다.

```json
{ "stand": { "character": "maru", "outfit": "a", "expression": "02", "background": "dune_day", "beside": { "character": "dain" } } }
```

- 옷 · 표정을 적지 않으면 `a` · `01`, 그 그림이 없으면 첫 옷 · 첫 표정이다(「모래 시장」의 인물은 표정이 `02`부터다). `beside`는 곁에 세울 인물 — 키를 견준다.
- 세워 둔 동안 `character.json`이나 그림을 고쳐 저장하면 다시 선다. 세워 보기는 이어하기 저장을 덮지 않는다.
- 켤 때는 `--stand maru:a:02 --background dune_day --beside dain`.

## 예제 — 모래 시장 (`game/story/dune_bazaar`)

실제로 연출을 붙여 본 이야기 한 편을 재구성한 것이다(2026-12-10 — `docs/PLAN_player.md` D11). 글은 새로 썼고, 연출(몸짓 · 카메라 · 컷인 · 덮는 화면)은 붙여 본 그대로이며, 그림은 간단한 도형이다.

| | |
|---|---|
| 챕터 | `dune_bazaar_01` 「모래 시장 1편」 — 장면 넷(`bazaar` · `camp` · `tunnel` · `camp_2`), 에피소드 여덟, 대사 88줄 + 들름 4줄 |
| 갈림 | `camp_02` 끝의 선택지 둘(첫째가 스탯 `trust` +1) → 둘 다 `camp_03`으로 |
| 들름 | `tunnel_01` 가운데의 `dune_bazaar_01_tunnel_aside`(조건 없음) · `camp_2_02` 끝의 `dune_bazaar_01_camp_2_tip`(`trust >= 1`일 때만) |
| 몸짓 | `game/motions.json`(g01 ~ g16) |
| 그림 | 인물 일곱(`maru` · `dain` · `seori` · `guard_white` · `raider_f` · `raider_m` · `traveler`) · 배경 다섯 · 컷인 판 넷 — `art-src/make_shapes.py`가 `assets/`에 낸다 |

- **이모지는 23종이다**(2026-12-11). 연출 카드의 감정 아이콘 22종(`angry` · `attention` · `awkward` · `exclamation` · `flower` · `flurry` · `talk` · `idea` · `love` · `music` · `question` · `resentful` · `shock` · `shy` · `sigh` · `sleepy` · `speechless` · `star` · `sweaty` · `symbol` · `think` · `vexation`)과 `twinkle`. 정의는 `motions/cards.motion-authoring.json`(Character Rig로 연다 — 움직임은 원본에서 잰 카드의 것, 그림은 직접 그린 `Assets/Samples/Content/Art/Emoji`의 것)이고, 저장하면 `game/emojis.json`이 다시 쓰인다. 그림은 `assets/emojis/<이름>.png`다 — 정의의 그림 파일 이름과 같아야 한다. 주석으로 남겨 두었던 이모지 줄 26곳은 되살렸다(`st add`).
- 화면 번쩍임은 견본에 있는 프리셋으로 바꿔 적었다(`hit` · `soft`).
- 줄 ID는 `line:db01_001` ~ `line:db01_088`(차례대로), 들름은 `line:db01_a01` · `a02` · `b01` · `b02`.

줄로 가기를 확인하는 줄(`--line <줄 ID>` 또는 요청 파일):

| 줄 | 닿는 길 | 기대 |
|---|---|---|
| `line:db01_008` | 장면의 첫 에피소드 가운데 | 시장 거리, 다인의 긴 대사에 선다 |
| `line:db01_018` | 장면 안의 자동 간선 하나를 지난다(`bazaar_01` → `bazaar_02`) | 마루의 「아하!」에 선다 |
| `line:db01_044` | 자동 간선과 선택지 간선을 지난다(`camp_01` → `camp_02` → `camp_03`) | 선택지를 묻지 않고 서리의 「그 설마야」에 선다 |
| `line:db01_a02` | 조건 없는 들름 안 | 굴, 다인의 「수레는 못 지나가겠군요」에 선다 |
| `line:db01_058` | 들름을 지난 뒤의 줄 | 굴, 약탈자 둘이 선 서리의 대사에 선다 |
| `line:db01_b02` | 조건이 붙은 들름 안(`trust >= 1`) | 캠프(둘째), 마루의 「뭐라고? 그걸 왜 이제 말해!」에 선다 — 줄로 가기는 미리 보기라 그 줄에 닿는 데 필요한 조건만 맞은 것으로 치고 연다(스탯 `trust`는 0 그대로다. `player.log`에 무엇을 열었는지 남는다 — `docs/PLAN_player.md` §5.3) |

### 이야기 폴더 — 툴로 여는 법 (`stories/dune_bazaar`)

`game/story/dune_bazaar`의 대본은 **대사 층(`exported/yarn`)과 연출 층(`staging`)을 합친 것**이다. 손으로 고치지 않는다.

| 툴 | 여는 것 | 하는 일 |
|---|---|---|
| Story Director | `stories/dune_bazaar/dune_bazaar.vnproject.json` | 대사 · 갈림을 고친다. 저장하면 `exported/`를 다시 쓰고, 진행 JSON을 `game/story/dune_bazaar`로 보낸 뒤 연출 층과 합치기를 부른다 |
| Story Tools | `stories/dune_bazaar/staging`(폴더) | 연출을 고친다. 고칠 때마다 대사 층과 합쳐 `game/story/dune_bazaar`에 쓴다 |
| Character Rig | `motions/cards.motion-authoring.json` | 몸짓 · 이모지를 고친다. 저장하면 `game/motions.json` · `game/emojis.json`을 다시 쓴다(`cards.game.json`) |
| 명령줄 | `st compose sample-project/stories/dune_bazaar/staging` | 합치기만 한 번 돌린다 |

- **자리를 적은 설정 파일이 없다**(2026-12-11 — `staging/compose.json` · `runtime.target.json`을 걷었다). 툴은 위로 올라가며 `ked-project.json`을 찾아 자리를 스스로 안다 — 이야기 `stories/<이야기>`의 게임 폴더는 `game/story/<이야기>`다. PC마다 정할 것이 없다(`docs/PLAN_player.md` §4 · §6).
- **yarn · json은 줄 끝이 LF다**(`.gitattributes`). 툴은 마지막으로 쓴 파일의 지문(바이트)을 적어 둔다 — 받는 PC마다 줄 끝이 달라지면 고치지 않았는데도 고친 것으로 보인다.
- 원고의 짜임: 에피소드 여덟 · 선택지 간선 둘(`camp_02` → `camp_03`) · 스탯 `trust` · 조건 「trust 1 이상」 · 분기 카드 둘(`dune_bazaar_01_tunnel_aside` — 조건 없음, `dune_bazaar_01_camp_2_tip` — 조건 있음).
- 들름(`<<detour>>`)은 대사 층에서 그 줄 바로 앞에 선다. 연출 층에서는 들름과 그 줄 사이에 그 줄의 명령이 있다.
- 원고 · `exported/` · 지문(`exported/.delivered.json` · `staging/.composed.json`)은 툴이 적은 그대로 올린다(12-10에 Director와 Story Tools로 열어 저장한 것이다). 스탯의 표시 이름은 Director에 없어 키(`trust`)가 그대로 보인다.

## 읽히는 법

| | |
|---|---|
| 유니티 에디터 | 씬 `PresentationSample`의 `[VNAppBootstrap]` → **Project Folder** 칸에 `sample-project`를 적고 재생한다. 칸을 비우면 전과 같다(`Assets/Dialogue`) |
| 빌드한 플레이어 | `KedPlayer.exe --project <이 폴더의 절대 경로>` — PowerShell에서는 `.\KedPlayer.exe --project "<절대 경로>"` |
| 릴리스의 플레이어 | 묶음에 이 폴더가 실행 파일 곁에 함께 든다(`art-src/`와 PC마다의 파일은 빼고) — `KedPlayer.exe`를 인자 없이 켜면 곁의 것을 튼다. 고쳐 볼 사본은 런처의 「견본 받기」로 다른 자리에 만든다(깐 폴더 안의 것은 판을 갈 때 잃는다) |
