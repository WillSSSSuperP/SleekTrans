using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SleekTrans;

/// <summary>Grabs pixels straight off the desktop DC. No System.Drawing, no extra deps.</summary>
internal static class ScreenCapture
{
    public static BitmapSource Capture(Int32Rect rect)
    {
        if (rect.Width <= 0 || rect.Height <= 0)
            throw new ArgumentException($"Invalid capture rect {rect}");

        int w = rect.Width, h = rect.Height;
        IntPtr screenDc = Native.GetDC(IntPtr.Zero);
        if (screenDc == IntPtr.Zero) throw new InvalidOperationException("GetDC failed");

        IntPtr memDc = Native.CreateCompatibleDC(screenDc);
        IntPtr hBmp = Native.CreateCompatibleBitmap(screenDc, w, h);
        IntPtr oldObj = Native.SelectObject(memDc, hBmp);

        try
        {
            if (!Native.BitBlt(memDc, 0, 0, w, h, screenDc, rect.X, rect.Y, Native.SRCCOPY))
                throw new InvalidOperationException("BitBlt failed");

            var bmi = new Native.BITMAPINFO
            {
                bmiHeader = new Native.BITMAPINFOHEADER
                {
                    biSize = System.Runtime.InteropServices.Marshal.SizeOf<Native.BITMAPINFOHEADER>(),
                    biWidth = w,
                    biHeight = -h, // top-down
                    biPlanes = 1,
                    biBitCount = 32,
                    biCompression = 0 // BI_RGB
                }
            };

            int stride = w * 4;
            var buffer = new byte[stride * h];
            if (Native.GetDIBits(memDc, hBmp, 0, (uint)h, buffer, ref bmi, 0) == 0)
                throw new InvalidOperationException("GetDIBits failed");

            var source = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, buffer, stride);
            source.Freeze();
            return source;
        }
        finally
        {
            Native.SelectObject(memDc, oldObj);
            Native.DeleteObject(hBmp);
            Native.DeleteDC(memDc);
            Native.ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    /// <summary>Bounding box of virtual screen in physical pixels.</summary>
    public static Int32Rect VirtualScreen()
    {
        int x = Native.GetSystemMetrics(Native.SM_XVIRTUALSCREEN);
        int y = Native.GetSystemMetrics(Native.SM_YVIRTUALSCREEN);
        int w = Native.GetSystemMetrics(Native.SM_CXVIRTUALSCREEN);
        int h = Native.GetSystemMetrics(Native.SM_CYVIRTUALSCREEN);
        return new Int32Rect(x, y, Math.Max(w, 1), Math.Max(h, 1));
    }

    /// <summary>Desktop area excluding the taskbar, in physical pixels.</summary>
    public static Int32Rect WorkArea()
    {
        var rect = new Native.RECT();
        if (Native.SystemParametersInfo(Native.SPI_GETWORKAREA, 0, ref rect, 0))
        {
            int w = rect.Right - rect.Left;
            int h = rect.Bottom - rect.Top;
            if (w > 0 && h > 0) return new Int32Rect(rect.Left, rect.Top, w, h);
        }

        var v = VirtualScreen();
        return new Int32Rect(v.X, v.Y, v.Width, Math.Max(1, v.Height - 48));
    }
}
