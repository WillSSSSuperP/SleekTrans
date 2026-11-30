using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SleekTrans;

/// <summary>Japanese dictionary path: render a line, OCR it, then translate purely from the table.</summary>
internal static class JaTest
{
    private static readonly string[] Lines =
    {
        "瑷畾",
        "瑁呭倷",
        "瀹熺妇",
        "瀹濈",
        "鍐掗櫤銈掔稓銇戙倠",
    };

    public static int Run(string[] args)
    {
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }

        var cfg = Config.Load();
        string model = args.Length > 1 && !args[1].StartsWith("--") ? args[1] : cfg.ResolveModelPath();

        Console.WriteLine($"ja dictionary: {JaDictionary.FilePath} exists={JaDictionary.Available} entries={JaDictionary.Count}");
        if (!JaDictionary.Available) return 3;

        int ok = 0;
        using var ocr = new OcrService();
        var translator = new LLamaSharpTranslatorShim(model, cfg);

        foreach (var line in Lines)
        {
            var img = Render(line);
            var (text, lang, score) = ocr.RecognizeAuto(img);

            // same order as the app: model first, Japanese dictionary only if the model fails
            string? guess = translator.Label(text);
            bool usable = guess is not null && AppHost.IsUsableLabelGuess(guess, text);
            var (zh, _) = JaDictionary.Translate(text);

            string final = usable ? guess! : zh;
            bool good = final.Any(c => c is >= '\u4E00' and <= '\u9FFF');
            if (good) ok++;

            Console.WriteLine($"  ocr({lang},{score:F2}): {text}");
            Console.WriteLine($"     model='{guess}' usable={usable}  dict='{zh}'");
            Console.WriteLine($"     -> {final}");
        }

        Console.WriteLine($"ok={ok}/{Lines.Length}");
        Console.WriteLine(ok == Lines.Length ? "RESULT=PASS" : "RESULT=FAIL");
        return ok == Lines.Length ? 0 : 2;
    }

    private sealed class LLamaSharpTranslatorShim
    {
        private readonly Translator _t;

        public LLamaSharpTranslatorShim(string model, Config cfg)
        {
            cfg.Translator = "local";
            cfg.LocalModelPath = model;
            _t = new Translator(cfg);
        }

        public string? Label(string text)
        {
            try { return _t.TranslateLabelAsync(text).GetAwaiter().GetResult(); }
            catch { return null; }
        }
    }

    private static BitmapSource Render(string text)
    {
        const int w = 1000, h = 120;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x22, 0x24, 0x2B)), null, new Rect(0, 0, w, h));
            var typeface = new Typeface(new FontFamily("Yu Gothic UI, MS Gothic, Meiryo, Microsoft YaHei"),
                FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                typeface, 30, Brushes.White, 1.0);
            dc.DrawText(ft, new Point(20, 34));
        }

        var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(visual);
        bmp.Freeze();
        return bmp;
    }
}

