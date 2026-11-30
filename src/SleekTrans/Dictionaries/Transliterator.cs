using System.Text;

namespace SleekTrans;

/// <summary>
/// Last-resort transliteration: turns any latin word into Chinese characters so the result
/// is never English. It is phonetic, not semantic — used only when the term table and the
/// model both fail to produce Chinese.
/// </summary>
internal static class Transliterator
{
    private static readonly (string L, string Z)[] Rules =
    {
        // longest first
        ("tion", "申"), ("sion", "申"), ("ough", "奥"), ("augh", "奥"), ("eigh", "艾"),
        ("tch", "奇"), ("dge", "吉"), ("ing", "英"), ("igh", "艾"), ("ck", "克"),
        ("ch", "奇"), ("sh", "什"), ("th", "斯"), ("ph", "夫"), ("wh", "沃"), ("qu", "库"),
        ("gh", "格"), ("kn", "恩"), ("wr", "尔"), ("mb", "姆"), ("ng", "恩"),
        ("oo", "乌"), ("ee", "伊"), ("ea", "伊"), ("ai", "艾"), ("ay", "艾"), ("ey", "艾"),
        ("oa", "奥"), ("ou", "奥"), ("ow", "奥"), ("oi", "奥伊"), ("oy", "奥伊"),
        ("au", "奥"), ("aw", "奥"), ("ei", "艾"), ("ie", "伊"), ("ue", "乌埃"),
        ("ia", "亚"), ("io", "伊奥"), ("ua", "瓦"), ("eo", "伊奥"),
        ("a", "阿"), ("e", "艾"), ("i", "伊"), ("o", "奥"), ("u", "乌"), ("y", "伊"),
        ("b", "布"), ("c", "克"), ("d", "德"), ("f", "夫"), ("g", "格"), ("h", "赫"),
        ("j", "杰"), ("k", "克"), ("l", "尔"), ("m", "姆"), ("n", "恩"), ("p", "普"),
        ("q", "奇"), ("r", "瑞"), ("s", "斯"), ("t", "特"), ("v", "维"), ("w", "维"),
        ("x", "克斯"), ("z", "兹"),
    };

    public static string FromLatin(string word)
    {
        var sb = new StringBuilder();
        int i = 0;
        var lower = word.ToLowerInvariant();

        while (i < lower.Length)
        {
            if (!char.IsLetter(lower[i]))
            {
                i++;
                continue;
            }

            bool matched = false;
            foreach (var (l, z) in Rules)
            {
                if (i + l.Length <= lower.Length && lower.AsSpan(i, l.Length).SequenceEqual(l))
                {
                    AppendOnce(sb, z);
                    i += l.Length;
                    matched = true;
                    break;
                }
            }

            if (!matched) i++;
        }

        return sb.ToString();
    }

    private static void AppendOnce(StringBuilder sb, string syllable)
    {
        // avoid "克克克" and repeated vowels from double letters
        if (sb.Length >= syllable.Length &&
            sb.ToString(sb.Length - syllable.Length, syllable.Length) == syllable)
            return;

        sb.Append(syllable);
    }
}
