using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SleekTrans;

/// <summary>
/// Full desktop dim + rubber-band selector. Everything inside is laid out in DIPs,
/// the result is handed back in physical (virtual-screen) pixels.
/// </summary>
internal sealed class RegionSelectorWindow : Window
{
    private readonly Canvas _canvas = new();
    private readonly Rectangle _dimTop = MakeDim();
    private readonly Rectangle _dimBottom = MakeDim();
    private readonly Rectangle _dimLeft = MakeDim();
    private readonly Rectangle _dimRight = MakeDim();
    private readonly Border _outline;
    private readonly TextBlock _hint;
    private readonly TextBlock _sizeTag;

    private Point? _anchor;
    private Rect _selection;

    public event EventHandler<Int32Rect>? RegionSelected;

    public RegionSelectorWindow()
    {
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        Cursor = Cursors.Cross;
        UseLayoutRounding = true;
        WindowStartupLocation = WindowStartupLocation.Manual;

        _outline = new Border
        {
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x3D, 0x9C, 0xFF)),
            BorderThickness = new Thickness(1.5),
            Background = Brushes.Transparent,
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false
        };

        _hint = new TextBlock
        {
            Text = "拖动框选要翻译的文字 · Esc 取消",
            Foreground = new SolidColorBrush(Color.FromArgb(0xE6, 0xFF, 0xFF, 0xFF)),
            Background = new SolidColorBrush(Color.FromArgb(0xB0, 0x10, 0x12, 0x16)),
            FontSize = 15,
            Padding = new Thickness(12, 6, 12, 6),
            IsHitTestVisible = false
        };

        _sizeTag = new TextBlock
        {
            Foreground = Brushes.White,
            Background = new SolidColorBrush(Color.FromArgb(0xB0, 0x10, 0x12, 0x16)),
            FontSize = 12,
            Padding = new Thickness(6, 2, 6, 2),
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false
        };

        _canvas.Children.Add(_dimTop);
        _canvas.Children.Add(_dimBottom);
        _canvas.Children.Add(_dimLeft);
        _canvas.Children.Add(_dimRight);
        _canvas.Children.Add(_outline);
        _canvas.Children.Add(_hint);
        _canvas.Children.Add(_sizeTag);
        Content = _canvas;

        MouseLeftButtonDown += OnDown;
        MouseMove += OnMove;
        MouseLeftButtonUp += OnUp;
        KeyDown += OnKey;
        SizeChanged += (_, _) => Layout();
    }

    private static Rectangle MakeDim() => new()
    {
        Fill = new SolidColorBrush(Color.FromArgb(0x66, 0, 0, 0)),
        IsHitTestVisible = false
    };

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        var hwnd = new WindowInteropHelper(this).Handle;
        var v = ScreenCapture.VirtualScreen();

        // Size in physical pixels: the manifest makes us PerMonitorV2 aware, so this covers
        // every monitor without any DIP math.
        Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, v.X, v.Y, v.Width, v.Height,
            Native.SWP_SHOWWINDOW | Native.SWP_NOACTIVATE);

        var dpi = VisualTreeHelper.GetDpi(this);
        Width = v.Width / dpi.DpiScaleX;
        Height = v.Height / dpi.DpiScaleY;

        Activate();
        Focus();
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
    }

    private void OnDown(object sender, MouseButtonEventArgs e)
    {
        _anchor = e.GetPosition(_canvas);
        _selection = new Rect(_anchor.Value, new Size(0, 0));
        _outline.Visibility = Visibility.Visible;
        _sizeTag.Visibility = Visibility.Visible;
        CaptureMouse();
        Layout();
    }

    private void OnMove(object sender, MouseEventArgs e)
    {
        if (_anchor is null) return;
        var p = e.GetPosition(_canvas);
        _selection = new Rect(
            Math.Min(_anchor.Value.X, p.X),
            Math.Min(_anchor.Value.Y, p.Y),
            Math.Abs(p.X - _anchor.Value.X),
            Math.Abs(p.Y - _anchor.Value.Y));
        Layout();
    }

    private void OnUp(object sender, MouseButtonEventArgs e)
    {
        if (_anchor is null) return;
        ReleaseMouseCapture();
        _anchor = null;
        FinishSelection();
    }

    /// <summary>Test hook: drive a drag without touching the real mouse.</summary>
    internal void SimulateDrag(Point a, Point b)
    {
        _anchor = a;
        _selection = new Rect(
            Math.Min(a.X, b.X), Math.Min(a.Y, b.Y),
            Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y));
        Layout();
        _anchor = null;
        FinishSelection();
    }

    private void FinishSelection()
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        var v = ScreenCapture.VirtualScreen();

        int x = (int)Math.Round(_selection.X * dpi.DpiScaleX);
        int y = (int)Math.Round(_selection.Y * dpi.DpiScaleY);
        int w = (int)Math.Round(_selection.Width * dpi.DpiScaleX);
        int h = (int)Math.Round(_selection.Height * dpi.DpiScaleY);

        if (w < 8 || h < 8)
        {
            Close();
            return;
        }

        var result = new Int32Rect(v.X + x, v.Y + y, w, h);

        // announce the rect *before* closing: Close() raises Closed synchronously and that
        // would otherwise win the race with a null result.
        RegionSelected?.Invoke(this, result);
        Close();
    }

    private void Layout()
    {
        double w = _canvas.ActualWidth > 0 ? _canvas.ActualWidth : Width;
        double h = _canvas.ActualHeight > 0 ? _canvas.ActualHeight : Height;
        if (w <= 0 || h <= 0) return;

        var s = _selection;
        if (_anchor is null && s.Width <= 0)
        {
            // nothing selected yet: dim the whole thing
            SetRect(_dimTop, 0, 0, w, h);
            SetRect(_dimBottom, 0, 0, 0, 0);
            SetRect(_dimLeft, 0, 0, 0, 0);
            SetRect(_dimRight, 0, 0, 0, 0);
            _outline.Visibility = Visibility.Collapsed;
            _sizeTag.Visibility = Visibility.Collapsed;
        }
        else
        {
            SetRect(_dimTop, 0, 0, w, s.Top);
            SetRect(_dimBottom, 0, s.Bottom, w, Math.Max(0, h - s.Bottom));
            SetRect(_dimLeft, 0, s.Top, s.Left, s.Height);
            SetRect(_dimRight, s.Right, s.Top, Math.Max(0, w - s.Right), s.Height);

            Canvas.SetLeft(_outline, s.Left);
            Canvas.SetTop(_outline, s.Top);
            _outline.Width = Math.Max(0, s.Width);
            _outline.Height = Math.Max(0, s.Height);
            _outline.Visibility = Visibility.Visible;

            _sizeTag.Text = $"{Math.Round(s.Width)} × {Math.Round(s.Height)}";
            Canvas.SetLeft(_sizeTag, s.Left);
            Canvas.SetTop(_sizeTag, Math.Max(0, s.Top - 24));
            _sizeTag.Visibility = Visibility.Visible;
        }

        Canvas.SetLeft(_hint, Math.Max(0, (w - _hint.ActualWidth) / 2));
        Canvas.SetTop(_hint, 24);
    }

    private static void SetRect(Rectangle r, double x, double y, double w, double h)
    {
        Canvas.SetLeft(r, x);
        Canvas.SetTop(r, y);
        r.Width = Math.Max(0, w);
        r.Height = Math.Max(0, h);
        r.Visibility = w > 0 && h > 0 ? Visibility.Visible : Visibility.Collapsed;
    }
}
