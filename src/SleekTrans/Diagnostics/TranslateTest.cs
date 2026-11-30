using System.Diagnostics;
using System.IO;

namespace SleekTrans;

internal static class TranslateTest
{
    private static readonly (string Lang, string Text)[] Cases =
    {
        ("ja", "この先は危険だぞ。装備を整えてから来い。"),
        ("ja", "宝箱には古い鍵が入っていた。"),
        ("en", "The road ahead is dangerous. Come back when you are ready."),
        ("en", "Welcome to the border town, traveler."),
    };

    public static int Run(string[] args)
        // never block the WPF dispatcher thread while decoding
        => Task.Run(() => RunCore(args)).GetAwaiter().GetResult();

    private static int RunCore(string[] args)
    {
        var cfg = Config.Load();
        string path = args.Length > 1 && !args[1].StartsWith("--") ? args[1] : cfg.ResolveModelPath();

        Console.WriteLine($"model={path}");
        if (!File.Exists(path))
        {
            Console.WriteLine("RESULT=FAIL missing model file");
            return 3;
        }

        Console.WriteLine($"size_MB={new FileInfo(path).Length / 1024.0 / 1024.0:F1} threads={cfg.Threads} cores={Environment.ProcessorCount}");

        using var translator = new LocalTranslator(path, cfg.Threads);
        bool ok = true;

        foreach (var (lang, text) in Cases)
        {
            var sw = Stopwatch.StartNew();
            string result;
            try
            {
                result = translator.TranslateAsync(text).GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[{lang}] EXCEPTION {ex.GetType().Name}: {ex.Message}");
                ok = false;
                continue;
            }
            sw.Stop();

            bool good = !string.IsNullOrWhiteSpace(result)
                        && !result.StartsWith('[')
                        && result != text;
            ok &= good;

            Console.WriteLine($"[{lang}] {sw.ElapsedMilliseconds}ms ok={good}");
            Console.WriteLine($"   in : {text}");
            Console.WriteLine($"   out: {result}");
        }

        Console.WriteLine(ok ? "RESULT=PASS" : "RESULT=FAIL");
        return ok ? 0 : 2;
    }
}
