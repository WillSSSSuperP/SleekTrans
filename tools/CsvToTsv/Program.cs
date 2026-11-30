using System.Text;
using System.Text.RegularExpressions;

Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

var input = args[0];
var output = args[1];

var bytes = File.ReadAllBytes(input);
var strict = new UTF8Encoding(false, true);
bool looksUtf8 = true;
try { strict.GetString(bytes, 0, Math.Min(bytes.Length, 1_000_000)); }
catch { looksUtf8 = false; }

string text = looksUtf8
    ? new UTF8Encoding(false).GetString(bytes)
    : Encoding.GetEncoding(54936).GetString(bytes);   // GB18030
Console.WriteLine("encoding=" + (looksUtf8 ? "utf-8" : "gb18030"));

var lines = text.Split('\n');
var sb = new StringBuilder();
int kept = 0, total = 0;
var wordRe = new Regex(@"^[a-z][a-z'\-]{1,20}$");

foreach (var rawLine in lines)
{
    var line = rawLine.TrimEnd('\r');
    if (line.Length == 0) continue;

    var fields = SplitCsv(line);
    if (fields.Count < 4) continue;
    total++;

    var word = fields[0].Trim().ToLowerInvariant();
    if (!wordRe.IsMatch(word)) continue;

    var tr = fields[3].Replace("\\n", "\n");
    var first = FirstSense(tr);
    if (first.Length == 0) continue;

    sb.Append(word).Append('\t').Append(first).Append('\n');
    kept++;
}

File.WriteAllText(output, sb.ToString(), new UTF8Encoding(false));
Console.WriteLine($"rows={total} kept={kept} out={output}");

static List<string> SplitCsv(string line)
{
    var result = new List<string>();
    var cur = new StringBuilder();
    bool quoted = false;

    for (int i = 0; i < line.Length; i++)
    {
        char c = line[i];
        if (quoted)
        {
            if (c == '"')
            {
                if (i + 1 < line.Length && line[i + 1] == '"') { cur.Append('"'); i++; }
                else quoted = false;
            }
            else cur.Append(c);
        }
        else
        {
            if (c == '"') quoted = true;
            else if (c == ',') { result.Add(cur.ToString()); cur.Clear(); }
            else cur.Append(c);
        }
    }

    result.Add(cur.ToString());
    return result;
}

static string FirstSense(string translation)
{
    var s = translation.Replace("\r", " ");
    foreach (var sep in new[] { "\n", "；", ";", "，", "," })
    {
        int i = s.IndexOf(sep, StringComparison.Ordinal);
        if (i > 0) s = s[..i];
    }

    s = s.Trim().TrimStart('n', 'v', 'a', 'd', 'p', 'c', 'i', 't', 'r', 'e', 'o', 'j', 'b', '.', ' ');
    s = s.Trim().Trim('…', '.', '。', ' ');

    if (s.Length > 12) s = s[..12];

    bool hasCjk = s.Any(c => c >= 0x4E00 && c <= 0x9FFF);
    return hasCjk ? s : "";
}


