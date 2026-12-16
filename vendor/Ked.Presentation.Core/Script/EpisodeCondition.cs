using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Ked.Presentation.Core
{
    /// <summary>스탯과 값을 견주는 법 — 디렉터가 내는 다섯이다(&gt;= · &lt;= · &gt; · &lt; · ==).</summary>
    public enum EpisodeComparison
    {
        AtLeast = 0,
        AtMost = 1,
        Above = 2,
        Below = 3,
        Exactly = 4,
    }

    /// <summary>조건의 항 하나 — stat("키") 비교 값.</summary>
    public readonly struct EpisodeConditionTerm
    {
        public readonly string Key;
        public readonly EpisodeComparison Comparison;
        public readonly int Value;

        public EpisodeConditionTerm(string key, EpisodeComparison comparison, int value)
        {
            Key = key;
            Comparison = comparison;
            Value = value;
        }

        public bool IsMetBy(int stat) => Comparison switch
        {
            EpisodeComparison.AtLeast => stat >= Value,
            EpisodeComparison.AtMost => stat <= Value,
            EpisodeComparison.Above => stat > Value,
            EpisodeComparison.Below => stat < Value,
            _ => stat == Value,
        };
    }

    /// <summary>
    /// 에피소드가 도는 조건 — 노드 전체를 감싼 &lt;&lt;if 식&gt;&gt;의 식이다(약속 S2).
    /// 굽기가 읽고(TryParse — 못 읽는 식은 그 에피소드를 굽지 않는다), 에피소드에 들어설 때 한 번 푼다(IsMet — 약속 S4).
    ///
    /// 받는 꼴 — 디렉터의 내보내기(ConditionYarnTranslator · YarnSyntax)가 내는 것과 같다:
    ///   true · false
    ///   stat("키") 비교 정수 [&amp;&amp; stat("키") 비교 정수 …]     비교는 &gt;= · &lt;= · &gt; · &lt; · ==
    /// 키는 따옴표 안의 글 그대로다 — \" 와 \\ 만 풀어 읽는다(디렉터가 그 둘만 바꿔 적는다).
    /// 스탯을 읽는 것은 받는 함수다 — 코어는 진행을 모른다. 그 함수가 던지면(없는 키 등) 그대로 던진다.
    /// </summary>
    public sealed class EpisodeCondition
    {
        private const string StatCall = "stat(";
        private const string And = "&&";

        /// <summary>쓴 그대로의 식.</summary>
        public string Text { get; }

        /// <summary>true · false로 쓴 식이면 그 값. 항으로 쓴 식이면 null.</summary>
        public bool? Literal { get; }

        /// <summary>항 — 모두 맞아야 돈다. Literal이면 비어 있다.</summary>
        public IReadOnlyList<EpisodeConditionTerm> Terms { get; }

        private EpisodeCondition(string text, bool? literal, IReadOnlyList<EpisodeConditionTerm> terms)
        {
            Text = text;
            Literal = literal;
            Terms = terms;
        }

        /// <summary>조건이 맞나. readStat은 스탯 키 → 지금 값이다.</summary>
        public bool IsMet(Func<string, int> readStat)
        {
            if (Literal.HasValue)
                return Literal.Value;

            if (readStat == null)
                throw new ArgumentNullException(nameof(readStat));

            for (int i = 0; i < Terms.Count; i++)
            {
                if (!Terms[i].IsMetBy(readStat(Terms[i].Key)))
                    return false;
            }

            return true;
        }

        public override string ToString() => Text;

        public static bool TryParse(string text, out EpisodeCondition condition, out string error)
        {
            condition = null;
            error = null;

            string source = (text ?? string.Empty).Trim();

            if (source == "true" || source == "false")
            {
                condition = new EpisodeCondition(source, source == "true", Array.Empty<EpisodeConditionTerm>());
                return true;
            }

            List<EpisodeConditionTerm> terms = new();
            int i = 0;

            while (true)
            {
                if (!TryReadTerm(source, ref i, out EpisodeConditionTerm term, out error))
                    return false;

                terms.Add(term);
                i = SkipWhitespace(source, i);

                if (i >= source.Length)
                    break;

                if (string.CompareOrdinal(source, i, And, 0, And.Length) != 0)
                {
                    error = $"항 뒤에 '{source.Substring(i)}'가 있다 — 항은 && 로만 잇는다";
                    return false;
                }

                i += And.Length;
            }

            condition = new EpisodeCondition(source, null, terms);
            return true;
        }

        // stat("키") 비교 정수
        private static bool TryReadTerm(string s, ref int i, out EpisodeConditionTerm term, out string error)
        {
            term = default;
            error = null;

            i = SkipWhitespace(s, i);

            if (string.CompareOrdinal(s, i, StatCall, 0, StatCall.Length) != 0)
            {
                error = $"'{Rest(s, i)}' — 항은 stat(\"키\") 비교 값이다";
                return false;
            }

            i = SkipWhitespace(s, i + StatCall.Length);

            if (i >= s.Length || s[i] != '"')
            {
                error = "stat( 다음에 따옴표로 감싼 키가 없다";
                return false;
            }

            StringBuilder key = new();

            for (i++; i < s.Length && s[i] != '"'; i++)
            {
                if (s[i] == '\\' && i + 1 < s.Length)
                    i++;

                key.Append(s[i]);
            }

            if (i >= s.Length)
            {
                error = "키의 따옴표가 닫히지 않았다";
                return false;
            }

            i = SkipWhitespace(s, i + 1);

            if (i >= s.Length || s[i] != ')')
            {
                error = "stat(\"키\" 다음에 ) 가 없다";
                return false;
            }

            i = SkipWhitespace(s, i + 1);

            if (!TryReadComparison(s, ref i, out EpisodeComparison comparison))
            {
                error = $"'{Rest(s, i)}' — 비교는 >= · <= · > · < · == 다";
                return false;
            }

            i = SkipWhitespace(s, i);
            int start = i;

            if (i < s.Length && s[i] == '-')
                i++;

            while (i < s.Length && char.IsDigit(s[i]))
                i++;

            if (!int.TryParse(s.Substring(start, i - start), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int value))
            {
                error = $"'{Rest(s, start)}' — 비교할 값은 정수다";
                return false;
            }

            if (key.Length == 0)
            {
                error = "키가 비어 있다";
                return false;
            }

            term = new EpisodeConditionTerm(key.ToString(), comparison, value);
            return true;
        }

        private static bool TryReadComparison(string s, ref int i, out EpisodeComparison comparison)
        {
            comparison = default;

            string two = i + 2 <= s.Length ? s.Substring(i, 2) : string.Empty;

            switch (two)
            {
                case ">=": comparison = EpisodeComparison.AtLeast; i += 2; return true;
                case "<=": comparison = EpisodeComparison.AtMost; i += 2; return true;
                case "==": comparison = EpisodeComparison.Exactly; i += 2; return true;
            }

            if (i < s.Length && s[i] == '>') { comparison = EpisodeComparison.Above; i++; return true; }
            if (i < s.Length && s[i] == '<') { comparison = EpisodeComparison.Below; i++; return true; }

            return false;
        }

        private static int SkipWhitespace(string s, int i)
        {
            while (i < s.Length && char.IsWhiteSpace(s[i]))
                i++;

            return i;
        }

        private static string Rest(string s, int i) => i < s.Length ? s.Substring(i) : string.Empty;
    }
}
