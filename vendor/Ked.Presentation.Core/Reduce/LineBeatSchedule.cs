using System;
using System.Collections.Generic;
using System.Globalization;

namespace Ked.Presentation.Core
{
    // 대사 글 안의 자리 표지 하나 — [beat=a/]
    public readonly struct BeatMarker
    {
        public readonly string Name;
        public readonly int Position; // 화자 이름을 뺀 글의 글자 자리. 이 글자가 드러나기 직전에 열린다. 0은 첫 글자 앞.

        public BeatMarker(string name, int position)
        {
            Name = name ?? string.Empty;
            Position = position;
        }
    }

    // <<at 표지 명령 …>> 하나 — 다음 대사 줄의 그 표지 자리에서 실행할 명령.
    public readonly struct AtCommand
    {
        public readonly string Beat; // 표지 이름, 또는 start · end
        public readonly StageCommand Command;

        public AtCommand(string beat, in StageCommand command)
        {
            Beat = beat ?? string.Empty;
            Command = command;
        }

        public override string ToString() => $"<<at {Beat} {Command.Name} {string.Join(" ", Command.Args)}>>";
    }

    // 앵커의 종류 — 줄 안에서 열리는 차례대로 적었다.
    public enum LineAnchorKind
    {
        Pre = 0,   // 첫 글자 앞의 표지. 대사창이 열리기 전에 열린다.
        Start = 1, // 대사창이 열릴 때. 표지 없이 언제나 있다.
        Text = 2,  // 글 안 · 글 끝의 표지. 타자기가 그 글자에 닿을 때 열린다.
        End = 3,   // 타자기가 끝날 때. 표지 없이 언제나 있다.
    }

    // <<gap 앵커 길이>> 하나 — 그 앵커가 열린 뒤 다음 앵커가 열리기까지의 최소 시간.
    public readonly struct GapCommand
    {
        public readonly string Anchor; // 표지 이름, 또는 start · end
        public readonly float Seconds;
        public readonly string Source; // 쓴 자리(파일:행) — 문제를 알릴 때 쓴다.

        public GapCommand(string anchor, float seconds, string source = null)
        {
            Anchor = anchor ?? string.Empty;
            Seconds = seconds;
            Source = source;
        }

        public override string ToString() => $"<<gap {Anchor} {Seconds.ToString(CultureInfo.InvariantCulture)}s>>";
    }

    // 줄의 앵커 하나. 앵커에서 시작되는 대사 조각과 명령의 뭉치가 스텝 하나다.
    // 앵커는 글을 쪼개 들지 않고 자리만 든다 — 조각은 LineBeatSchedule.Segment가 그 언어의 글에서 잘라 낸다.
    public sealed class LineAnchor
    {
        public readonly string Name; // 표지 이름, 또는 start · end
        public readonly LineAnchorKind Kind;
        public readonly int Position; // 화자 이름을 뺀 글의 글자 자리. 앞 앵커 · start는 0, end는 LineEnd.
        public float Gap; // 다음 앵커가 열리기까지의 최소 시간(초). <<gap>>이 없으면 0.
        public readonly List<AtCommand> Commands = new(); // <<at>>을 쓴 순서대로

        public LineAnchor(string name, LineAnchorKind kind, int position)
        {
            Name = name ?? string.Empty;
            Kind = kind;
            Position = position;
        }

        public override string ToString() => $"{Kind} {Name}({Commands.Count})";
    }

    // 대사 줄 하나의 앵커를 열리는 차례로 짓는다(docs/PLAN_line-anchor.md).
    // 재생(InlineCommandTrack) · 접힘(YarnCommandTextExtractor) · 툴의 줄 읽기(ked-story-tools의 YarnLineReader)가
    // 모두 이것을 불러, 셋이 보는 차례가 언제나 같다.
    public static class LineBeatSchedule
    {
        // 글 안 표지 — [beat=a/]
        public const string MarkerName = "beat";

        // <<at 표지 명령 …>> — 대본 명령이 아니라, 다음 줄의 앵커에 명령을 다는 표시.
        public const string AtCommandName = "at";

        // 예약 앵커 — 타자기 끝. 글에 표지를 두지 않는다.
        public const string EndBeat = "end";

        // 예약 앵커 — 대사창이 열릴 때. 글에 표지를 두지 않는다.
        public const string StartBeat = "start";

        // <<gap 앵커 길이>> — 대본 명령이 아니라, 다음 줄의 앵커에 간격을 적는 표시.
        public const string GapCommandName = "gap";

        // end의 자리 — 어느 글자 자리보다 뒤.
        public const int LineEnd = int.MaxValue;

        // 표지 이름은 영문 소문자 · 숫자로 한 글자 이상. start · end는 예약이라 글에 둘 수 없다.
        public static bool IsValidBeatName(string name)
        {
            if (string.IsNullOrEmpty(name) || name == EndBeat || name == StartBeat)
                return false;

            foreach (char c in name)
            {
                if (!(c >= 'a' && c <= 'z') && !(c >= '0' && c <= '9'))
                    return false;
            }

            return true;
        }

        // <<at 표지 명령 …>>에서 at 뒤의 토큰을 읽는다. 첫 토큰이 표지, 나머지가 명령이다.
        public static bool TryReadAt(IReadOnlyList<string> args, string source, out AtCommand at, out string error)
        {
            at = default;
            error = null;

            if (args == null || args.Count < 2 || string.IsNullOrEmpty(args[0]) || string.IsNullOrEmpty(args[1]))
            {
                error = "<<at 표지 명령 …>>의 꼴이 아니다 — 표지와 명령이 있어야 한다";
                return false;
            }

            string[] commandArgs = new string[args.Count - 2];

            for (int i = 2; i < args.Count; i++)
                commandArgs[i - 2] = args[i];

            at = new AtCommand(args[0], new StageCommand(args[1], commandArgs, source));
            return true;
        }

        // <<gap 앵커 길이>>에서 gap 뒤의 토큰을 읽는다. 길이는 1.5s · 12fr 꼴.
        public static bool TryReadGap(IReadOnlyList<string> args, string source, out GapCommand gap, out string error)
        {
            gap = default;
            error = null;

            if (args == null || args.Count != 2 || string.IsNullOrEmpty(args[0]) ||
                !DurationToken.TryParseSeconds(args[1], out float seconds))
            {
                error = "<<gap 이름 길이>>의 꼴이 아니다 — 앵커 이름과 길이(1.5s · 12fr)가 있어야 한다";
                return false;
            }

            gap = new GapCommand(args[0], seconds, source);
            return true;
        }

        // 줄의 앵커를 열리는 차례로 짓는다.
        //
        //   앞 앵커 → start → 글 표지(자리 순, 같은 자리면 글에 놓인 순) → end
        //
        // markers는 글에 놓인 순서, ats · gaps는 쓴 순서로 받는다. start · end는 명령이 없어도 언제나 넣는다.
        //
        // 잘못된 입력에도 멈추지 않고 problems에 적는다.
        //   표지가 없는 at → end에서 실행한다(번역문이 표지를 빠뜨려도 명령은 남도록)
        //   표지가 없는 gap → 버린다
        //   같은 앵커에 gap 둘 · 같은 이름의 표지 둘 → 앞의 것을 쓴다
        //   틀린 표지 이름 → 무시한다
        //   at도 gap도 없는 표지 → 무시한다(앵커를 세우지 않는다)
        public static List<LineAnchor> BuildAnchors(
            IReadOnlyList<BeatMarker> markers,
            IReadOnlyList<AtCommand> ats,
            IReadOnlyList<GapCommand> gaps = null,
            List<string> problems = null)
        {
            Dictionary<string, LineAnchor> byName = new(StringComparer.Ordinal);
            List<LineAnchor> pre = new();
            List<LineAnchor> text = new();
            Dictionary<LineAnchor, int> textOrder = new();

            for (int k = 0; k < (markers?.Count ?? 0); k++)
            {
                BeatMarker marker = markers[k];

                if (!IsValidBeatName(marker.Name))
                {
                    problems?.Add(marker.Name == EndBeat
                        ? "[beat=end/] — end는 타자기 끝의 예약 이름이라 글에 두지 않는다. 무시한다"
                        : marker.Name == StartBeat
                            ? "[beat=start/] — start는 대사창이 열리는 때의 예약 이름이라 글에 두지 않는다. 무시한다"
                            : $"[beat={marker.Name}/] — 표지 이름은 영문 소문자 · 숫자다. 무시한다");
                    continue;
                }

                if (byName.ContainsKey(marker.Name))
                {
                    problems?.Add($"[beat={marker.Name}/]가 한 줄에 둘이다 — 앞의 것을 쓴다");
                    continue;
                }

                LineAnchor anchor;

                if (marker.Position <= 0)
                {
                    anchor = new LineAnchor(marker.Name, LineAnchorKind.Pre, 0);
                    pre.Add(anchor);
                }
                else
                {
                    anchor = new LineAnchor(marker.Name, LineAnchorKind.Text, marker.Position);
                    text.Add(anchor);
                    textOrder.Add(anchor, k);
                }

                byName.Add(marker.Name, anchor);
            }

            // List.Sort는 같은 값끼리의 차례를 지키지 않는다. 자리가 같으면 글에 놓인 순서로 가른다.
            text.Sort((a, b) =>
            {
                int c = a.Position.CompareTo(b.Position);
                return c != 0 ? c : textOrder[a].CompareTo(textOrder[b]);
            });

            LineAnchor start = new(StartBeat, LineAnchorKind.Start, 0);
            LineAnchor end = new(EndBeat, LineAnchorKind.End, LineEnd);
            byName.Add(StartBeat, start);
            byName.Add(EndBeat, end);

            for (int w = 0; w < (ats?.Count ?? 0); w++)
            {
                AtCommand at = ats[w];

                if (!byName.TryGetValue(at.Beat, out LineAnchor anchor))
                {
                    problems?.Add($"{at} — 줄에 [beat={at.Beat}/]가 없다. 줄 끝에서 실행한다");
                    anchor = end;
                }

                anchor.Commands.Add(at);
            }

            HashSet<LineAnchor> gapped = new();

            for (int g = 0; g < (gaps?.Count ?? 0); g++)
            {
                GapCommand gap = gaps[g];

                if (!byName.TryGetValue(gap.Anchor, out LineAnchor anchor))
                {
                    problems?.Add($"{gap} — 줄에 [beat={gap.Anchor}/]가 없다. 간격을 버린다");
                    continue;
                }

                if (!gapped.Add(anchor))
                {
                    problems?.Add($"<<gap {gap.Anchor} …>>가 한 줄에 둘이다 — 앞의 것을 쓴다");
                    continue;
                }

                anchor.Gap = gap.Seconds;
            }

            List<LineAnchor> anchors = new(pre.Count + text.Count + 2);

            void AddUsed(List<LineAnchor> candidates)
            {
                foreach (LineAnchor anchor in candidates)
                {
                    if (anchor.Commands.Count > 0 || gapped.Contains(anchor))
                    {
                        anchors.Add(anchor);
                        continue;
                    }

                    problems?.Add($"[beat={anchor.Name}/]에 <<at {anchor.Name} …>>가 없다 — 무시한다");
                }
            }

            AddUsed(pre);
            anchors.Add(start);
            AddUsed(text);
            anchors.Add(end);

            return anchors;
        }

        // 앵커 차례대로, 같은 앵커 안에서는 쓴 순서대로 명령을 한 줄로 편다.
        public static List<AtCommand> Flatten(IReadOnlyList<LineAnchor> anchors)
        {
            List<AtCommand> commands = new();

            for (int i = 0; i < (anchors?.Count ?? 0); i++)
                commands.AddRange(anchors[i].Commands);

            return commands;
        }

        // 그 앵커에서 찍을 대사 조각. body는 화자 이름과 표지를 뺀 글이다.
        // start는 첫 글 표지 앞까지, 글 표지는 다음 글 표지 앞까지(없으면 글 끝까지). 앞 앵커 · end는 빈 글.
        public static string Segment(string body, IReadOnlyList<LineAnchor> anchors, int index)
        {
            if (string.IsNullOrEmpty(body) || anchors == null || index < 0 || index >= anchors.Count)
                return string.Empty;

            LineAnchor anchor = anchors[index];

            if (anchor.Kind != LineAnchorKind.Start && anchor.Kind != LineAnchorKind.Text)
                return string.Empty;

            int from = anchor.Kind == LineAnchorKind.Start ? 0 : Math.Min(anchor.Position, body.Length);
            int to = body.Length;

            for (int next = index + 1; next < anchors.Count; next++)
            {
                if (anchors[next].Kind != LineAnchorKind.Text)
                    continue;

                to = Math.Min(anchors[next].Position, body.Length);
                break;
            }

            return from < to ? body.Substring(from, to - from) : string.Empty;
        }
    }
}