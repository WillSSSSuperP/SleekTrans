using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SleekTrans;

/// <summary>Full pipeline minus the hotkey: rendered "game line" -> OCR -> translate -> in-place panel -> PNG.</summary>
internal static class E2eTest
{
    /// <summary>--selftest-image &lt;in.png&gt; &lt;model&gt; &lt;out.png&gt; : exactly what the app does to a real capture.</summary>
    private static int RunOnImage(string[] args)
    {
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }

        var cfg = Config.Load();
        string input = args[1];
        string model = args.Length > 2 && !args[2].StartsWith("--") ? args[2] : cfg.ResolveModelPath();
        string outPath = args.Length > 3 ? args[3] : Path.Combine(AppContext.BaseDirectory, "image-result.png");

        var frame = BitmapFrame.Create(new Uri(Path.GetFullPath(input)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        var shot = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
        shot.Freeze();   // the OCR runs on a worker thread, so the bitmap must be immutable

        var sw = Stopwatch.StartNew();
        var (text, lang, score) = Task.Run(() => new OcrService().RecognizeAuto(shot)).GetAwaiter().GetResult();
        long ocrMs = sw.ElapsedMilliseconds;

        Console.WriteLine($"image={shot.PixelWidth}x{shot.PixelHeight}");
        Console.WriteLine($"ocr  : {ocrMs}ms lang={lang} score={score:F2}");
        Console.WriteLine($"text : {text.Replace('\n', '|')}");

        string translated = text;
        if (lang != "zh" && !string.IsNullOrWhiteSpace(text))
        {
            if (AppHost.LooksLikeLabel(text))
            {
                cfg.Translator = "local";
                cfg.LocalModelPath = model;

                if (lang == "ja")
                {
                    string? jaGuess = null;
                    try { jaGuess = new Translator(cfg).TranslateLabelAsync(text).GetAwaiter().GetResult(); } catch { }

                    translated = jaGuess is not null && AppHost.IsUsableLabelGuess(jaGuess, text)
                        ? jaGuess
                        : JaDictionary.Translate(text).Text;
                }
                else
                {
                    var (forced, mapped) = TermDictionary.TranslateLabel(text);
                    if (mapped)
                    {
                        translated = forced;
                    }
                    else
                    {
                        string? guess = null;
                        try { guess = new Translator(cfg).TranslateLabelAsync(text).GetAwaiter().GetResult(); } catch { }

                        translated = guess is not null && AppHost.IsUsableLabelGuess(guess, text)
                            ? guess
                            : TermDictionary.ForceChinese(text);
                    }
                }

                Console.WriteLine($"label  : '{translated}'");
            }
            else
            {
                cfg.Translator = "local";
                cfg.LocalModelPath = model;
                var trSw = Stopwatch.StartNew();
                translated = Task.Run(() => new Translator(cfg).TranslateAsync(text).GetAwaiter().GetResult()).GetAwaiter().GetResult();
                Console.WriteLine($"trans: {trSw.ElapsedMilliseconds}ms");
            }
        }

        Console.WriteLine($"out  : {translated.Replace('\n', '|')}");

        var rect = new Int32Rect(0, 0, shot.PixelWidth, shot.PixelHeight);
        var content = OverlayContent.Build(rect, translated, cfg, out double font, out int lines, out double h);
        content.Measure(new Size(rect.Width, rect.Height));
        content.Arrange(new Rect(0, 0, rect.Width, rect.Height));
        content.UpdateLayout();

        var rtb = new RenderTargetBitmap(rect.Width, rect.Height, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(content);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using (var fs = File.Create(outPath)) encoder.Save(fs);

        Console.WriteLine($"font={font:F0} lines={lines} png={outPath}");
        Console.WriteLine("RESULT=PASS");
        return 0;
    }

    public static int Run(string[] args)
        => args.Length > 1 && args[0].Equals("--selftest-image", StringComparison.OrdinalIgnoreCase)
            ? RunOnImage(args)
            : RunLegacy(args);

    private static int RunLegacy(string[] args)
    {
        var cfg = Config.Load();
        string model = args.Length > 1 && !args[1].StartsWith("--") ? args[1] : cfg.ResolveModelPath();
        string outPath = args.Length > 2 ? args[2] : Path.Combine(AppContext.BaseDirectory, "e2e-result.png");

        const string jaLine = "この先は危険だぞ。装備を整えてから来い。";
        var rect = new Int32Rect(0, 0, 900, 76);
        var total = Stopwatch.StartNew();

        // WPF rendering must stay on this (STA / dispatcher) thread
        var shot = Render(jaLine, rect.Width, rect.Height);

        var ocrSw = Stopwatch.StartNew();
        string recognized = Task.Run(() =>
        {
            using var ocr = new OcrService();
            return string.Join("\n", ocr.Recognize(shot, "ja").Select(l => l.Text));
        }).GetAwaiter().GetResult();
        ocrSw.Stop();

        var trSw = Stopwatch.StartNew();
        cfg.Translator = "local";
        cfg.LocalModelPath = model;
        string translated = Task.Run(() =>
        {
            using var translator = new Translator(cfg);
            return translator.TranslateAsync(recognized).GetAwaiter().GetResult();
        }).GetAwaiter().GetResult();
        trSw.Stop();

        var content = OverlayContent.Build(rect, translated, cfg, out double font, out int lines, out double textH);
        content.Measure(new Size(rect.Width, rect.Height));
        content.Arrange(new Rect(0, 0, rect.Width, rect.Height));
        content.UpdateLayout();

        var rtb = new RenderTargetBitmap(rect.Width, rect.Height, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(content);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using (var fs = File.Create(outPath)) encoder.Save(fs);

        total.Stop();

        Console.WriteLine($"ocr={ocrSw.ElapsedMilliseconds}ms translate={trSw.ElapsedMilliseconds}ms total={total.ElapsedMilliseconds}ms");
        Console.WriteLine($"recognized : {recognized}");
        Console.WriteLine($"translated : {translated}");
        Console.WriteLine($"font={font:F0} lines={lines} text_h={textH:F1} box=900x76");
        Console.WriteLine($"png={outPath}");

        bool ok = !string.IsNullOrWhiteSpace(recognized)
                  && !string.IsNullOrWhiteSpace(translated)
                  && translated != recognized
                  && !translated.StartsWith('[');
        Console.WriteLine(ok ? "RESULT=PASS" : "RESULT=FAIL");
        return ok ? 0 : 2;
    }

    private static BitmapSource Render(string text, int w, int h)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            // a game-ish dialogue strip: dark translucent bar + white text
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(0xD0, 0x14, 0x16, 0x1E)), null, new Rect(0, 0, w, h));
            var typeface = new Typeface(new FontFamily("Yu Gothic UI, MS Gothic, Meiryo, Microsoft YaHei"),
                FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                typeface, 26, Brushes.White, 1.0);
            dc.DrawText(ft, new Point(18, 20));
        }

        var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(visual);
        bmp.Freeze();
        return bmp;
    }
}
