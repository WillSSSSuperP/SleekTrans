using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace SleekTrans;

/// <summary>Headless-ish end-to-end check: capture -> overlay window pinned to the same rect -> verify geometry + click-through style.</summary>
internal static class Demo
{
    public static int Run()
    {
        try
        {
            var v = ScreenCapture.VirtualScreen();
            var rect = new Int32Rect(v.X + 200, v.Y + 200, 520, 180);

            var bmp = ScreenCapture.Capture(rect);
            Console.WriteLine($"captured={bmp.PixelWidth}x{bmp.PixelHeight}");

            var content = new System.Windows.Controls.Grid();
            content.Children.Add(new Image { Source = bmp, Stretch = Stretch.Fill });
            content.Children.Add(new System.Windows.Controls.Border
            {
                BorderBrush = Brushes.Lime,
                BorderThickness = new Thickness(2)
            });

            var win = new OverlayWindow(rect, content, 0);
            win.Show();
            Pump(400);

            var hwnd = new WindowInteropHelper(win).Handle;
            Native.GetWindowRect(hwnd, out var actual);
            int ex = Native.GetWindowLong(hwnd, Native.GWL_EXSTYLE);

            Console.WriteLine($"want_rect={rect.X},{rect.Y},{rect.Width},{rect.Height}");
            Console.WriteLine($"actual_rect={actual.Left},{actual.Top},{actual.Right - actual.Left},{actual.Bottom - actual.Top}");
            Console.WriteLine($"exstyle=0x{ex:X8} clickthrough={((ex & Native.WS_EX_TRANSPARENT) != 0)} noactivate={((ex & Native.WS_EX_NOACTIVATE) != 0)} toolwindow={((ex & Native.WS_EX_TOOLWINDOW) != 0)}");

            bool geometryOk = actual.Left == rect.X && actual.Top == rect.Y
                              && actual.Right - actual.Left == rect.Width
                              && actual.Bottom - actual.Top == rect.Height;
            bool styleOk = (ex & Native.WS_EX_TRANSPARENT) != 0 && (ex & Native.WS_EX_NOACTIVATE) != 0;

            Pump(900);
            win.Close();
            Pump(150);

            bool ok = geometryOk && styleOk;
            Console.WriteLine($"geometry_ok={geometryOk} style_ok={styleOk}");
            Console.WriteLine(ok ? "RESULT=PASS" : "RESULT=FAIL");
            return ok ? 0 : 2;
        }
        catch (Exception ex)
        {
            Console.WriteLine("RESULT=FAIL " + ex);
            return 1;
        }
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
