using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

/// <summary>
/// Builds ja-zh.tsv from JMdict_e.gz (Japanese鈫扙nglish) + en-zh.tsv (English鈫扖hinese).
/// Tolerates a truncated gz so a half-downloaded dictionary still produces something usable.
/// </summary>
internal static class Program
{
    private static readonly Dictionary<string, string> EnZh = new(StringComparer.OrdinalIgnoreCase);

    private static int Main(string[] args)
    {
        string gzPath = args[0];
        string enZhPath = args[1];
        string outPath = args[2];

        foreach (var line in File.ReadLines(enZhPath, new UTF8Encoding(false)))
        {
            int tab = line.IndexOf('\t');
            if (tab > 0) EnZh[line[..tab]] = line[(tab + 1)..];
        }
        Console.WriteLine($"en-zh entries: {EnZh.Count}");

        string xml = Decompress(gzPath);
        Console.WriteLine($"xml chars: {xml.Length}");

        int rootIdx = xml.IndexOf("<JMdict", StringComparison.Ordinal);
        if (rootIdx > 0) xml = xml[rootIdx..];      // drop DOCTYPE / DTD entirely
        xml = xml.Replace("&", "＆");

        int lastEntry = xml.LastIndexOf("</entry>", StringComparison.Ordinal);
        if (lastEntry > 0) xml = xml[..(lastEntry + "</entry>".Length)] + "</JMdict>";

        var map = new Dictionary<string, (string Zh, bool Common)>(StringComparer.Ordinal);
        int entries = 0, mapped = 0;

        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, IgnoreComments = true };
        using var reader = XmlReader.Create(new StringReader(xml), settings);

        var forms = new List<string>();
        bool common = false;
        string? gloss = null;

        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element)
            {
                switch (reader.Name)
                {
                    case "entry":
                        forms = new List<string>();
                        common = false;
                        gloss = null;
                        break;

                    case "keb":
                    case "reb":
                        var form = reader.ReadElementContentAsString().Trim();
                        if (form.Length > 0) forms.Add(form);
                        break;

                    case "ke_pri":
                    case "re_pri":
                        common = true;
                        break;

                    case "gloss":
                        if (gloss is null)
                        {
                            var lang = reader.GetAttribute("xml:lang");
                            var text = reader.ReadElementContentAsString().Trim();
                            if ((lang is null || lang == "eng") && text.Length > 0) gloss = text;
                        }
                        break;
                }
            }
            else if (reader.NodeType == XmlNodeType.EndElement && reader.Name == "entry")
            {
                entries++;
                if (gloss is not null)
                {
                    var zh = ToChinese(gloss);
                    if (zh is not null)
                    {
                        mapped++;
                        foreach (var f in forms)
                        {
                            if (f.Length is 0 or > 12) continue;
                            if (map.TryGetValue(f, out var existing) && (existing.Common || !common)) continue;
                            map[f] = (zh, common);
                        }
                    }
                }
            }
        }

        Console.WriteLine($"entries={entries} mapped={mapped} keys={map.Count}");

        var sb = new StringBuilder(map.Count * 24);
        foreach (var (key, value) in map.OrderByDescending(kv => kv.Value.Common))
            sb.Append(key).Append('\t').Append(value.Zh).Append('\n');

        File.WriteAllText(outPath, sb.ToString(), new UTF8Encoding(false));
        Console.WriteLine($"wrote {outPath} ({new FileInfo(outPath).Length / 1024.0 / 1024.0:F1} MB)");
        return map.Count > 0 ? 0 : 2;
    }

    private static string Decompress(string path)
    {
        var sb = new StringBuilder();
        try
        {
            using var file = File.OpenRead(path);
            using var gzip = new GZipStream(file, CompressionMode.Decompress);
            using var reader = new StreamReader(gzip, Encoding.UTF8);
            var buffer = new char[81920];
            int n;
            while ((n = reader.Read(buffer, 0, buffer.Length)) > 0)
                sb.Append(buffer, 0, n);
        }
        catch (Exception ex)
        {
            Console.WriteLine("partial read: " + ex.GetType().Name);
        }

        return sb.ToString();
    }

    private static string? ToChinese(string gloss)
    {
        var g = gloss.Trim();

        if (g.StartsWith("to ", StringComparison.OrdinalIgnoreCase)) g = g[3..];
        while (g.StartsWith('(') || g.StartsWith('['))
        {
            int close = g.IndexOfAny(new[] { ')', ']' });
            if (close <= 0) break;
            g = g[(close + 1)..].Trim();
        }

        foreach (var sep in new[] { ";", ",", " (" })
        {
            int idx = g.IndexOf(sep, StringComparison.Ordinal);
            if (idx > 0) g = g[..idx];
        }

        g = g.Trim().TrimEnd('.');
        if (g.Length == 0) return null;

        if (EnZh.TryGetValue(g, out var direct)) return Clean(direct);

        var words = g.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length is 0 or > 3) return null;

        var parts = new List<string>();
        foreach (var w in words)
        {
            var word = w.Trim('.', ',', ';', ':', '\'', '"');
            if (word.Length == 0) continue;
            if (EnZh.TryGetValue(word, out var zh)) parts.Add(zh);
            else if (TrySegment(word, out var seg)) parts.Add(seg);
            else return null;
        }

        return parts.Count > 0 ? string.Concat(parts) : null;
    }

    private static bool TrySegment(string word, out string result)
    {
        var pieces = new List<string>();
        int i = 0;
        while (i < word.Length)
        {
            int take = 0;
            string? found = null;
            for (int len = Math.Min(word.Length - i, 20); len >= 3; len--)
            {
                if (EnZh.TryGetValue(word.Substring(i, len), out var zh)) { take = len; found = zh; break; }
            }
            if (found is null) { result = ""; return false; }
            pieces.Add(found);
            i += take;
        }
        result = string.Concat(pieces);
        return pieces.Count > 0;
    }

    private static string Clean(string s)
    {
        var t = s.Trim().TrimStart('n', 'v', 'a', 'd', 'p', 'c', 'i', 't', 'r', 'e', 'o', 'j', 'b', '.', ' ').Trim();
        if (t.Length > 10) t = t[..10];
        return t;
    }
}


