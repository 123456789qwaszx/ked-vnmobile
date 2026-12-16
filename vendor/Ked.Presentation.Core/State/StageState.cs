using System;
using System.Collections.Generic;

namespace Ked.Presentation.Core
{
    /// <summary>
    /// 리듀서가 접는 커맨드 하나. 이름 + 문자열 인자 + 출처.
    /// 런타임은 Yarn에서, 저작 도구는 발행된 출력에서 만든다 
    /// </summary>
    public readonly struct StageCommand
    {
        public readonly string Name;
        public readonly IReadOnlyList<string> Args;

        /// <summary>어디서 온 커맨드인가 (파일:행). Unhandled 보고에 그대로 실린다.</summary>
        public readonly string Source;

        public StageCommand(string name, IReadOnlyList<string> args, string source = null)
        {
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Args = args ?? Array.Empty<string>();
            Source = source;
        }

        /// <summary>인자가 없거나 빈 문자열이면 fallback. yarn의 생략 인자가 이 모양으로 온다.</summary>
        public string Arg(int index, string fallback = null)
            => index >= 0 && index < Args.Count && !string.IsNullOrEmpty(Args[index])
                ? Args[index]
                : fallback;

        public override string ToString()
            => $"<<{Name} {string.Join(" ", Args)}>>{(Source != null ? $" @ {Source}" : "")}";
    }

    /// 접지 못한 커맨드의 기록. 조용히 버리지 않음.
    /// 이 목록이 "아직 마이그레이션 끝나지 않은 작업 목록".
    public readonly struct UnhandledCommand
    {
        public readonly StageCommand Command;
        public readonly string Reason;

        public UnhandledCommand(in StageCommand command, string reason)
        {
            Command = command;
            Reason = reason;
        }

        public override string ToString() => $"{Command} — {Reason}";
    }

    // 슬롯 리그의 구조 부착 상태 — 어느 무대에 섰나. 스폰 때 한 번 정해진다 —
    // 리그는 무대를 옮기지 않는다(char_to는 2026-11-06에 걷었다. 다른 무대에 서려면 fade_out 뒤 새 slot).
    // 무대 키는 게임 데이터라 문자열로 담는다(어떤 무대가 있는지는 호스트가 정한다).
    // 층은 없다(2026-12-02 — docs/PLAN_slot-depth.md): 깊이는 슬롯마다의 숫자이고(StageState.GetSlotDepth) 여기 담지 않는다.
    public readonly struct SlotAttachment
    {
        public readonly string StageKey;

        public SlotAttachment(string stageKey)
        {
            string stage = (stageKey ?? "").Trim().ToLowerInvariant();

            StageKey = stage.Length == 0 ? StageRoles.MainStageKey : stage;
        }

        public override string ToString() => StageKey;
    }

    /// <summary>
    /// 무대 확정 상태 - 커맨드 열을 접은 결과이자 정지 프레임의 데이터.
    ///
    /// 축: 노드 트리(좌표) - 가시성(alpha) - 샷 의도 - 슬롯 부착(구조) - 배역/별칭 - Unhandled.
    /// 배경/박스/이펙트 축은 아직 없다 - 그 커맨드가 오면 Unhandled에 남음.
    /// </summary>
    public sealed class StageState
    {
        public RectNodeTree Nodes { get; }

        public ShotIntentState Shot { get; set; }

        private readonly Dictionary<string, float> _alphas;
        private readonly Dictionary<string, SlotAttachment> _attachments;

        // 깊이 축: 슬롯마다 깊이 숫자 하나(level 눈금 — DepthLevelLabels). 샷처럼 의도다 —
        // 크기 · 카메라 반응 · 그리는 차례는 이 숫자에서 풀린다(docs/PLAN_slot-depth.md D1).
        private readonly Dictionary<string, float> _depthBySlot;

        private readonly List<UnhandledCommand> _unhandled;

        /// <summary>스폰된 슬롯의 존재 기록. 리그 노드 키의 prefix가 된다.</summary>
        private readonly HashSet<string> _slots;

        // 배역 축: cast가 캐릭터를 슬롯에 앉힌다. 커맨드 대상 해석에 필요한
        // "누가 어느 슬롯인가"만 담는다.
        private readonly Dictionary<string, string> _slotByCharacter;
        private readonly Dictionary<string, string> _characterBySlot;

        // 별칭 축: actor가 "@3" 같은 기호를 캐릭터/슬롯 키에 잇는다.
        private readonly Dictionary<string, string> _aliases;

        // 초상 축: pose가 슬롯의 현재 변형을 정한다. 표정은 상태가 아니다 —
        // 런타임 CastBinding도 변형만 들고, 표정은 커맨드마다 인자로 온다.
        private readonly Dictionary<string, string> _variantBySlot;

        // 컷인 축: 덮는 무대마다 컷인 끝 상태(열림/닫힘 · 판 · 자리 · 배율). 창 모션의 도중은 접지 않는다(docs/PLAN_cutin.md §6).
        private readonly Dictionary<string, CutInState> _cutIns;

        // 그림 팝업 축: 덮는 무대마다 팝업 끝 상태(열림/닫힘 · 그림 · 자리 · 배율). 페이드 도중은 접지 않는다(docs/PLAN_popup.md §7).
        private readonly Dictionary<string, PopupState> _popups;

        // 이모지 축: 슬롯마다 서 있는 이모지의 이름(세운 순서). 이모지는 슬롯에 딸린 것이다 —
        // 슬롯이 다시 서면 함께 사라진다. 노드는 접지 않는다(docs/PLAN_emoji.md §4의 2-7): 과제 2의 이모지는
        // 정의의 값 그대로 서 있을 뿐이고, 움직임의 끝값은 과제 3에서 접는다.
        private readonly Dictionary<string, List<string>> _emojisBySlot;

        public IReadOnlyList<UnhandledCommand> Unhandled => _unhandled;

        /// <summary>무대 키 → 컷인 끝 상태. 한 번도 열지 않은 무대는 없다.</summary>
        public IReadOnlyDictionary<string, CutInState> CutIns => _cutIns;

        /// <summary>무대 키 → 그림 팝업 끝 상태. 한 번도 열지 않은 무대는 없다.</summary>
        public IReadOnlyDictionary<string, PopupState> Popups => _popups;

        public IReadOnlyCollection<string> Slots => _slots;

        public StageState(RectSpace rootSpace)
        {
            Nodes = new RectNodeTree(rootSpace);
            Shot = ShotIntentState.Default;

            _alphas = new Dictionary<string, float>(StringComparer.Ordinal);
            _attachments = new Dictionary<string, SlotAttachment>(StringComparer.Ordinal);
            _depthBySlot = new Dictionary<string, float>(StringComparer.Ordinal);
            _unhandled = new List<UnhandledCommand>();
            _slots = new HashSet<string>(StringComparer.Ordinal);
            _slotByCharacter = new Dictionary<string, string>(StringComparer.Ordinal);
            _characterBySlot = new Dictionary<string, string>(StringComparer.Ordinal);
            _aliases = new Dictionary<string, string>(StringComparer.Ordinal);
            _variantBySlot = new Dictionary<string, string>(StringComparer.Ordinal);
            _cutIns = new Dictionary<string, CutInState>(StringComparer.Ordinal);
            _popups = new Dictionary<string, PopupState>(StringComparer.Ordinal);
            _emojisBySlot = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        }

        private StageState(StageState source)
        {
            Nodes = source.Nodes.Clone();
            Shot = source.Shot;

            _alphas = new Dictionary<string, float>(source._alphas, StringComparer.Ordinal);
            _attachments = new Dictionary<string, SlotAttachment>(source._attachments, StringComparer.Ordinal);
            _depthBySlot = new Dictionary<string, float>(source._depthBySlot, StringComparer.Ordinal);
            _unhandled = new List<UnhandledCommand>(source._unhandled);
            _slots = new HashSet<string>(source._slots, StringComparer.Ordinal);
            _slotByCharacter = new Dictionary<string, string>(source._slotByCharacter, StringComparer.Ordinal);
            _characterBySlot = new Dictionary<string, string>(source._characterBySlot, StringComparer.Ordinal);
            _aliases = new Dictionary<string, string>(source._aliases, StringComparer.Ordinal);
            _variantBySlot = new Dictionary<string, string>(source._variantBySlot, StringComparer.Ordinal);
            _cutIns = new Dictionary<string, CutInState>(source._cutIns, StringComparer.Ordinal);
            _popups = new Dictionary<string, PopupState>(source._popups, StringComparer.Ordinal);

            _emojisBySlot = new Dictionary<string, List<string>>(StringComparer.Ordinal);

            foreach (KeyValuePair<string, List<string>> pair in source._emojisBySlot)
                _emojisBySlot[pair.Key] = new List<string>(pair.Value);
        }

        // ── 이모지 ───────────────────────────────────────────────────

        private static readonly IReadOnlyList<string> NoEmojis = Array.Empty<string>();

        /// <summary>슬롯에 서 있는 이모지의 이름들 — 세운 순서. 없으면 빈 목록.</summary>
        public IReadOnlyList<string> EmojisOf(string slotKey)
            => slotKey != null && _emojisBySlot.TryGetValue(slotKey, out List<string> names) ? names : NoEmojis;

        public bool HasEmoji(string slotKey, string emojiName)
            => slotKey != null && _emojisBySlot.TryGetValue(slotKey, out List<string> names) && names.Contains(emojiName);

        /// <summary>emoji — 슬롯에 이모지를 세운다. 같은 이름이 서 있으면 새로 선 것으로 친다(맨 뒤로).</summary>
        public void AddEmoji(string slotKey, string emojiName)
        {
            if (string.IsNullOrEmpty(slotKey))
                throw new ArgumentException("슬롯 키가 비어 있다.", nameof(slotKey));

            if (string.IsNullOrEmpty(emojiName))
                throw new ArgumentException("이모지 이름이 비어 있다.", nameof(emojiName));

            if (!_emojisBySlot.TryGetValue(slotKey, out List<string> names))
            {
                names = new List<string>();
                _emojisBySlot[slotKey] = names;
            }

            names.Remove(emojiName);
            names.Add(emojiName);
        }

        /// <summary>emoji_off — 이름 하나를 내린다. 서 있지 않았으면 false.</summary>
        public bool RemoveEmoji(string slotKey, string emojiName)
        {
            if (slotKey == null || !_emojisBySlot.TryGetValue(slotKey, out List<string> names))
                return false;

            bool removed = names.Remove(emojiName);

            if (names.Count == 0)
                _emojisBySlot.Remove(slotKey);

            return removed;
        }

        /// <summary>슬롯의 이모지를 전부 내린다 — 이름 없는 emoji_off, 그리고 슬롯의 재선언.</summary>
        public void ClearEmojis(string slotKey)
        {
            if (slotKey != null)
                _emojisBySlot.Remove(slotKey);
        }

        // ── 컷인 ─────────────────────────────────────────────────────

        public bool TryGetCutIn(string stageKey, out CutInState cutIn)
            => _cutIns.TryGetValue(stageKey ?? "", out cutIn);

        public void SetCutIn(string stageKey, in CutInState cutIn)
        {
            if (string.IsNullOrEmpty(stageKey))
                throw new ArgumentException("무대 키가 비어 있다.", nameof(stageKey));

            _cutIns[stageKey] = cutIn;
        }

        // ── 그림 팝업 ────────────────────────────────────────────────

        public bool TryGetPopup(string stageKey, out PopupState popup)
            => _popups.TryGetValue(stageKey ?? "", out popup);

        public void SetPopup(string stageKey, in PopupState popup)
        {
            if (string.IsNullOrEmpty(stageKey))
                throw new ArgumentException("무대 키가 비어 있다.", nameof(stageKey));

            _popups[stageKey] = popup;
        }

        /// <summary>깊은 복제. 리듀서의 순수성(원본 불변)이 이것 위에 선다.</summary>
        public StageState Clone() => new(this);

        // ── 슬롯 ─────────────────────────────────────────────────────

        /// <summary>슬롯 리그의 노드 키. 예: ("c1", "CharSlot_Track") → "c1/CharSlot_Track".</summary>
        public static string NodeKeyOf(string slotKey, string nodeId) => $"{slotKey}/{nodeId}";

        public bool HasSlot(string slotKey) => slotKey != null && _slots.Contains(slotKey);

        public void RegisterSlot(string slotKey)
        {
            if (string.IsNullOrEmpty(slotKey))
                throw new ArgumentException("슬롯 키가 비어 있다.", nameof(slotKey));

            _slots.Add(slotKey);
        }

        /// <summary>
        /// 슬롯을 통째로 걷는다 — 리그의 노드 · 보임 · 부착 · 깊이 · 배역 · 이모지. 덮는 화면을 닫을 때 그 안의 슬롯이 이렇게 사라진다
        /// (런타임은 리그를 부순다 — docs/PLAN_overlay-screens.md D6). 없는 슬롯이면 false.
        /// </summary>
        public bool RemoveSlot(string slotKey)
        {
            if (!HasSlot(slotKey))
                return false;

            string prefix = slotKey + "/";

            List<string> alphaKeys = new();

            foreach (string nodeKey in _alphas.Keys)
            {
                if (nodeKey.StartsWith(prefix, StringComparison.Ordinal))
                    alphaKeys.Add(nodeKey);
            }

            for (int i = 0; i < alphaKeys.Count; i++)
                _alphas.Remove(alphaKeys[i]);

            Nodes.RemoveWithPrefix(prefix);

            ClearCast(slotKey);
            ClearEmojis(slotKey);

            _attachments.Remove(slotKey);
            _depthBySlot.Remove(slotKey);
            _slots.Remove(slotKey);

            return true;
        }

        /// <summary>그 자리(무대 키 · 덮는 화면의 이름)에 선 슬롯들. 키 순.</summary>
        public List<string> SlotsOn(string stageKey)
        {
            List<string> slots = new();

            foreach (KeyValuePair<string, SlotAttachment> pair in _attachments)
            {
                if (string.Equals(pair.Value.StageKey, stageKey, StringComparison.Ordinal))
                    slots.Add(pair.Key);
            }

            slots.Sort(StringComparer.Ordinal);
            return slots;
        }

        // ── 배역·별칭 ────────────────────────────────────────────────

        /// <summary>cast — 캐릭터를 슬롯에 앉힌다. 재배역은 이전 관계를 정리하고 갈아탄다.</summary>
        public void SetCast(string slotKey, string characterKey)
        {
            if (string.IsNullOrEmpty(slotKey))
                throw new ArgumentException("슬롯 키가 비어 있다.", nameof(slotKey));

            if (string.IsNullOrEmpty(characterKey))
                throw new ArgumentException("캐릭터 키가 비어 있다.", nameof(characterKey));

            // 슬롯 재사용과 캐릭터 이동 양쪽을 정리해야 두 맵이 어긋나지 않는다.
            if (_characterBySlot.TryGetValue(slotKey, out string previousCharacter))
                _slotByCharacter.Remove(previousCharacter);

            if (_slotByCharacter.TryGetValue(characterKey, out string previousSlot))
                _characterBySlot.Remove(previousSlot);

            _characterBySlot[slotKey] = characterKey;
            _slotByCharacter[characterKey] = slotKey;

            // 재배역은 변형을 비운다 — 런타임 CastRegistry.CastCharRig이 새 바인딩을
            // 빈 변형으로 만드는 것과 같다. 뒤따르는 pose가 다시 채운다.
            _variantBySlot.Remove(slotKey);
        }

        /// <summary>
        /// 슬롯의 배역을 푼다 — 런타임 CastRegistry.UncastCharRig과 같다(두 맵과 변형을 함께 비운다).
        /// 배경 스폰이 배역 있는 슬롯을 덮을 때 쓴다(StageReducer.Background.cs).
        /// </summary>
        public bool ClearCast(string slotKey)
        {
            if (slotKey == null || !_characterBySlot.TryGetValue(slotKey, out string characterKey))
                return false;

            _characterBySlot.Remove(slotKey);
            _slotByCharacter.Remove(characterKey);
            _variantBySlot.Remove(slotKey);
            return true;
        }

        /// <summary>pose — 슬롯의 현재 초상 변형. 빈 값이면 기본 변형으로 되돌린다.</summary>
        public void SetVariant(string slotKey, string variantKey)
        {
            if (string.IsNullOrEmpty(slotKey))
                throw new ArgumentException("슬롯 키가 비어 있다.", nameof(slotKey));

            if (string.IsNullOrEmpty(variantKey))
                _variantBySlot.Remove(slotKey);
            else
                _variantBySlot[slotKey] = variantKey;
        }

        /// <summary>슬롯의 현재 변형. 없으면 빈 문자열 — 조회 쪽이 기본 변형으로 물러선다.</summary>
        public string GetVariant(string slotKey)
            => slotKey != null && _variantBySlot.TryGetValue(slotKey, out string variantKey)
                ? variantKey
                : "";

        /// <summary>actor — 별칭 기호("@3")를 캐릭터/슬롯 키에 잇는다.</summary>
        public void SetAlias(string aliasSymbol, string roleKey)
        {
            if (string.IsNullOrEmpty(aliasSymbol))
                throw new ArgumentException("별칭 기호가 비어 있다.", nameof(aliasSymbol));

            if (string.IsNullOrEmpty(roleKey))
                throw new ArgumentException("별칭 대상이 비어 있다.", nameof(roleKey));

            _aliases[aliasSymbol] = roleKey;
        }

        /// <summary>슬롯에 앉은 캐릭터 키. 배역이 없으면 false.</summary>
        public bool TryGetCharacter(string slotKey, out string characterKey)
        {
            if (slotKey != null)
                return _characterBySlot.TryGetValue(slotKey, out characterKey);

            characterKey = null;
            return false;
        }

        /// <summary>
        /// 커맨드 대상 키 → 슬롯 키.
        ///
        /// 해석 순서(런타임 CharacterRigResolver.ResolveSlotKey와 같다): 별칭을 풀고 →
        /// 캐릭터 키인가(배역 맵) → 슬롯 키인가. 이걸로 "@3"·"parkeunseol"·"c1"이 모두 풀린다.
        /// 한 키가 슬롯 키이면서 캐스팅된 캐릭터 키이면 **캐릭터 쪽**이 이긴다 — 런타임이 그렇다.
        /// </summary>
        public bool TryResolveSlot(string roleKey, out string slotKey)
        {
            slotKey = null;

            if (string.IsNullOrEmpty(roleKey))
                return false;

            if (_aliases.TryGetValue(roleKey, out string aliased))
                roleKey = aliased;

            if (_slotByCharacter.TryGetValue(roleKey, out string bySlot) && _slots.Contains(bySlot))
            {
                slotKey = bySlot;
                return true;
            }

            if (_slots.Contains(roleKey))
            {
                slotKey = roleKey;
                return true;
            }

            return false;
        }

        // ── 가시성 축 ────────────────────────────────────────────────

        // 기록이 없으면 1(보임).
        public float GetAlpha(string nodeKey)
            => nodeKey != null && _alphas.TryGetValue(nodeKey, out float alpha) ? alpha : 1f;

        public void SetAlpha(string nodeKey, float alpha)
        {
            if (string.IsNullOrEmpty(nodeKey))
                throw new ArgumentException("노드 키가 비어 있다.", nameof(nodeKey));

            _alphas[nodeKey] = alpha;
        }

        // ── 구조 축 ──────────────────────────────────────────────────

        public bool TryGetAttachment(string slotKey, out SlotAttachment attachment)
        {
            if (slotKey != null)
                return _attachments.TryGetValue(slotKey, out attachment);

            attachment = default;
            return false;
        }

        /// <summary>스폰된 슬롯의 부착. SpawnSlot이 언제나 남기므로, 없으면 폴드 배선의 잘못이다.</summary>
        public SlotAttachment GetAttachment(string slotKey)
            => _attachments.TryGetValue(slotKey, out SlotAttachment attachment)
                ? attachment
                : throw new InvalidOperationException($"슬롯 '{slotKey}'의 부착이 없다 — 스폰(SpawnSlot)을 거치지 않은 슬롯이다.");

        public void SetAttachment(string slotKey, in SlotAttachment attachment)
        {
            if (string.IsNullOrEmpty(slotKey))
                throw new ArgumentException("슬롯 키가 비어 있다.", nameof(slotKey));

            _attachments[slotKey] = attachment;
        }

        /// <summary>
        /// 슬롯의 깊이(level 눈금). 스폰이 기본값을 남기고(인물 mid · 배경 far) depth 커맨드가 바꾼다.
        /// 스폰을 거치지 않은 슬롯이면 폴드 배선의 잘못이다.
        /// </summary>
        public float GetSlotDepth(string slotKey)
            => _depthBySlot.TryGetValue(slotKey, out float level)
                ? level
                : throw new InvalidOperationException($"슬롯 '{slotKey}'의 깊이가 없다 — 스폰(SpawnSlot)을 거치지 않은 슬롯이다.");

        public void SetSlotDepth(string slotKey, float level)
        {
            if (string.IsNullOrEmpty(slotKey))
                throw new ArgumentException("슬롯 키가 비어 있다.", nameof(slotKey));

            _depthBySlot[slotKey] = level;
        }

        /// <summary>리그가 하나라도 선 무대 키. 순서는 사전순(결정적).</summary>
        public List<string> AttachedStages()
        {
            SortedSet<string> stages = new(StringComparer.Ordinal);

            foreach (SlotAttachment attachment in _attachments.Values)
                stages.Add(attachment.StageKey);

            return new List<string>(stages);
        }


        // ── 타깃 라우팅 ────────────────────────────────────────────

        /// <summary>
        /// 목표 계산 출력을 상태에 접는다. 트랜스폼은 트리로, alpha는 가시성 축으로.
        /// 타깃이 흐르는 세 갈래 중 "상태 폴드"가 여기다.
        /// </summary>
        public void Apply(in NodeTarget target)
        {
            if (target.Kind == NodeTargetKind.CanvasAlpha)
            {
                SetAlpha(target.NodeKey, target.Value.X);
                return;
            }

            target.ApplyTo(Nodes);
        }

        // ── Unhandled ────────────────────────────────────────────────

        public void AddUnhandled(in StageCommand command, string reason)
            => _unhandled.Add(new UnhandledCommand(command, reason));
    }
}