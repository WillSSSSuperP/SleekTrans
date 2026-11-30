using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace SleekTrans;

/// <summary>
/// Invisible full-desktop layer that turns any mouse click into "close the translation".
/// Only exists while a translation panel is on screen, so the game is only blocked for that moment.
/// </summary>
internal sealed class DismissCatcherWindow : Window
{
    public event EventHandler? Clicked;

    public DismissCatcherWindow()
    {
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        // alpha 1, not 0: it must stay hit-testable
        Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Cursor = Cursors.Hand;
        MouseDown += (_, _) => Clicked?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        var hwnd = new WindowInteropHelper(this).Handle;

        // Cover the *work area*, not the whole screen: a full-screen layer would swallow the
        // taskbar (tray icons look like they vanished) and every click on it.
        var area = ScreenCapture.WorkArea();

        Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, area.X, area.Y, area.Width, area.Height,
            Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);

        int ex = Native.GetWindowLong(hwnd, Native.GWL_EXSTYLE);
        ex |= Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW;
        ex &= ~Native.WS_EX_TRANSPARENT;   // must NOT be click-through
        Native.SetWindowLong(hwnd, Native.GWL_EXSTYLE, ex);
    }
}
