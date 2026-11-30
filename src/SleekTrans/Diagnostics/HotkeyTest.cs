using System.Diagnostics;
using System.Windows.Interop;
using System.Windows.Threading;

namespace SleekTrans;

/// <summary>Checks that the global hotkey can actually be registered and that WM_HOTKEY reaches our window proc.</summary>
internal static class HotkeyTest
{
    public static int Run()
    {
        try
        {
            var cfg = Config.Load();
            var (vk, mods) = HotkeyParser.Parse(cfg.Hotkey);

            using var msg = new HwndSource(new HwndSourceParameters("SleekTransHotkeyTest")
            {
                Width = 0,
                Height = 0,
                WindowStyle = 0
            });

            int hits = 0;
            msg.AddHook((IntPtr hwnd, int m, IntPtr w, IntPtr l, ref bool handled) =>
            {
                if (m == Native.WM_HOTKEY && w.ToInt32() == 0x77)
                {
                    hits++;
                    handled = true;
                }
                return IntPtr.Zero;
            });

            bool registered = Native.RegisterHotKey(msg.Handle, 0x77, mods | Native.MOD_NOREPEAT, vk);
            Console.WriteLine($"hotkey={cfg.Hotkey} vk=0x{vk:X2} mods=0x{mods:X} registered={registered}");

            // simulate the delivery Windows performs when the user presses the key
            Native.PostMessage(msg.Handle, Native.WM_HOTKEY, (IntPtr)0x77, IntPtr.Zero);

            var deadline = DateTime.UtcNow.AddSeconds(3);
            while (hits == 0 && DateTime.UtcNow < deadline)
            {
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
                Thread.Sleep(10);
            }

            Native.UnregisterHotKey(msg.Handle, 0x77);

            // re-registering after unregister must work again (proves we clean up)
            bool reRegistered = Native.RegisterHotKey(msg.Handle, 0x77, mods | Native.MOD_NOREPEAT, vk);
            if (reRegistered) Native.UnregisterHotKey(msg.Handle, 0x77);

            Console.WriteLine($"delivered={hits} reRegister_after_unregister={reRegistered}");

            bool ok = registered && hits > 0 && reRegistered;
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
