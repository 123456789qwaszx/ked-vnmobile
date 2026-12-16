using System;
using System.Collections.Generic;

namespace Ked.Presentation.Core
{
    // ─────────────────────────────────────────────────────────────────────────────
    // 구운 대본 — 재생 전에 대본 원문(.yarn)을 읽어 둔 표다(docs/PLAN_runtime-owns-script.md).
    //
    //   ScriptBook            대본 폴더 하나의 에피소드 전부
    //   └ EpisodeScript       에피소드 하나(노드 하나) — 곧은 칸의 목록
    //      └ EpisodeStep      칸 — 줄 · 바로 실행하는 명령 · 들름
    //         └ EpisodeLine   줄 — ID · 화자 · 글 · 꼬리표 · 앵커(앵커마다 명령과 간격)
    //
    // 약속(S1 · S2): 에피소드 하나는 곧은 줄의 목록이다. 갈림은 들름(<<detour>>) 하나뿐이고,
    // 조건은 줄이 아니라 에피소드 전체에 걸린다(EpisodeScript.Condition).
    // 받지 않는 것을 만나면 그 에피소드는 굽지 않고 까닭을 적는다(EpisodeScript.Refusals) — 조용히 넘기지 않는다.
    // ─────────────────────────────────────────────────────────────────────────────

    /// <summary>구운 줄 하나. 재생이 줄에 대해 알아야 하는 것이 모두 여기 있다.</summary>
    public sealed class EpisodeLine
    {
        /// <summary>
        /// 줄 ID — 백로그 · 되감기 · 저장의 재개 지점이 이것으로 줄을 찾는다.
        /// 원문에 #line: 태그가 있으면 그 값 그대로("line:" 접두사까지 전체), 없으면 EpisodeScriptReader.GeneratedLineId가 짓는다.
        /// </summary>
        public string Id;

        /// <summary>ID가 원문의 #line: 태그에서 왔나. 지어낸 ID는 줄을 끼우거나 빼면 밀린다.</summary>
        public bool HasAuthoredId;

        /// <summary>화자 이름. 화자가 없으면 빈 글.</summary>
        public string Speaker;

        /// <summary>화자 이름과 자리 표지를 뺀 글 — 앵커의 글자 자리가 이 글의 자리다.</summary>
        public string Body;

        /// <summary>화자 이름까지 든 글(자리 표지는 뺐다) — 쓴 그대로의 "이름: 글".</summary>
        public string Text;

        /// <summary>꼬리표 — '#'을 뺀 글, 쓴 순서(#line: 제외).</summary>
        public IReadOnlyList<string> Tags;

        /// <summary>앵커 — 열리는 차례(앞 앵커 → start → 글 표지 → end). 앵커마다 명령과 간격이 붙어 있다.</summary>
        public IReadOnlyList<LineAnchor> Anchors;

        /// <summary>어디에 썼나(파일:행).</summary>
        public string Source;

        public override string ToString() => $"{Id} {Speaker}: {Body}";
    }

    /// <summary>에피소드 안의 칸의 갈래.</summary>
    public enum EpisodeStepKind
    {
        /// <summary>대사 줄.</summary>
        Line = 0,

        /// <summary>바로 실행하는 명령(surface_layout 등) — 줄에 붙지 않고 그 자리에서 한다.</summary>
        Immediate = 1,

        /// <summary>들름 — 다른 에피소드에 들렀다 이 자리로 돌아온다.</summary>
        Detour = 2,
    }

    /// <summary>에피소드 안의 칸 하나 — 쓴 차례대로 늘어선다.</summary>
    public sealed class EpisodeStep
    {
        public EpisodeStepKind Kind;

        /// <summary>줄(Kind가 Line일 때).</summary>
        public EpisodeLine Line;

        /// <summary>바로 실행하는 명령(Kind가 Immediate일 때).</summary>
        public StageCommand Command;

        /// <summary>들를 에피소드의 이름(Kind가 Detour일 때).</summary>
        public string DetourTarget;

        /// <summary>어디에 썼나(파일:행).</summary>
        public string Source;
    }

    /// <summary>구운 에피소드 하나 — 대본의 노드 하나다.</summary>
    public sealed class EpisodeScript
    {
        /// <summary>에피소드 이름 — 노드의 title. 진행 JSON의 DialogueEntryId · 들름이 이 이름으로 부른다.</summary>
        public string Name;

        /// <summary>어느 파일에서 왔나.</summary>
        public string File;

        /// <summary>
        /// 이 에피소드가 도는 조건(예: stat("trust") >= 3). null이면 조건 없이 돈다.
        /// 원문에서는 노드의 첫 칸 &lt;&lt;if 식&gt;&gt;과 마지막 칸 &lt;&lt;endif&gt;&gt;다. 굽기가 읽고, 푸는 것은 에피소드에 들어설 때다(S4).
        /// </summary>
        public EpisodeCondition Condition;

        /// <summary>칸 — 쓴 차례대로.</summary>
        public readonly List<EpisodeStep> Steps = new();

        /// <summary>줄 — 쓴 차례대로(Steps의 줄만 모은 것).</summary>
        public readonly List<EpisodeLine> Lines = new();

        /// <summary>굽지 못한 까닭. 하나라도 있으면 이 에피소드는 재생하지 않는다.</summary>
        public readonly List<string> Refusals = new();

        /// <summary>구워졌나 — 굽지 못한 까닭이 없다.</summary>
        public bool IsBaked => Refusals.Count == 0;

        /// <summary>#line: 태그가 없어 ID를 지어낸 줄의 수.</summary>
        public int UntaggedLineCount
        {
            get
            {
                int count = 0;

                for (int i = 0; i < Lines.Count; i++)
                {
                    if (!Lines[i].HasAuthoredId)
                        count++;
                }

                return count;
            }
        }
    }

    /// <summary>
    /// 대본 폴더 하나의 구운 에피소드 전부. 에피소드는 이름으로, 줄은 ID로 찾는다.
    /// 책 전체를 봐야 아는 문제(이름 · 줄 ID가 겹친다)는 Problems에, 없는 에피소드에 들르는 것은 그 에피소드의 Refusals에 적는다.
    /// </summary>
    public sealed class ScriptBook
    {
        private readonly Dictionary<string, EpisodeScript> _episodes = new(StringComparer.Ordinal);
        private readonly Dictionary<string, EpisodeLine> _linesById = new(StringComparer.Ordinal);
        private readonly Dictionary<string, EpisodeScript> _episodeOfLine = new(StringComparer.Ordinal);
        private readonly List<EpisodeScript> _order = new();

        /// <summary>에피소드 — 넣은 차례대로.</summary>
        public IReadOnlyList<EpisodeScript> Episodes => _order;

        /// <summary>책 전체의 문제 — 이름이 겹친다 · 이름 없는 노드 · 줄 ID가 겹친다.</summary>
        public readonly List<string> Problems = new();

        /// <summary>파일 하나에서 읽은 에피소드들을 넣는다.</summary>
        public void Add(IEnumerable<EpisodeScript> episodes)
        {
            if (episodes == null)
                throw new ArgumentNullException(nameof(episodes));

            foreach (EpisodeScript episode in episodes)
                Add(episode);
        }

        private void Add(EpisodeScript episode)
        {
            if (string.IsNullOrEmpty(episode.Name))
            {
                Problems.Add($"{episode.File} — 이름(title) 없는 노드가 있다. 부를 수 없어 싣지 않는다.");
                return;
            }

            if (_episodes.TryGetValue(episode.Name, out EpisodeScript existing))
            {
                Problems.Add($"에피소드 이름 '{episode.Name}'이 겹친다 — {existing.File}와 {episode.File}. 뒤의 것은 싣지 않는다.");
                return;
            }

            _episodes.Add(episode.Name, episode);
            _order.Add(episode);

            foreach (EpisodeLine line in episode.Lines)
            {
                if (_linesById.ContainsKey(line.Id))
                {
                    // 줄 ID는 프로젝트에서 하나뿐이어야 한다 — 되감기 · 저장이 ID로 줄을 찾는다.
                    Problems.Add($"{line.Source} 줄 ID '{line.Id}'가 겹친다 — {_linesById[line.Id].Source}에 이미 있다.");
                    continue;
                }

                _linesById.Add(line.Id, line);
                _episodeOfLine.Add(line.Id, episode);
            }
        }

        /// <summary>
        /// 다 넣은 뒤 한 번 부른다 — 들름이 가리키는 에피소드가 책에 있는지 본다.
        /// 없으면 그 들름을 가진 에피소드는 굽지 못한 것이 된다(그 에피소드의 Refusals — Problems에는 적지 않는다).
        /// </summary>
        public void CheckDetours()
        {
            foreach (EpisodeScript episode in _order)
            {
                foreach (EpisodeStep step in episode.Steps)
                {
                    if (step.Kind != EpisodeStepKind.Detour || _episodes.ContainsKey(step.DetourTarget))
                        continue;

                    episode.Refusals.Add($"{step.Source} <<detour {step.DetourTarget}>> — 그런 에피소드가 없다.");
                }
            }
        }

        public bool TryGetEpisode(string name, out EpisodeScript episode)
        {
            episode = null;
            return name != null && _episodes.TryGetValue(name, out episode);
        }

        /// <summary>줄 ID로 줄과 그 줄이 든 에피소드를 찾는다.</summary>
        public bool TryFindLine(string lineId, out EpisodeScript episode, out EpisodeLine line)
        {
            episode = null;
            line = null;

            if (lineId == null || !_linesById.TryGetValue(lineId, out line))
                return false;

            episode = _episodeOfLine[lineId];
            return true;
        }
    }
}
