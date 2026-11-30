using System.Text.RegularExpressions;

namespace SleekTrans;

/// <summary>
/// Turns a dictionary gloss or model answer into plain text.
/// Deliberately conservative: only annotations are removed, never the meaning itself.
/// "YoloMouse - Cursor Changer" and "因为您最近玩过 Wallpaper Engine：壁纸引擎" must survive intact.
/// </summary>
internal static class OutputText
{
    /// <summary>[地名] 【医】 〔日语〕 ［n］ —— always tags, drop them.</summary>
    private static readonly Regex TagGroups = new(
        @"\[[^\[\]]{0,24}\]|【[^【】]{0,24}】|〔[^〔〕]{0,24}〕|［[^［］]{0,24}］",
        RegexOptions.Compiled);

    /// <summary>Only latin parenthetical asides, e.g. "(Settings)" "(BATTLEGROUNDS)".</summary>
    private static readonly Regex LatinParens = new(
        @"[（(]\s*[A-Za-z0-9 .,'&/\-]{1,24}\s*[）)]",
        RegexOptions.Compiled);

    private static readonly Regex PartOfSpeech = new(
        @"^\s*(?:n|v|vt|vi|adj|adv|prep|conj|pron|num|art|int|aux|abbr|pl)\s*\.\s*",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex Spaces = new(@"[ \t\u3000]+", RegexOptions.Compiled);
    private static readonly Regex HasAsciiLetter = new("[A-Za-z]", RegexOptions.Compiled);

    private const string EdgeJunk = " \t\u3000-—–·|,，:：;；";

    public static string Clean(string? input)
    {
        if (string.IsNullOrEmpty(input)) return input ?? "";

        var original = input;
        var s = input;

        // 1. 标注块
        for (int guard = 0; guard < 8; guard++)
        {
            var before = s;
            s = TagGroups.Replace(s, " ");
            if (s == before) break;
        }

        // 2. 纯英文的括号补充说明（(Settings)）——保留中文括号里的解释（（马铃薯））
        s = LatinParens.Replace(s, " ");

        // 3. 词性前缀 n. / adj. / vt.
        s = PartOfSpeech.Replace(s, "");

        // 4. 没闭合的括号：从那里截断（OCR 常见的残缺）
        foreach (var (open, close) in new[] { ("(", ")"), ("（", "）"), ("[", "]"), ("【", "】") })
        {
            int i = s.IndexOf(open, StringComparison.Ordinal);
            if (i >= 0 && s.IndexOf(close, i, StringComparison.Ordinal) < 0)
                s = s[..i];
        }

        // 5. 空白归一 + 两端连接符
        s = Spaces.Replace(s, " ").Trim().Trim(EdgeJunk.ToCharArray());

        // 6. 只有「整句中文、且用中文义项分隔符」时才取第一个义项。
        //    "装备；武器" -> "装备"，但 "YoloMouse - Cursor Changer" 这类一律不动。
        if (s.Length <= 30 && !HasAsciiLetter.IsMatch(s))
        {
            foreach (var sep in new[] { "；", "、" })
            {
                int i = s.IndexOf(sep, StringComparison.Ordinal);
                if (i > 0)
                {
                    s = s[..i].Trim().Trim(EdgeJunk.ToCharArray());
                    break;
                }
            }
        }

        s = Spaces.Replace(s, " ").Trim().Trim(EdgeJunk.ToCharArray());

        // 7. 清空了就显示原文，绝不显示空白
        return s.Length == 0 ? original.Trim() : s;
    }

    public static bool Differs(string? before, string? after)
        => !string.Equals(before, after, StringComparison.Ordinal);
}
