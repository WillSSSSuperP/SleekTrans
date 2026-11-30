using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace SleekTrans;

/// <summary>
/// Borderless, click-through panel pinned exactly over the captured region.
/// Nothing else of the app is ever visible while this is on screen.
/// </summary>
internal sealed class OverlayWindow : Window
{
    private readonly Int32Rect _rect;
    private DispatcherTimer? _timer;

    public OverlayWindow(Int32Rect rect, UIElement content, int autoDismissMs)
    {
        _rect = rect;

        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Content = content;
        Opacity = 0;

        Loaded += (_, _) =>
        {
            BeginAnimation(OpacityProperty,
                new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(90)));

            if (autoDismissMs > 0)
            {
                _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(autoDismissMs) };
                _timer.Tick += (_, _) => Dismiss();
                _timer.Start();
            }
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        var hwnd = new WindowInteropHelper(this).Handle;

        Native.SetWindowPos(hwnd, Native.HWND_TOPMOST,
            _rect.X, _rect.Y, _rect.Width, _rect.Height,
            Native.SWP_SHOWWINDOW | Native.SWP_NOACTIVATE);

        int ex = Native.GetWindowLong(hwnd, Native.GWL_EXSTYLE);
        ex |= Native.WS_EX_TRANSPARENT | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW;
        Native.SetWindowLong(hwnd, Native.GWL_EXSTYLE, ex);
    }

    public void Dismiss()
    {
        _timer?.Stop();
        Close();
    }
}
