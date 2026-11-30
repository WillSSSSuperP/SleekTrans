using System.IO;
using System.Text;

namespace SleekTrans;

/// <summary>
/// Japanese literal translation by dictionary segmentation (Japanese has no spaces, so this is
/// longest-match over a JMdict-derived table). Returns how much of the input it covered so the
/// caller can fall back to the model when the dictionary doesn't know the sentence.
/// </summary>
internal static class JaDictionary
{
    private static Dictionary<string, string>? _table;
    private static readonly object Gate = new();

    public static string FilePath => Path.Combine(AppContext.BaseDirectory, "models", "dict", "ja-zh.tsv");

    public static bool Available => File.Exists(FilePath);

    public static int Count => Load().Count;

    private static Dictionary<string, string> Load()
    {
        if (_table is not null) return _table;

        lock (Gate)
        {
            if (_table is not null) return _table;

            var table = new Dictionary<string, string>(StringComparer.Ordinal);
            try
            {
                if (File.Exists(FilePath))
                {
                    foreach (var line in File.ReadLines(FilePath, new UTF8Encoding(false)))
                    {
                        int tab = line.IndexOf('\t');
                        if (tab <= 0) continue;

                        var key = line[..tab].Trim();
                        var value = line[(tab + 1)..].Trim();
                        if (key.Length is 0 or > 12 || value.Length > 24) continue;

                        table[key] = value;   // empty value is legal: particles translate to nothing
                    }
                }
            }
            catch
            {
                // broken file must not break the app
            }

            Log.Write($"ja dictionary loaded: {table.Count} entries");
            _table = table;
            return _table;
        }
    }

    /// <summary>
    /// Segments the line and translates known pieces.
    /// coverage = translated characters / total characters (kana left over counts as uncovered).
    /// </summary>
    public static (string Text, double Coverage) Translate(string text)
    {
        var table = Load();
        if (table.Count == 0) return (text, 0);

        var sb = new StringBuilder();
        int total = 0, covered = 0;
        int i = 0;
        int maxLen = Math.Min(12, table.Count > 0 ? 12 : 1);

        while (i < text.Length)
        {
            char c = text[i];

            if (char.IsWhiteSpace(c) || char.IsPunctuation(c) || c is >= '\u3000' and <= '\u303F')
            {
                sb.Append(c);
                i++;
                continue;
            }

            int take = 0;
            string? found = null;

            for (int len = Math.Min(maxLen, text.Length - i); len >= 1; len--)
            {
                var slice = text.Substring(i, len);
                if (table.TryGetValue(slice, out var zh))
                {
                    take = len;
                    found = zh;
                    break;
                }
            }

            if (found is null)
            {
                sb.Append(c);
                total++;
                i++;
                continue;
            }

            sb.Append(found);
            total += take;
            covered += take;
            i += take;
        }

        double coverage = total == 0 ? 0 : (double)covered / total;
        return (sb.ToString(), coverage);
    }
}
