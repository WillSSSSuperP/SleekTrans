using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;

namespace SleekTrans;

/// <summary>Self-contained health check: writes diag.txt and shows where it is. No hotkey needed.</summary>
internal static class Diag
{
    public static int Run()
    {
        var sb = new StringBuilder();

        void Line(string s)
        {
            sb.AppendLine(s);
            Log.Write("[diag] " + s);
        }

        try
        {
            Line("=== SleekTrans diag ===");
            Line($"version      : {typeof(Diag).Assembly.GetName().Version}");
            Line($"exe          : {Environment.ProcessPath}");
            Line($"base dir     : {AppContext.BaseDirectory}");
            Line($"os           : {Environment.OSVersion} 64bit={Environment.Is64BitProcess}");
            Line($"cores        : {Environment.ProcessorCount}");
            Line($"log file     : {Log.Path}");

            var cfg = Config.Load();
            Line($"config       : {Config.Path_}");
            Line($"hotkey       : {cfg.Hotkey}");
            Line($"translator   : {cfg.Translator}  threads={cfg.Threads}");
            Line($"model path   : {cfg.ResolveModelPath()}");
            Line($"model exists : {File.Exists(cfg.ResolveModelPath())} ({SizeOf(cfg.ResolveModelPath())})");
            Line($"ocr models   : {OcrService.ModelDir} exists={Directory.Exists(OcrService.ModelDir)}");
            Line($"dpi          : {VisualTreeHelper.GetDpi(Application.Current?.MainWindow ?? new Window()).DpiScaleX:F2}");

            // 1) can we register a normal hotkey at all?
            using (var msg = new System.Windows.Interop.HwndSource(
                       new System.Windows.Interop.HwndSourceParameters("SleekTransDiag") { Width = 0, Height = 0, WindowStyle = 0 }))
            {
                bool ctrlAltT = Native.RegisterHotKey(msg.Handle, 0x91, Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_NOREPEAT, 0x54);
                Line($"register Ctrl+Alt+T : {ctrlAltT}");
                if (ctrlAltT) Native.UnregisterHotKey(msg.Handle, 0x91);

                bool f9 = Native.RegisterHotKey(msg.Handle, 0x92, Native.MOD_NOREPEAT, 0x78);
                Line($"register F9         : {f9}{(f9 ? "" : "  <-- 被别的程序占了")}");
                if (f9) Native.UnregisterHotKey(msg.Handle, 0x92);
            }


            // 3) can we put an icon in the tray?
            try
            {
                using var probe = new System.Windows.Forms.NotifyIcon
                {
                    Icon = System.Drawing.SystemIcons.Application,
                    Text = "SleekTrans diag",
                    Visible = true
                };
                Line("tray icon           : created OK (Win10 默认把它放进折叠区 ^ )");
            }
            catch (Exception ex)
            {
                Line("tray icon           : FAILED " + ex.Message);
            }

            // 4) run OCR once to be sure the models load
            try
            {
                using var ocr = new OcrService();
                var probe = new System.Windows.Media.Imaging.RenderTargetBitmap(10, 10, 96, 96, PixelFormats.Pbgra32);
                ocr.Recognize(probe, "ja");
                Line("ocr init            : OK");
            }
            catch (Exception ex)
            {
                Line("ocr init            : FAILED " + ex.Message);
            }

            Line("=== end ===");
        }
        catch (Exception ex)
        {
            Line("DIAG CRASH: " + ex);
        }

        string outPath = Path.Combine(AppContext.BaseDirectory, "diag.txt");
        try
        {
            File.WriteAllText(outPath, sb.ToString(), Encoding.UTF8);
        }
        catch
        {
            outPath = Path.Combine(Path.GetTempPath(), "sleektrans-diag.txt");
            try { File.WriteAllText(outPath, sb.ToString(), Encoding.UTF8); } catch { }
        }

        MessageBox.Show(
            "诊断已写好：\n" + outPath + "\n\n日志文件：\n" + Log.Path +
            "\n\n如果托盘里看不到图标，点任务栏右下角的 ^ 展开折叠区。",
            "SleekTrans 诊断", MessageBoxButton.OK, MessageBoxImage.Information);

        return 0;
    }

    private static string SizeOf(string path)
    {
        try { return File.Exists(path) ? $"{new FileInfo(path).Length / 1024.0 / 1024.0:F0} MB" : "missing"; }
        catch { return "?"; }
    }
}
