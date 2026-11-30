using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;

namespace SleekTrans;

internal static class SelfTest
{
    public static int Run(string[] args)
    {
        if (args.Length > 0 && args[0].Equals("--selftest-image", StringComparison.OrdinalIgnoreCase))
            return E2eTest.Run(args);

        if (args.Length > 0 && args[0].Equals("--selftest-words", StringComparison.OrdinalIgnoreCase))
            return WordTest.Run(args);

        if (args.Length > 0 && args[0].Equals("--selftest-dict", StringComparison.OrdinalIgnoreCase))
            return TermTest.Run();

        if (args.Length > 0 && args[0].Equals("--selftest-ja", StringComparison.OrdinalIgnoreCase))
            return JaTest.Run(args);

        if (args.Length > 0 && args[0].Equals("--demo", StringComparison.OrdinalIgnoreCase))
            return Demo.Run();

        if (args.Length > 0 && args[0].Equals("--selftest-ocr", StringComparison.OrdinalIgnoreCase))
            return OcrTest.Run();

        if (args.Length > 0 && args[0].Equals("--selftest-layout", StringComparison.OrdinalIgnoreCase))
            return LayoutTest.Run();

        if (args.Length > 0 && args[0].Equals("--selftest-translate", StringComparison.OrdinalIgnoreCase))
            return TranslateTest.Run(args);

        if (args.Length > 0 && args[0].Equals("--selftest-e2e", StringComparison.OrdinalIgnoreCase))
            return E2eTest.Run(args);

        if (args.Length > 0 && args[0].Equals("--selftest-select", StringComparison.OrdinalIgnoreCase))
            return SelectorTest.Run();

        if (args.Length > 0 && args[0].Equals("--selftest-hotkey", StringComparison.OrdinalIgnoreCase))
            return HotkeyTest.Run();

        if (args.Length > 0 && args[0].Equals("--selftest-pipeline", StringComparison.OrdinalIgnoreCase))
            return PipelineTest.Run();

        try
        {
            var v = ScreenCapture.VirtualScreen();
            Console.WriteLine($"virtual_screen={v.X},{v.Y},{v.Width},{v.Height}");

            // capture a region of the primary monitor
            int w = Math.Min(640, v.Width);
            int h = Math.Min(400, v.Height);
            var rect = new Int32Rect(v.X + 40, v.Y + 40, w, h);

            var sw = System.Diagnostics.Stopwatch.StartNew();
            var bmp = ScreenCapture.Capture(rect);
            sw.Stop();

            Console.WriteLine($"captured={bmp.PixelWidth}x{bmp.PixelHeight} in {sw.ElapsedMilliseconds}ms dpi={bmp.DpiX}");

            var stride = bmp.PixelWidth * 4;
            var pixels = new byte[stride * bmp.PixelHeight];
            bmp.CopyPixels(pixels, stride, 0);

            long sum = 0;
            int distinct = 0;
            var seen = new HashSet<int>();
            for (int i = 0; i < pixels.Length; i += 4)
            {
                int lum = (pixels[i] * 29 + pixels[i + 1] * 150 + pixels[i + 2] * 77) >> 8;
                sum += lum;
                if (seen.Count < 4096 && seen.Add(pixels[i] | (pixels[i + 1] << 8) | (pixels[i + 2] << 16)))
                    distinct++;
            }

            double mean = (double)sum / (bmp.PixelWidth * bmp.PixelHeight);
            Console.WriteLine($"mean_luma={mean:F1} distinct_colors_seen={distinct}");

            string outPath = args.Length > 1 && args[0].Equals("--selftest", StringComparison.OrdinalIgnoreCase) && !args[1].StartsWith("--")
                ? args[1]
                : Path.Combine(AppContext.BaseDirectory, "sleektrans-selftest.png");

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bmp));
            using (var fs = File.Create(outPath)) encoder.Save(fs);

            Console.WriteLine($"saved={outPath} bytes={new FileInfo(outPath).Length}");

            bool ok = mean > 1 && distinct > 3;
            Console.WriteLine(ok ? "RESULT=PASS" : "RESULT=FAIL(blank capture)");
            return ok ? 0 : 2;
        }
        catch (Exception ex)
        {
            Console.WriteLine("RESULT=FAIL " + ex);
            return 1;
        }
    }
}
