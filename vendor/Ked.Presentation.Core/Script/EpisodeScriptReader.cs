using System;
using System.Collections.Generic;

namespace Ked.Presentation.Core
{
    /// <summary>
    /// 대본 원문(.yarn) → 구운 에피소드(EpisodeScript). 굽는 일의 정본이다(docs/PLAN_runtime-owns-script.md).
    ///
    /// 원문을 줄과 칸으로 나누는 것은 YarnCommandTextExtractor가 한다 — 여기는 그 칸의 차례를 읽어
    /// 받을 것(줄 · 바로 실행하는 명령 · 들름 · 에피소드 전체를 감싼 조건)과 받지 않을 것을 가른다.
    ///
    /// 받지 않는 것 — 만나면 그 에피소드는 굽지 않고 까닭을 적는다:
    ///   선택지(-&gt;) · 에피소드 한가운데의 조건 · elseif · else · jump · return · stop · once ·
    ///   Yarn의 문(set · declare · call · wait · enum) · at 없는 무대 명령 · 붙을 줄이 없는 &lt;&lt;at&gt;&gt; ·
    ///   글 안의 역슬래시와 중괄호(지금은 — 아래 UnsupportedText).
    /// </summary>
    public static class EpisodeScriptReader
    {
        private const string IfCommand = "if";
        private const string EndIfCommand = "endif";
        private const string DetourCommand = "detour";

        /// <summary>
        /// 파일 하나를 읽어 그 안의 에피소드를 낸다 — 노드 하나가 에피소드 하나다.
        /// warnings에는 원문 읽기의 경고가 쌓인다(굽지 못한 까닭은 에피소드마다 Refusals에 있다).
        /// </summary>
        public static List<EpisodeScript> Read(string yarnText, string fileName, List<string> warnings = null)
        {
            List<EpisodeScript> episodes = new();

            foreach (YarnNodeGroups node in YarnCommandTextExtractor.ExtractNodes(yarnText, fileName, warnings))
                episodes.Add(Build(node, fileName));

            return episodes;
        }

        /// <summary>
        /// #line: 태그가 없는 줄의 ID — "line:에피소드 이름:차례". 차례는 그 에피소드 안에서 0부터 센다(태그 있는 줄도 센다).
        /// 줄을 끼우거나 빼면 뒤의 ID가 밀린다 — 저장을 오래 지켜야 하는 대본은 태그를 단다.
        /// </summary>
        public static string GeneratedLineId(string episodeName, int order) => $"line:{episodeName}:{order}";

        private static EpisodeScript Build(YarnNodeGroups node, string fileName)
        {
            EpisodeScript episode = new()
            {
                Name = node.NodeName,
                File = fileName,
            };

            List<YarnNodeStep> steps = node.Steps;

            // 조건은 에피소드 전체에만 걸린다 — 첫 칸이 <<if 식>>이고 마지막 칸이 <<endif>>인 모양 하나다.
            bool wrapped = steps.Count >= 2 && IsCommand(steps[0], IfCommand) && IsCommand(steps[steps.Count - 1], EndIfCommand);

            if (wrapped)
            {
                string expression = ExpressionOf(steps[0].Raw);

                if (expression.Length == 0)
                    episode.Refusals.Add($"{steps[0].Source} <<if>> — 조건의 식이 없다.");
                else if (EpisodeCondition.TryParse(expression, out EpisodeCondition condition, out string error))
                    episode.Condition = condition;
                else
                    episode.Refusals.Add($"{steps[0].Source} <<if {expression}>> — 조건을 읽지 못했다: {error}.");
            }

            for (int i = 0; i < steps.Count; i++)
            {
                YarnNodeStep step = steps[i];

                switch (step.Kind)
                {
                    case YarnNodeStepKind.Line:
                        AddLine(episode, step.Line);
                        break;

                    case YarnNodeStepKind.Option:
                        episode.Refusals.Add($"{step.Source} 선택지(->) — 에피소드는 곧은 줄의 목록이다. 갈림은 에피소드 사이(진행)에 둔다.");
                        break;

                    case YarnNodeStepKind.Command:
                        bool isWrapper = wrapped && (i == 0 || i == steps.Count - 1);

                        if (!isWrapper)
                            AddCommand(episode, step);

                        break;
                }
            }

            if (node.StrayAtCount > 0)
                episode.Refusals.Add($"{fileName} '{node.NodeName}' — 노드 끝에 붙을 대사 줄이 없는 <<at>>이 {node.StrayAtCount}개 있다.");

            return episode;
        }

        private static void AddLine(EpisodeScript episode, YarnLineGroup group)
        {
            if (UnsupportedText(group.LineText, out string what))
            {
                episode.Refusals.Add($"{group.Source} 글에 {what}가 있다 — 아직 굽지 못한다.");
                return;
            }

            bool authored = !string.IsNullOrEmpty(group.LineId);

            EpisodeLine line = new()
            {
                Id = authored ? group.LineId : GeneratedLineId(episode.Name, episode.Lines.Count),
                HasAuthoredId = authored,
                Speaker = group.Speaker ?? string.Empty,
                Body = group.Body ?? string.Empty,
                Text = group.LineText ?? string.Empty,
                Tags = group.Tags,
                Anchors = group.Anchors,
                Source = group.Source,
            };

            episode.Lines.Add(line);
            episode.Steps.Add(new EpisodeStep { Kind = EpisodeStepKind.Line, Line = line, Source = group.Source });
        }

        private static void AddCommand(EpisodeScript episode, YarnNodeStep step)
        {
            string name = step.Command.Name;

            if (name == null)
            {
                episode.Refusals.Add($"{step.Source} 커맨드를 읽지 못했다: {step.Raw}");
                return;
            }

            if (name == DetourCommand)
            {
                string target = step.Command.Arg(0);

                if (string.IsNullOrEmpty(target))
                {
                    episode.Refusals.Add($"{step.Source} <<detour>> — 들를 에피소드의 이름이 없다.");
                    return;
                }

                episode.Steps.Add(new EpisodeStep { Kind = EpisodeStepKind.Detour, DetourTarget = target, Source = step.Source });
                return;
            }

            if (YarnCommandTextExtractor.IsImmediate(name))
            {
                episode.Steps.Add(new EpisodeStep { Kind = EpisodeStepKind.Immediate, Command = step.Command, Source = step.Source });
                return;
            }

            if (name == IfCommand || name == EndIfCommand)
            {
                episode.Refusals.Add(
                    $"{step.Source} <<{name}>> — 조건은 에피소드 전체에만 건다(첫 칸의 <<if 식>>과 마지막 칸의 <<endif>>). 줄 몇 개만 감싸는 조건은 받지 않는다.");
                return;
            }

            if (YarnCommandTextExtractor.IsYarnControl(name))
            {
                episode.Refusals.Add($"{step.Source} <<{name}>> — 받지 않는 흐름이다. 갈림은 들름(<<detour>>)과 에피소드 사이(진행)뿐이다.");
                return;
            }

            if (YarnCommandTextExtractor.IsYarnStatement(name))
            {
                episode.Refusals.Add($"{step.Source} <<{name}>> — Yarn의 문은 받지 않는다. 대본에는 변수가 없다.");
                return;
            }

            // 남은 것은 at 없는 무대 명령이다 — 줄의 명령은 <<at 앵커 명령 …>>으로 쓴다.
            episode.Refusals.Add($"{step.Source} {YarnCommandTextExtractor.UnanchoredProblem(step.Command)}");
        }

        private static bool IsCommand(YarnNodeStep step, string name)
            => step.Kind == YarnNodeStepKind.Command && step.Command.Name == name;

        // "<<if stat("trust") >= 3>>" → "stat("trust") >= 3". 낱말로 쪼갠 인자는 따옴표를 잃으므로 쓴 그대로에서 읽는다.
        private static string ExpressionOf(string raw)
        {
            string body = raw.Trim();

            body = body.Substring(2, body.Length - 4).Trim();

            return body.Length > IfCommand.Length
                ? body.Substring(IfCommand.Length).Trim()
                : string.Empty;
        }

        // 지금은 굽지 못하는 글자 — 역슬래시(글자 바꿔 적기)와 중괄호(글 안에서 값 읽기).
        // 원문 읽기가 아직 역슬래시를 풀지 않는다 — 풀게 되면 역슬래시는 여기서 뺀다. 중괄호는 받지 않기로 했다(소유자 2026-11-29).
        private static bool UnsupportedText(string text, out string what)
        {
            what = null;

            if (string.IsNullOrEmpty(text))
                return false;

            if (text.IndexOf('\\') >= 0)
                what = "역슬래시(\\)";
            else if (text.IndexOf('{') >= 0 || text.IndexOf('}') >= 0)
                what = "중괄호({ })";

            return what != null;
        }
    }
}
