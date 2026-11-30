using System.Diagnostics;
using System.Windows.Media.Imaging;

namespace SleekTrans;

/// <summary>Pure dictionary path: no model, must return Chinese for any latin label.</summary>
internal static class TermTest
{
    private static readonly string[] Cases =
    {
        "NVIDIA App", "Blockbench", "Plain Craft 2", "Android Studio",
        "Cyberpunk 2077", "Elden Ring", "Baldur's Gate 3", "OBS Studio",
        "Notepad++", "Zyxware", "Monster Hunter", "Octopath Traveler",
        "Save Game", "New Game", "Full Screen", "Achievements", "Witcher 3"
    };

    public static int Run()
    {
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }

        var sw = Stopwatch.StartNew();
        Console.WriteLine($"dictionary file: {WordDictionary.FilePath}");
        Console.WriteLine($"dictionary entries: {WordDictionary.Count}  (load {sw.ElapsedMilliseconds}ms)");

        int ok = 0;
        foreach (var c in Cases)
        {
            var text = TermDictionary.ForceChinese(c);
            bool hasChinese = text.Any(ch => ch is >= '\u4E00' and <= '\u9FFF');
            if (hasChinese) ok++;

            Console.WriteLine($"  {c,-20} -> {text,-24} chinese={hasChinese}");
        }

        Console.WriteLine($"chinese={ok}/{Cases.Length}");
        Console.WriteLine(ok == Cases.Length ? "RESULT=PASS" : "RESULT=FAIL");
        return ok == Cases.Length ? 0 : 2;
    }
}
