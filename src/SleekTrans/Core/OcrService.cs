using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.ML.OnnxRuntime;
using RapidOcrNet;
using SkiaSharp;

namespace SleekTrans;

internal sealed record OcrLine(string Text, double Score, Int32Rect Box);

/// <summary>
/// Offline OCR. PP-OCRv5 detector + angle classifier from the RapidOcrNet package,
/// recognizer switched by source language (japan / latin).
/// </summary>
internal sealed class OcrService : IDisposable
{
    private readonly object _gate = new();
    private RapidOcr? _engine;
    private string? _engineLang;

    public static string ModelDir => Path.Combine(AppContext.BaseDirectory, "models", "v5");

    /// <summary>
    /// Picks the recognizer by actually reading the crop with both and comparing confidence.
    /// The latin recognizer can't emit kana, so Japanese text always loses there; the japan
    /// recognizer mangles plain ASCII, so English always loses there. Scoring both fixes it.
    /// </summary>
    public (string Text, string Language, double Score) RecognizeAuto(BitmapSource source)
    {
        var best = RecognizeBest(source);

        // stylised game text (thin serifs, outlines, light text on bright art) often needs
        // a second look; only pay for it when the first pass wasn't convincing
        if (best.Score >= 0.88) return best;

        foreach (var variant in Variants(source))
        {
            var candidate = RecognizeBest(variant);
            if (candidate.Score > best.Score) best = candidate;
            if (best.Score >= 0.95) break;
        }

        return best;
    }

    private (string Text, string Language, double Score) RecognizeBest(BitmapSource source)
    {
        var latin = Recognize(source, "en");
        double latinScore = Score(latin, kanaBonus: false);

        bool latinLooksBroken = latin.Count == 0 || latinScore < 0.72 || ContainsKana(Join(latin));
        if (!latinLooksBroken)
            return (Join(latin), "latin", latinScore);

        var ja = Recognize(source, "ja");
        double jaScore = Score(ja, kanaBonus: true);

        // pure CJK with no kana means it's already Chinese 鈥?nothing to translate
        var jaText = Join(ja);
        if (jaScore >= latinScore)
            return (jaText, ContainsKana(jaText) ? "ja" : (IsMostlyCjk(jaText) ? "zh" : "ja"), jaScore);

        return (Join(latin), "latin", latinScore);
    }

    /// <summary>Cheap pixel variants that rescue low-contrast / inverted game text.</summary>
    private static IEnumerable<BitmapSource> Variants(BitmapSource source)
    {
        var boosted = PixelOp(source, (b, g, r) => (Clamp((b - 128) * 1.9 + 128), Clamp((g - 128) * 1.9 + 128), Clamp((r - 128) * 1.9 + 128)));
        if (boosted is not null) yield return boosted;

        var inverted = PixelOp(source, (b, g, r) => ((byte)(255 - b), (byte)(255 - g), (byte)(255 - r)));
        if (inverted is not null) yield return inverted;
    }

    private static byte Clamp(double v) => (byte)Math.Clamp(v, 0, 255);

    private static BitmapSource? PixelOp(BitmapSource src, Func<byte, byte, byte, (byte B, byte G, byte R)> map)
    {
        try
        {
            var converted = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
            int w = converted.PixelWidth, h = converted.PixelHeight;
            int stride = w * 4;
            var buffer = new byte[stride * h];
            converted.CopyPixels(buffer, stride, 0);

            for (int i = 0; i < buffer.Length; i += 4)
            {
                var (b, g, r) = map(buffer[i], buffer[i + 1], buffer[i + 2]);
                buffer[i] = b;
                buffer[i + 1] = g;
                buffer[i + 2] = r;
            }

            var result = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, buffer, stride);
            result.Freeze();
            return result;
        }
        catch
        {
            return null;
        }
    }

    private static string Join(List<OcrLine> lines) => string.Join("\n", lines.Select(l => l.Text));

    private static double Score(List<OcrLine> lines, bool kanaBonus)
    {
        if (lines.Count == 0) return 0;

        var text = Join(lines);
        if (string.IsNullOrWhiteSpace(text)) return 0;

        double textScore = lines.Average(l => l.Score);
        double ascii = text.Count(c => c is >= (char)0x20 and < (char)0x7F);
        double nonAscii = text.Length - ascii;
        double ratio = text.Length == 0 ? 0 : nonAscii / text.Length;

        // latin recognizer returning mostly non-ascii = it misread the line
        double score = kanaBonus ? textScore + 0.10 : textScore;
        if (!kanaBonus && ratio > 0.35) score -= 0.25;
        if (kanaBonus && ContainsKana(text)) score += 0.05;
        return Math.Clamp(score, 0, 1.5);
    }

    public static bool ContainsKana(string s) =>
        s.Any(c => c is >= '\u3040' and <= '\u30FF');

    public static bool IsMostlyCjk(string s)
    {
        var meaningful = s.Where(c => !char.IsWhiteSpace(c) && !char.IsPunctuation(c)).ToArray();
        if (meaningful.Length == 0) return false;
        int cjk = meaningful.Count(c => c is >= '\u4E00' and <= '\u9FFF');
        return cjk >= meaningful.Length * 0.6;
    }

    public List<OcrLine> Recognize(BitmapSource source, string language, double minScore = 0.45)
    {
        var engine = GetEngine(language);
        source = UpscaleIfSmall(source);
        using var sk = ToSkBitmap(source);

        OcrResult result;
        lock (_gate)
        {
            var options = RapidOcrOptions.Default with
            {
                DoAngle = false,   // game UI text is upright
                TextScore = (float)minScore
            };
            result = engine.DetectAsync(sk, options).GetAwaiter().GetResult();
        }

        var lines = new List<OcrLine>();
        foreach (var block in result.TextBlocks)
        {
            var pts = block.BoxPoints;
            if (pts is null || pts.Length == 0) continue;

            double minX = pts.Min(p => p.X), maxX = pts.Max(p => p.X);
            double minY = pts.Min(p => p.Y), maxY = pts.Max(p => p.Y);
            lines.Add(new OcrLine(
                block.Text.Trim(),
                block.CharScores is { Length: > 0 } s ? s.Average() : 0,
                new Int32Rect((int)minX, (int)minY, Math.Max(1, (int)(maxX - minX)), Math.Max(1, (int)(maxY - minY)))));
        }

        // reading order: top to bottom, then left to right
        double rowHeight = Math.Max(8, source.PixelHeight / 30.0);
        return lines
            .Where(l => !string.IsNullOrWhiteSpace(l.Text))
            .OrderBy(l => Math.Round(l.Box.Y / rowHeight))
            .ThenBy(l => l.Box.X)
            .ToList();
    }

    private RapidOcr GetEngine(string language)
    {
        var lang = language.StartsWith("ja", StringComparison.OrdinalIgnoreCase) ? "ja" : "latin";
        if (_engine is not null && _engineLang == lang) return _engine;

        _engine?.Dispose();
        _engine = new RapidOcr();
        _engineLang = lang;

        var det = Path.Combine(ModelDir, "ch_PP-OCRv5_mobile_det.onnx");
        var cls = Path.Combine(ModelDir, "ch_PP-LCNet_x0_25_textline_ori_cls_mobile.onnx");

        if (lang == "ja")
        {
            using var op = RapidOcr.GetDefaultSessionOptions(numThread: 2);
            _engine.InitModels(det, cls,
                Path.Combine(ModelDir, "japan_PP-OCRv3_rec_infer.onnx"),
                Path.Combine(ModelDir, "japan_dict.txt"),
                op);
        }
        else
        {
            using var op = RapidOcr.GetDefaultSessionOptions(numThread: 2);
            _engine.InitModels(det, cls,
                Path.Combine(ModelDir, "latin_PP-OCRv5_rec_mobile_infer.onnx"),
                Path.Combine(ModelDir, "ppocrv5_latin_dict.txt"),
                op);
        }

        return _engine;
    }

    /// <summary>
    /// Game UI text is usually small; the detector does much better on an upscaled crop.
    /// Coordinates reported back are in the upscaled space 鈥?we only use the text, so that's fine.
    /// </summary>
    private static BitmapSource UpscaleIfSmall(BitmapSource src)
    {
        try
        {
            int w = src.PixelWidth;
            if (w >= 900) return src;

            double scale = w < 160 ? 4.0 : w < 350 ? 3.0 : w < 700 ? 2.0 : 1.5;
            var scaled = new TransformedBitmap(src, new ScaleTransform(scale, scale));
            scaled.Freeze();
            return scaled;
        }
        catch
        {
            return src;
        }
    }

    private static SKBitmap ToSkBitmap(BitmapSource source)    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        using var ms = new MemoryStream();
        encoder.Save(ms);
        ms.Position = 0;
        return SKBitmap.Decode(ms);
    }

    public void Dispose()
    {
        _engine?.Dispose();
        _engine = null;
    }
}


