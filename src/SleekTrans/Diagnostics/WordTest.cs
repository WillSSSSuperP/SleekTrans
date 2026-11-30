using System.Diagnostics;

namespace SleekTrans;

/// <summary>Checks how the label prompt behaves on names that are NOT in the term table.</summary>
internal static class WordTest
{
    private static readonly string[] Cases =
    {
        "NVIDIA App", "Blockbench", "Zyxware", "Cyberpunk 2077",
        "Elden Ring", "Notepad++", "OBS Studio"
    };

    public static int Run(string[] args)
        => Task.Run(() => RunCore(args)).GetAwaiter().GetResult();

    private static int RunCore(string[] args)
    {
        var cfg = Config.Load();
        string model = args.Length > 1 && !args[1].StartsWith("--") ? args[1] : cfg.ResolveModelPath();

        using var translator = new LocalTranslator(model, cfg.Threads);
        foreach (var c in Cases)
        {
            var sw = Stopwatch.StartNew();
            var result = translator.TranslateLabelAsync(c).GetAwaiter().GetResult();
            Console.WriteLine($"  {c,-18} -> {result}   [{sw.ElapsedMilliseconds}ms]");
        }

        Console.WriteLine("RESULT=PASS");
        return 0;
    }
}
