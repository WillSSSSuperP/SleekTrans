using System.IO;
using System.Text;

namespace SleekTrans;

/// <summary>
/// Word-level en→zh lookup backed by a shipped dictionary file (models/dict/en-zh.tsv).
/// Gives real literal translation: blockbench -> block + bench -> 方块工作台.
/// Falls back to the small built-in table when the file is missing.
/// </summary>
internal static class WordDictionary
{
    private static Dictionary<string, string>? _words;
    private static readonly object Gate = new();

    public static string FilePath => Path.Combine(AppContext.BaseDirectory, "models", "dict", "en-zh.tsv");

    public static bool Available => File.Exists(FilePath);

    public static int Count => Load().Count;

    private static Dictionary<string, string> Load()
    {
        if (_words is not null) return _words;

        lock (Gate)
        {
            if (_words is not null) return _words;

            var table = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (File.Exists(FilePath))
                {
                    foreach (var line in File.ReadLines(FilePath, Encoding.UTF8))
                    {
                        int tab = line.IndexOf('\t');
                        if (tab <= 0) continue;

                        var key = line[..tab].Trim();
                        var value = line[(tab + 1)..].Trim();
                        if (key.Length is 0 or > 24 || value.Length is 0 or > 24) continue;

                        table[key] = value;
                    }
                }
            }
            catch
            {
                // a broken file must not take the app down
            }

            Log.Write($"word dictionary loaded: {table.Count} entries (file={(File.Exists(FilePath) ? "yes" : "no")})");
            _words = table;
            return _words;
        }
    }

    public static bool TryGet(string word, out string chinese)
    {
        var table = Load();
        if (table.TryGetValue(word, out chinese!)) return true;

        chinese = "";
        return false;
    }

    /// <summary>Longest-match segmentation over the big dictionary, e.g. "blockbench".</summary>
    public static string? Segment(string word)
    {
        var table = Load();
        if (table.Count == 0) return null;
        if (word.Length < 6) return null;   // too short to be a compound

        var pieces = new List<string>();
        int i = 0;

        while (i < word.Length)
        {
            int take = 0;
            string? found = null;

            // every piece must be at least 4 letters, otherwise random strings get chopped
            // into nonsense ("NMIDIA" -> 国防情报局)
            for (int len = Math.Min(word.Length - i, 20); len >= 4; len--)
            {
                if (table.TryGetValue(word.Substring(i, len), out var zh))
                {
                    take = len;
                    found = zh;
                    break;
                }
            }

            if (found is null) return null;

            pieces.Add(found);
            i += take;
        }

        return pieces.Count > 0 ? string.Concat(pieces) : null;
    }
}
