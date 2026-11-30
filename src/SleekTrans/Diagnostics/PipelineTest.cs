using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace SleekTrans;

/// <summary>
/// The real thing, end to end: post WM_HOTKEY -> selector appears -> synthetic drag ->
/// capture -> OCR -> translate -> overlay pinned to the dragged rect. Runs twice (cold then warm).
/// </summary>
internal static class PipelineTest
{
    private static readonly Point A = new(120, 160);
    private static readonly Point B = new(800, 340);

    public static int Run()
    {
        var host = new AppHost();
        host.Start();
        try
        {
            var cold = Cycle(host, "cold", AppHost.BackupHotkeyMessageId);
            if (cold is null) return 2;

            Pump(500);
            var warm = Cycle(host, "warm", AppHost.BackupHotkeyMessageId);
            if (warm is null) return 2;

            Console.WriteLine($"selector_up={cold.Value.SelectorMs}ms  first_overlay={cold.Value.TotalMs}ms (cold)")
                ;
            Console.WriteLine($"selector_up={warm.Value.SelectorMs}ms  second_overlay={warm.Value.TotalMs}ms (warm)");

            bool ok = cold.Value.RectOk && warm.Value.RectOk && warm.Value.StyleOk;
            Console.WriteLine(ok ? "RESULT=PASS" : "RESULT=FAIL");
            return ok ? 0 : 2;
        }
        catch (Exception ex)
        {
            Console.WriteLine("RESULT=FAIL " + ex);
            return 1;
        }
        finally
        {
            host.Dispose();
        }
    }

    private static (long SelectorMs, long TotalMs, bool RectOk, bool StyleOk)? Cycle(AppHost host, string label, int hotkeyId)
    {
        var sw = Stopwatch.StartNew();

        // this is exactly what Windows posts when Ctrl+Alt+T (or the configured combo) is pressed
        Native.PostMessage(host.MessageHandle, Native.WM_HOTKEY, (IntPtr)hotkeyId, IntPtr.Zero);
        if (!PumpUntil(() => host.CurrentSelector is not null, 5000))
        {
            Console.WriteLine($"RESULT=FAIL [{label}] selector never appeared");
            return null;
        }
        long selectorMs = sw.ElapsedMilliseconds;

        var sel = host.CurrentSelector!;
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(sel);
        sel.SimulateDrag(A, B);

        if (!PumpUntil(() => host.CurrentOverlay is not null, 60000))
        {
            Console.WriteLine($"RESULT=FAIL [{label}] overlay never appeared");
            return null;
        }
        long totalMs = sw.ElapsedMilliseconds;

        var hwnd = new WindowInteropHelper(host.CurrentOverlay!).Handle;
        Native.GetWindowRect(hwnd, out var actual);
        int ex = (int)Math.Round(A.X * dpi.DpiScaleX);
        int ey = (int)Math.Round(A.Y * dpi.DpiScaleY);
        int ew = (int)Math.Round((B.X - A.X) * dpi.DpiScaleX);
        int eh = (int)Math.Round((B.Y - A.Y) * dpi.DpiScaleY);

        int exStyle = Native.GetWindowLong(hwnd, Native.GWL_EXSTYLE);
        bool rectOk = actual.Left == ex && actual.Top == ey
                      && actual.Right - actual.Left == ew && actual.Bottom - actual.Top == eh;
        bool styleOk = (exStyle & Native.WS_EX_TRANSPARENT) != 0 && (exStyle & Native.WS_EX_NOACTIVATE) != 0;

        Console.WriteLine($"[{label}] dpi={dpi.DpiScaleX:F2} expect={ex},{ey},{ew},{eh} actual={actual.Left},{actual.Top},{actual.Right - actual.Left},{actual.Bottom - actual.Top} rect_ok={rectOk} clickthrough={((exStyle & Native.WS_EX_TRANSPARENT) != 0)}");

        Pump(400);
        // dismiss exactly like the user would: Esc
        Native.PostMessage(host.MessageHandle, Native.WM_HOTKEY, (IntPtr)AppHost.EscHotkeyMessageId, IntPtr.Zero);
        bool dismissed = PumpUntil(() => host.CurrentOverlay is null, 4000);
        Console.WriteLine($"[{label}] esc_dismissed={dismissed}");
        if (!dismissed)
        {
            host.CurrentOverlay?.Dismiss();
            Pump(200);
        }

        return (selectorMs, totalMs, rectOk && dismissed, styleOk);
    }

    private static bool PumpUntil(Func<bool> condition, int timeoutMs)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) return false;
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
            Thread.Sleep(15);
        }
        return true;
    }

    private static void Pump(int ms)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            frame.Continue = false;
        };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }
}
