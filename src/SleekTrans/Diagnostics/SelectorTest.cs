using System.Windows;
using System.Windows.Threading;

namespace SleekTrans;

/// <summary>Drives the selector with a synthetic drag (no real mouse input) and checks the returned device rect.</summary>
internal static class SelectorTest
{
    public static int Run()
    {
        try
        {
            var sel = new RegionSelectorWindow();
            Int32Rect? result = null;

            sel.RegionSelected += (_, r) => result = r;
            sel.Show();

            var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(sel);
            var v = ScreenCapture.VirtualScreen();

            var frame = new DispatcherFrame();

            // kick the synthetic drag once the window has laid out
            var kick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
            kick.Tick += (_, _) =>
            {
                kick.Stop();
                sel.SimulateDrag(new Point(100, 120), new Point(700, 320));
                frame.Continue = false;
            };
            kick.Start();

            // safety brake
            var brake = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
            brake.Tick += (_, _) =>
            {
                brake.Stop();
                frame.Continue = false;
            };
            brake.Start();

            Dispatcher.PushFrame(frame);

            double sx = dpi.DpiScaleX, sy = dpi.DpiScaleY;
            int ex = v.X + (int)Math.Round(100 * sx);
            int ey = v.Y + (int)Math.Round(120 * sy);
            int ew = (int)Math.Round(600 * sx);
            int eh = (int)Math.Round(200 * sy);

            Console.WriteLine($"dpi={sx:F2}x{sy:F2} virtual={v.X},{v.Y},{v.Width},{v.Height}");
            Console.WriteLine($"expect={ex},{ey},{ew},{eh}");

            if (result is null)
            {
                Console.WriteLine("actual=<none>");
                Console.WriteLine("RESULT=FAIL no region returned");
                return 2;
            }

            var got = result.Value;
            Console.WriteLine($"actual={got.X},{got.Y},{got.Width},{got.Height}");

            bool ok = got.X == ex && got.Y == ey && got.Width == ew && got.Height == eh;
            Console.WriteLine(ok ? "RESULT=PASS" : "RESULT=FAIL");
            return ok ? 0 : 2;
        }
        catch (Exception ex)
        {
            Console.WriteLine("RESULT=FAIL " + ex);
            return 1;
        }
    }
}
