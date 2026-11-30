using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SleekTrans;

/// <summary>Renders known text, runs offline OCR on it, and checks we get it back.</summary>
internal static class OcrTest
{
    public static int Run()
    {
        try
        {
            using var ocr = new OcrService();
            bool jaOk = Check(ocr, "ja", "こんにちは、旅人さん。この先は危険だぞ。", "Yu Gothic UI, MS Gothic, Meiryo, Microsoft YaHei", "こんにちは");
            bool enOk = Check(ocr, "en", "Welcome, traveler. The road ahead is dangerous.", "Segoe UI, Microsoft YaHei", "Welcome");

            // auto language picking: this is what the app actually uses
            bool autoEn = CheckAuto(ocr, "Welcome, traveler. The road ahead is dangerous.", "Segoe UI, Microsoft YaHei", "Welcome", "latin");
            bool autoJa = CheckAuto(ocr, "この先は危険だぞ。装備を整えてから来い。", "Yu Gothic UI, MS Gothic, Meiryo, Microsoft YaHei", "危険", "ja");
            // for Chinese we only require the language to be detected (it is passed through, not translated);
            // we ship no simplified-Chinese recognizer, so character accuracy there is lower
            bool autoZh = CheckAuto(ocr, "前面的道路很危险，你需要先整理装备。", "Microsoft YaHei", "危险", "zh", requireText: false);

            Console.WriteLine($"ja_ok={jaOk} en_ok={enOk} auto_en={autoEn} auto_ja={autoJa} auto_zh={autoZh}");
            bool all = jaOk && enOk && autoEn && autoJa && autoZh;
            Console.WriteLine(all ? "RESULT=PASS" : "RESULT=FAIL");
            return all ? 0 : 2;
        }
        catch (Exception ex)
        {
            Console.WriteLine("RESULT=FAIL " + ex);
            return 1;
        }
    }

    private static bool Check(OcrService ocr, string lang, string text, string font, string mustContain)
    {
        var img = Render(text, font);

        // warm-up run so the reported number is steady-state
        ocr.Recognize(img, lang);

        var sw = Stopwatch.StartNew();
        var lines = ocr.Recognize(img, lang);
        sw.Stop();

        Console.WriteLine($"--- {lang} ({sw.ElapsedMilliseconds}ms, {lines.Count} lines) ---");
        foreach (var l in lines)
            Console.WriteLine($"  [{l.Score:F2}] {l.Text}  @{l.Box.X},{l.Box.Y},{l.Box.Width},{l.Box.Height}");

        var got = string.Join(" ", lines.Select(l => l.Text));
        bool ok = got.Contains(mustContain, StringComparison.OrdinalIgnoreCase);
        Console.WriteLine($"  expect~'{text}'");
        Console.WriteLine($"  contains '{mustContain}' = {ok}");
        return ok;
    }

    private static bool CheckAuto(OcrService ocr, string text, string font, string mustContain, string expectLang, bool requireText = true)
    {
        var img = Render(text, font);
        ocr.RecognizeAuto(img); // warm

        var sw = Stopwatch.StartNew();
        var (got, lang, score) = ocr.RecognizeAuto(img);
        sw.Stop();

        bool textOk = got.Contains(mustContain, StringComparison.OrdinalIgnoreCase) || !requireText;
        bool langOk = lang == expectLang;

        Console.WriteLine($"--- auto ({sw.ElapsedMilliseconds}ms) lang={lang} expect={expectLang} score={score:F2} text_ok={textOk} ---");
        Console.WriteLine($"  got: {got.Replace('\n', ' ')}");
        return textOk && langOk;
    }

    private static BitmapSource Render(string text, string font)
    {
        const int w = 1100, h = 140;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x22, 0x24, 0x2B)), null, new Rect(0, 0, w, h));

            var typeface = new Typeface(new FontFamily(font), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                typeface, 34, Brushes.White, 1.0);
            dc.DrawText(ft, new Point(20, 40));
        }

        var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(visual);
        bmp.Freeze();
        return bmp;
    }
}
