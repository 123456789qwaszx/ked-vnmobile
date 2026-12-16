namespace St.Authoring.Composing;

/// <summary>대사의 낱말 하나 — 띄어쓰기로 나눈 것.</summary>
/// <param name="Index">글의 몇째 낱말인가(0부터).</param>
/// <param name="Position">화자를 뺀 글에서 낱말이 시작하는 자리 — 박자를 놓으면 이 글자가 드러나기 직전에 열린다.</param>
/// <param name="Text">낱말 그대로(문장 부호까지).</param>
/// <param name="Label">화면에 쓰는 이름 — 앞뒤의 문장 부호 · 따옴표를 뺐다(「됩니다.」 → 「됩니다」). 빼고 남는 것이 없으면 낱말 그대로.</param>
public sealed record WordSpot(int Index, int Position, string Text, string Label);

/// <summary>
/// 대사를 낱말로 나눈다(docs/PLAN.md §2.24) — 연출가는 박자의 이름(a · b)을 보지 않고 낱말을 골라 연출을 넣는다.
/// 박자는 낱말의 첫머리에만 놓는다. 순수 함수다.
/// </summary>
public static class BeatWords
{
    private static readonly char[] Marks = ['.', ',', '!', '?', '…', '~', ':', ';', '"', '\'', '「', '」', '『', '』', '(', ')', '[', ']', '“', '”', '‘', '’', '·', '-', '—'];

    /// <summary>글의 낱말 — 띄어쓰기(빈칸 · 탭 · 줄바꿈)로 나눈다. 빈 글이면 빈 목록.</summary>
    public static IReadOnlyList<WordSpot> Split(string body)
    {
        ArgumentNullException.ThrowIfNull(body);

        List<WordSpot> words = [];
        int i = 0;

        while (i < body.Length)
        {
            while (i < body.Length && char.IsWhiteSpace(body[i]))
            {
                i++;
            }

            int start = i;

            while (i < body.Length && !char.IsWhiteSpace(body[i]))
            {
                i++;
            }

            if (i > start)
            {
                string text = body[start..i];
                string label = text.Trim(Marks);
                words.Add(new WordSpot(words.Count, start, text, label.Length > 0 ? label : text));
            }
        }

        return words;
    }

    /// <summary>
    /// 그 자리(박자의 자리)가 든 낱말 — 낱말 사이의 띄어쓰기면 다음 낱말. 마지막 낱말 뒤(글 끝)면 null.
    /// </summary>
    public static WordSpot? WordAt(IReadOnlyList<WordSpot> words, int position)
    {
        ArgumentNullException.ThrowIfNull(words);

        WordSpot? found = null;

        foreach (WordSpot word in words)
        {
            if (word.Position > position)
            {
                return found is not null && position < found.Position + found.Text.Length ? found : word;
            }

            found = word;
        }

        return found is not null && position < found.Position + found.Text.Length ? found : null;
    }

    /// <summary>글 조각의 첫 낱말의 이름 — 타임라인의 핀 · 앵커의 이름에 쓴다. 낱말이 없으면 null.</summary>
    public static string? FirstLabel(string text)
        => Split(text ?? string.Empty) is [var first, ..] ? first.Label : null;
}
