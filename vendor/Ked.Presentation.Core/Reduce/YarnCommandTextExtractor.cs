using System;
using System.Collections.Generic;
using System.Text;

namespace Ked.Presentation.Core
{
    /// <summary>
    /// 대사 라인 경계 하나. Commands는 "직전 대사 이후 ~ 이 대사까지" 사이의 커맨드들이다.
    /// 파일 끝의 대사 없는 꼬리 커맨드들은 LineText가 null인 마지막 항목으로 남는다.
    /// </summary>
    public sealed class YarnLineGroup
    {
        /// <summary>대사 원문(태그 · 자리 표지 제외). 꼬리 그룹이면 null.</summary>
        public string LineText;

        /// <summary>
        /// #line 태그 값. **접두사를 포함한 전체**다 — Yarn 런타임의 라인 ID가
        /// "line:316f20c1" 형태이므로 접두사를 벗기면 조회가 빗나간다.
        /// 태그가 없으면 null (이 프로젝트의 원문이 그렇다 — 하네스는 순서 커서로 간다).
        /// </summary>
        public string LineId;

        /// <summary>
        /// 이 줄에서 실행되는 커맨드 — 앵커의 차례(앞 앵커 → start → 글 표지 → end), 그 안에서는 쓴 순서.
        /// 순서는 재생과 같은 LineBeatSchedule.BuildAnchors가 정한다(docs/PLAN_line-anchor.md AR1 · AR2).
        /// 줄이 끝났을 때의 무대가 이 열을 접은 것과 같다.
        /// </summary>
        public readonly List<StageCommand> Commands = new();

        /// <summary>
        /// 이 줄의 앵커 — 열리는 차례. 앵커 하나가 스텝 하나다(docs/PLAN_line-anchor.md A1 · A2).
        /// start · end는 명령이 없어도 있다. 꼬리 그룹(줄이 없다)이면 비어 있다.
        /// </summary>
        public readonly List<LineAnchor> Anchors = new();

        /// <summary>
        /// 화자 이름과 표지를 뺀 글 — 앵커의 글자 자리가 이 글의 자리다(재생의 TextWithoutCharacterName과 같다).
        /// 스텝마다의 대사 조각은 LineBeatSchedule.Segment(Body, Anchors, i). 꼬리 그룹이면 null.
        /// </summary>
        public string Body;

        /// <summary>화자 이름 — 줄 머리의 "이름:". 화자가 없으면 빈 글. 꼬리 그룹이면 null.</summary>
        public string Speaker;

        /// <summary>줄의 꼬리표 — '#'을 뺀 글, 쓴 순서(#auto=3.00s → "auto=3.00s"). #line:은 여기 없다 — LineId가 든다.</summary>
        public readonly List<string> Tags = new();

        /// <summary>어디에 썼나(파일:행). 꼬리 그룹이면 null.</summary>
        public string Source;
    }

    /// <summary>노드 안의 칸 하나의 갈래 — 쓴 차례대로 늘어선다(YarnNodeGroups.Steps).</summary>
    public enum YarnNodeStepKind
    {
        /// <summary>대사 줄 — Line이 그 줄이다.</summary>
        Line = 0,

        /// <summary>&lt;&lt;at&gt;&gt; · &lt;&lt;gap&gt;&gt;이 아닌 커맨드 — 흐름(if · detour …) · Yarn의 문 · 바로 실행하는 명령 · at 없는 무대 명령.</summary>
        Command = 1,

        /// <summary>선택지(-&gt;).</summary>
        Option = 2,
    }

    /// <summary>
    /// 노드 안의 칸 하나. 줄의 명령(&lt;&lt;at&gt;&gt; · &lt;&lt;gap&gt;&gt;)은 칸이 아니다 — 그 줄의 앵커에 들어 있다.
    /// 대본을 굽는 쪽(EpisodeScriptReader)이 이 차례를 읽어 받을 것과 받지 않을 것을 가른다.
    /// </summary>
    public sealed class YarnNodeStep
    {
        public YarnNodeStepKind Kind;

        /// <summary>대사 줄(Kind가 Line일 때).</summary>
        public YarnLineGroup Line;

        /// <summary>커맨드(Kind가 Command일 때). 읽지 못한 커맨드는 Name이 null이다.</summary>
        public StageCommand Command;

        /// <summary>쓴 그대로의 한 줄(주석 · 앞뒤 공백 제외) — 조건의 식처럼 낱말로 쪼개면 잃는 것을 여기서 읽는다.</summary>
        public string Raw;

        /// <summary>어디에 썼나(파일:행).</summary>
        public string Source;
    }

    /// <summary>노드 하나의 라인 그룹들. 한 파일에 여러 노드가 있다(Setup + Story).</summary>
    public sealed class YarnNodeGroups
    {
        public string NodeName;
        public readonly List<YarnLineGroup> Groups = new();

        /// <summary>노드 안의 칸 — 쓴 차례대로(대사 줄 · at 아닌 커맨드 · 선택지). 대본을 굽는 쪽이 읽는다.</summary>
        public readonly List<YarnNodeStep> Steps = new();

        /// <summary>노드가 끝났는데 붙을 대사 줄이 없던 &lt;&lt;at&gt;&gt;의 수 — 대본의 오류다(재생은 실행하지 않고 버린다).</summary>
        public int StrayAtCount;
    }

    /// <summary>
    /// yarn "원문"에서 커맨드 열을 라인 경계 단위로 뽑는다 — 등가성 하네스 전용.
    ///
    /// **원문을 접는 것이 가장 강한 대조다.** 브리지가 이미 파싱한 커맨드를 받아 접으면
    /// "파싱은 맞다고 치고" 비교하는 셈이다. 원문에서 직접 뽑으면 브리지 파싱과
    /// 코어 파싱이 다를 때 여기서 드러난다.
    ///
    /// 용도 한정: 이것은 Yarn 문법 해석기가 아니다. 대표 에피소드처럼 선형인 파일에서
    /// "재생이 만나는 순서 그대로"의 커맨드 열을 얻는 것이 목적이다. 분기(if/jump)·옵션(->)은
    /// 다루지 않으며, 만나면 커맨드가 아니라 경고 목록에 남긴다 — 그런 파일은 이 추출기로
    /// 접으면 안 된다는 신호다.
    ///
    /// 줄의 명령은 모두 &lt;&lt;at 앵커 명령 …&gt;&gt;이다(docs/PLAN_line-anchor.md A3). at 없는 무대 명령은 노드 끝에만 쓴다 —
    /// 붙을 줄이 없이 남은 명령이 암묵 스텝 하나로 실행된다(A6). 대사 줄 앞의 at 없는 명령은 원문 검사의 오류이고,
    /// 재생처럼 실행하지 않는다(접지 않는다). 바로 실행하는 명령(명세 표의 Immediate)과 Yarn의 문 · 흐름은 무대 명령이 아니라
    /// 어디에 있어도 된다 — 접지 않는다.
    /// </summary>
    public static class YarnCommandTextExtractor
    {
        /// <summary>기다리는 명령 — 시간만 쓴다. 무대 상태는 접을 것이 없다(StageReducer).</summary>
        public const string PauseCommand = "pause";

        /// <summary>
        /// 기다리는 명령인가 — pause · screen_cover(덮기). 그 앵커의 뒤 명령을 붙잡고, 다음 앵커는 그것이 끝난 뒤에 열린다
        /// (docs/PLAN_line-anchor.md A7 · AR3). 재생에서는 무대 파서가 이 둘의 스펙에 wait를 세운다 — 두 목록이 같아야 한다
        /// (EditMode 시험이 맞춰 본다). screen_cover_clear는 기다리지 않는다.
        /// </summary>
        public static bool IsWaitingCommand(string name) => name == PauseCommand || name == "screen_cover";

        /// <summary>파일 전체를 노드 구분 없이 하나의 흐름으로 뽑는다(단일 노드 파일용).</summary>
        public static List<YarnLineGroup> Extract(
            string yarnText, string sourceName, List<string> warnings = null)
        {
            List<YarnLineGroup> flattened = new();

            foreach (YarnNodeGroups node in ExtractNodes(yarnText, sourceName, warnings))
                flattened.AddRange(node.Groups);

            return flattened;
        }

        /// <summary>
        /// 흐름 명령(if · elseif · else · endif · jump · stop)이 든 자리마다 경고 하나 — <b>선형으로만 읽는 쪽이 묻는다</b>
        /// (등가성 하네스 — 조건 없이 줄의 묶음을 접는다. 그 결과를 믿으면 안 된다는 신호다).
        /// 추출 자체는 이것을 경고하지 않는다: 굽기(EpisodeScriptReader)는 에피소드 전체를 감싼 if를 조건으로 받고,
        /// 받지 않는 흐름은 스스로 알린다 — 거기서는 틀린 경고다.
        /// </summary>
        public static List<string> FlowControlWarnings(IEnumerable<YarnNodeGroups> nodes)
        {
            if (nodes == null)
                throw new ArgumentNullException(nameof(nodes));

            List<string> warnings = new();

            foreach (YarnNodeGroups node in nodes)
            {
                foreach (YarnNodeStep step in node.Steps)
                {
                    if (step.Kind != YarnNodeStepKind.Command || !IsFlowControl(step.Command.Name))
                        continue;

                    warnings.Add(
                        $"{step.Source} 분기/제어 커맨드 '{step.Command.Name}' — " +
                        "이 추출기는 선형 파일 전용이다. 결과를 믿지 말 것.");
                }
            }

            return warnings;
        }

        /// <summary>노드별로 뽑는다. 한 파일에 Setup 노드와 Story 노드가 함께 있다.</summary>
        public static List<YarnNodeGroups> ExtractNodes(
            string yarnText, string sourceName, List<string> warnings = null)
        {
            if (yarnText == null)
                throw new ArgumentNullException(nameof(yarnText));

            List<YarnNodeGroups> nodes = new();
            YarnNodeGroups node = null;
            string pendingTitle = null;
            bool inHeader = true;

            // 다음 대사 줄의 것 — 쓴 순서. 그 줄에 닿으면 앵커로 나뉜다(LineBeatSchedule.BuildAnchors).
            List<AtCommand> pendingAt = new();
            List<GapCommand> pendingGaps = new();

            // at 없는 무대 명령 — 노드 끝이면 암묵 스텝이고, 대사 줄이 오면 오류다(실행하지 않는다).
            List<StageCommand> pendingBare = new();

            List<BeatMarker> markers = new();
            List<string> problems = new();

            string[] lines = yarnText.Replace("\r\n", "\n").Split('\n');

            void ResetPending()
            {
                pendingAt.Clear();
                pendingGaps.Clear();
                pendingBare.Clear();
            }

            // 노드 끝 · 파일 끝 — 남은 at 없는 명령이 암묵 스텝 하나다. 붙을 줄이 없는 <<at>>은 그 뒤에 쓴 순서로 둔다(AR10 — 재생과 같다).
            // 간격은 붙을 앵커가 없어 버린다.
            void FlushNode(string where, string source)
            {
                if (node == null)
                    return;

                if (pendingAt.Count > 0)
                    warnings?.Add($"{source} <<at>> {pendingAt.Count}개 다음이 대사 줄이 아니라 {where}이다 — 붙을 줄이 없어 남은 명령 뒤에 둔다.");

                if (pendingGaps.Count > 0)
                    warnings?.Add($"{source} <<gap>> {pendingGaps.Count}개 다음이 대사 줄이 아니라 {where}이다 — 붙을 앵커가 없어 버린다.");

                if (pendingBare.Count > 0 || pendingAt.Count > 0)
                {
                    YarnLineGroup tail = new();
                    tail.Commands.AddRange(pendingBare);

                    foreach (AtCommand at in pendingAt)
                        tail.Commands.Add(at.Command);

                    node.Groups.Add(tail);
                }

                node.StrayAtCount = pendingAt.Count;

                nodes.Add(node);
                node = null;
                ResetPending();
            }

            for (int i = 0; i < lines.Length; i++)
            {
                string line = StripComment(lines[i]).Trim();

                // 파일 선두 BOM은 공백이 아니라 Trim에 안 걸린다.
                line = line.TrimStart('\uFEFF');

                if (line.Length == 0)
                    continue;

                // 노드 헤더: title: ~ --- 사이. === 는 노드 끝.
                if (inHeader)
                {
                    if (line.StartsWith("title:", StringComparison.Ordinal))
                        pendingTitle = line.Substring("title:".Length).Trim();

                    if (line == "---")
                    {
                        node = new YarnNodeGroups { NodeName = pendingTitle };
                        pendingTitle = null;
                        inHeader = false;
                    }

                    continue;
                }

                if (line == "===")
                {
                    FlushNode("노드 끝", $"{sourceName}:{i + 1}");
                    inHeader = true;
                    continue;
                }

                if (line.StartsWith("<<", StringComparison.Ordinal))
                {
                    if (!TryParseCommand(line, $"{sourceName}:{i + 1}", out StageCommand command))
                    {
                        warnings?.Add($"{sourceName}:{i + 1} 커맨드를 읽지 못했다: {line}");

                        node?.Steps.Add(new YarnNodeStep
                        {
                            Kind = YarnNodeStepKind.Command,
                            Raw = line,
                            Source = $"{sourceName}:{i + 1}",
                        });

                        continue;
                    }

                    if (command.Name == LineBeatSchedule.AtCommandName)
                    {
                        if (LineBeatSchedule.TryReadAt(command.Args, command.Source, out AtCommand at, out string error))
                            pendingAt.Add(at);
                        else
                            warnings?.Add($"{command.Source} {error}: {line}");

                        continue;
                    }

                    if (command.Name == LineBeatSchedule.GapCommandName)
                    {
                        if (LineBeatSchedule.TryReadGap(command.Args, command.Source, out GapCommand gap, out string error))
                            pendingGaps.Add(gap);
                        else
                            warnings?.Add($"{command.Source} {error}: {line}");

                        continue;
                    }

                    // <<at>> · <<gap>>이 아닌 커맨드는 칸이다 — 굽는 쪽이 받을지 가른다.
                    node?.Steps.Add(new YarnNodeStep
                    {
                        Kind = YarnNodeStepKind.Command,
                        Command = command,
                        Raw = line,
                        Source = command.Source,
                    });

                    // 무대 명령이 아니다 — Yarn이 스스로 하거나 브리지가 쌓지 않고 바로 실행한다. 접을 것이 없다.
                    if (IsYarnControl(command.Name) || IsYarnStatement(command.Name) || IsImmediate(command.Name))
                        continue;

                    pendingBare.Add(command);
                    continue;
                }

                // 선택지 — 쌓인 것은 재생처럼 다음 대사 줄(고른 갈래의 첫 줄)로 간다.
                if (line.StartsWith("->", StringComparison.Ordinal))
                {
                    warnings?.Add($"{sourceName}:{i + 1} 옵션(->)은 다루지 않는다 — 선형 파일 전용.");

                    node?.Steps.Add(new YarnNodeStep
                    {
                        Kind = YarnNodeStepKind.Option,
                        Raw = line,
                        Source = $"{sourceName}:{i + 1}",
                    });

                    continue;
                }

                // 대사 라인 = 경계. 쌓인 <<at>> · <<gap>>이 이 줄의 앵커로 나뉜다 — 재생과 같은 함수가 정한다.
                List<string> tags = new();
                string text = StripTags(line, out string lineId, tags);
                string lineSource = $"{sourceName}:{i + 1}";

                // 줄의 명령은 <<at>>이다 — at 없는 명령은 오류이고 실행하지 않는다(재생과 같다).
                foreach (StageCommand bare in pendingBare)
                    warnings?.Add($"{bare.Source} {UnanchoredProblem(bare)}");

                markers.Clear();
                problems.Clear();

                YarnLineGroup group = new();
                group.LineText = StripLineMarkers(text, markers);
                group.LineId = lineId;
                group.Tags.AddRange(tags);
                group.Source = lineSource;

                // 표지의 자리를 화자 이름을 뺀 글의 자리로 옮긴다 — 재생과 같은 자리다. 자리 0이 앞 앵커다(A5).
                int bodyStart = CharacterPrefix(group.LineText, out string speaker);
                group.Body = group.LineText.Substring(bodyStart);
                group.Speaker = speaker;

                for (int m = 0; m < markers.Count; m++)
                    markers[m] = new BeatMarker(markers[m].Name, Math.Max(0, markers[m].Position - bodyStart));

                foreach (LineAnchor anchor in LineBeatSchedule.BuildAnchors(markers, pendingAt, pendingGaps, problems))
                {
                    group.Anchors.Add(anchor);

                    // 기다리는 명령(pause · screen_cover)은 어느 앵커에서나 쓴다(docs/PLAN_line-anchor.md A7) — 접을 것은 같다.
                    foreach (AtCommand at in anchor.Commands)
                        group.Commands.Add(at.Command);
                }

                foreach (string problem in problems)
                    warnings?.Add($"{lineSource} {problem}");

                node?.Groups.Add(group);

                node?.Steps.Add(new YarnNodeStep
                {
                    Kind = YarnNodeStepKind.Line,
                    Line = group,
                    Raw = line,
                    Source = lineSource,
                });

                ResetPending();
            }

            if (node != null)
                FlushNode("파일 끝", $"{sourceName}:{lines.Length}");

            return nodes;
        }

        /// <summary>
        /// 바로 실행하는 명령 — 무대 스펙으로 쌓지 않고 그 자리에서 한다. &lt;&lt;at&gt;&gt;을 붙이지 않는다.
        /// 재생 쪽이 Yarn에 직접 등록하는 것과 같아야 한다(StageCommandBridge.BindImmediate). 포크는 제 것을 더한다.
        /// </summary>
        public static readonly HashSet<string> ImmediateCommands = new HashSet<string>(StringComparer.Ordinal)
        {
            "surface_layout",
            "surface_reset",
        };

        public static bool IsImmediate(string name) => name != null && ImmediateCommands.Contains(name);

        /// <summary>대사 줄 앞의 at 없는 명령을 적는 말 — 추출기 · 줄 읽기 · 재생이 같은 말을 쓴다.</summary>
        public static string UnanchoredProblem(in StageCommand command)
            => $"{Authored(command)} — at 없는 명령이다. 줄의 명령은 <<at 앵커 명령 …>>으로 쓴다(at 없이 쓰는 것은 노드 끝뿐이다). 실행하지 않는다";

        private static string Authored(in StageCommand command)
            => command.Args.Count == 0 ? $"<<{command.Name}>>" : $"<<{command.Name} {string.Join(" ", command.Args)}>>";

        /// <summary>
        /// Yarn의 흐름 — 다음에 무엇을 재생할지 가른다. 무대 명령이 아니다.
        /// 줄 읽기는 이것이 줄의 명령 묶음을 끊는다고 본다(그 뒤의 줄이 앞의 명령을 받는다는 보장이 없다).
        /// </summary>
        public static bool IsYarnControl(string name)
        {
            switch (name)
            {
                case "if":
                case "elseif":
                case "else":
                case "endif":
                case "jump":
                case "detour":
                case "return":
                case "stop":
                case "once":
                case "endonce":
                    return true;

                default:
                    return false;
            }
        }

        /// <summary>Yarn이 스스로 실행하는 문 — 무대 명령이 아니고 흐름을 가르지도 않는다. 어디에 있어도 된다.</summary>
        public static bool IsYarnStatement(string name)
        {
            switch (name)
            {
                case "set":
                case "declare":
                case "call":
                case "wait":
                case "enum":
                    return true;

                default:
                    return false;
            }
        }

        /// <summary>
        /// 화자 이름("세이나: ")의 길이 — 줄 머리의 첫 ':'까지와 뒤따르는 공백. 화자가 없으면 0.
        /// Yarn이 줄 머리의 "이름:"을 화자로 떼는 것을 따른다 — 재생의 표지 자리는 화자를 뺀 글의 자리다.
        /// \: 는 화자 표시가 아니고, ':' 앞에 마크업이 오면 화자가 없는 것으로 본다. plain은 표지를 뺀 글이다.
        /// </summary>
        public static int CharacterPrefixLength(string plain) => CharacterPrefix(plain, out _);

        /// <summary>CharacterPrefixLength와 같은 길이를 돌려주고, 화자 이름(':' 앞의 글 — 앞뒤 공백 제외)을 함께 낸다. 화자가 없으면 빈 글.</summary>
        public static int CharacterPrefix(string plain, out string name)
        {
            name = string.Empty;

            if (string.IsNullOrEmpty(plain))
                return 0;

            for (int i = 0; i < plain.Length; i++)
            {
                char c = plain[i];

                if (c == '\\')
                {
                    i++;
                    continue;
                }

                if (c == '[')
                    return 0;

                if (c != ':')
                    continue;

                if (i == 0)
                    return 0;

                int end = i + 1;

                while (end < plain.Length && char.IsWhiteSpace(plain[end]))
                    end++;

                name = plain.Substring(0, i).Trim();
                return end;
            }

            return 0;
        }

        /// <summary>"&lt;&lt;cmd a "b c" d&gt;&gt;" → StageCommand. 따옴표 인자를 존중한다.</summary>
        public static bool TryParseCommand(string line, string source, out StageCommand command)
        {
            command = default;

            string trimmed = line.Trim();

            if (!trimmed.StartsWith("<<", StringComparison.Ordinal) ||
                !trimmed.EndsWith(">>", StringComparison.Ordinal) ||
                trimmed.Length < 4)
            {
                return false;
            }

            string body = trimmed.Substring(2, trimmed.Length - 4).Trim();

            if (body.Length == 0)
                return false;

            List<string> tokens = SplitRespectingQuotes(body);

            if (tokens.Count == 0)
                return false;

            string name = tokens[0];
            tokens.RemoveAt(0);

            command = new StageCommand(name, tokens.ToArray(), source);
            return true;
        }

        /// <summary>
        /// 대사 글에서 자리 표지 [beat=a/]를 떼어 글 순서대로 markers 뒤에 붙이고, 표지를 뺀 글을 돌려준다.
        /// 이름은 따옴표가 있어도 없어도 된다. 표지의 자리는 표지를 뺀 글의 글자 자리다.
        /// 재생은 Yarn의 마크업 파서로 읽는다(Playback의 InlineCommandTrack) — 코어는 Yarn을 모르므로 이 표지 하나만 읽는다.
        /// Yarn처럼 따옴표 안의 역슬래시는 벗기고, 공백 뒤(또는 줄 머리)의 표지는 뒤따르는 공백 하나를 같이 먹는다.
        /// </summary>
        public static string StripLineMarkers(string text, List<BeatMarker> markers)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf('[') < 0)
                return text;

            StringBuilder plain = new(text.Length);
            int i = 0;

            while (i < text.Length)
            {
                if (text[i] != '[' || !TryReadBeatMarker(text, i, out int end, out string name))
                {
                    plain.Append(text[i++]);
                    continue;
                }

                markers.Add(new BeatMarker(name, plain.Length));

                bool afterWhitespace = plain.Length == 0 || char.IsWhiteSpace(plain[plain.Length - 1]);
                i = end;

                if (afterWhitespace && i < text.Length && char.IsWhiteSpace(text[i]))
                    i++;
            }

            return plain.ToString();
        }

        // [ beat = 이름 / ] — start는 '['의 자리. 읽었으면 end는 ']' 다음 자리.
        private static bool TryReadBeatMarker(string text, int start, out int end, out string name)
        {
            end = start;
            name = null;

            int i = SkipWhitespace(text, start + 1);

            if (string.CompareOrdinal(text, i, LineBeatSchedule.MarkerName, 0, LineBeatSchedule.MarkerName.Length) != 0)
                return false;

            i = SkipWhitespace(text, i + LineBeatSchedule.MarkerName.Length);

            if (i >= text.Length || text[i] != '=')
                return false;

            i = SkipWhitespace(text, i + 1);

            StringBuilder read = new();

            if (i < text.Length && text[i] == '"')
            {
                for (i++; i < text.Length && text[i] != '"'; i++)
                {
                    // 역슬래시는 다음 글자를 그대로 싣는다(\" → ").
                    if (text[i] == '\\' && i + 1 < text.Length)
                        i++;

                    read.Append(text[i]);
                }

                if (i >= text.Length)
                    return false;

                i++;
            }
            else
            {
                for (; i < text.Length && !char.IsWhiteSpace(text[i]) && text[i] != '/' && text[i] != ']'; i++)
                    read.Append(text[i]);
            }

            i = SkipWhitespace(text, i);

            if (i >= text.Length || text[i] != '/')
                return false;

            i = SkipWhitespace(text, i + 1);

            if (i >= text.Length || text[i] != ']')
                return false;

            end = i + 1;
            name = read.ToString();
            return true;
        }

        private static int SkipWhitespace(string text, int index)
        {
            while (index < text.Length && char.IsWhiteSpace(text[index]))
                index++;

            return index;
        }

        private static bool IsFlowControl(string name)
        {
            switch (name)
            {
                // 선형성을 깨는 것만 꼽는다(FlowControlWarnings). detour · return은 갔다가 돌아오므로 선형 대본에서도 쓴다.
                case "if":
                case "elseif":
                case "else":
                case "endif":
                case "jump":
                case "stop":
                    return true;

                default:
                    return false;
            }
        }

        private static List<string> SplitRespectingQuotes(string body)
        {
            List<string> tokens = new();
            StringBuilder sb = new();
            bool inQuotes = false;

            foreach (char c in body)
            {
                if (c == '"')
                {
                    inQuotes = !inQuotes;
                    continue;
                }

                if (!inQuotes && char.IsWhiteSpace(c))
                {
                    if (sb.Length > 0)
                    {
                        tokens.Add(sb.ToString());
                        sb.Clear();
                    }

                    continue;
                }

                sb.Append(c);
            }

            if (sb.Length > 0)
                tokens.Add(sb.ToString());

            return tokens;
        }

        public static string StripComment(string line)
        {
            int index = line.IndexOf("//", StringComparison.Ordinal);
            return index < 0 ? line : line.Substring(0, index);
        }

        public static string StripTags(string line, out string lineId) => StripTags(line, out lineId, null);

        /// <summary>줄 끝의 꼬리표를 떼고 글을 돌려준다. tags를 주면 #line:이 아닌 꼬리표를 쓴 순서로 뒤에 붙인다('#'을 뺀 글).</summary>
        public static string StripTags(string line, out string lineId, List<string> tags)
        {
            lineId = null;

            int hash = line.IndexOf('#');

            if (hash < 0)
                return line.Trim();

            string tail = line.Substring(hash);
            string text = line.Substring(0, hash).Trim();

            foreach (string tag in tail.Split('#'))
            {
                string t = tag.Trim();

                // Yarn 런타임의 라인 ID는 "line:" 접두사를 포함한 전체다
                // (#line:abc 태그 → ID "line:abc"). 접두사를 벗기면 조회가 빗나간다.
                if (t.StartsWith("line:", StringComparison.Ordinal))
                    lineId = t;
                else if (t.Length > 0)
                    tags?.Add(t);
            }

            return text;
        }
    }
}