using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SleekTrans;

/// <summary>Builds the in-place translated-text panel: exact region size, auto-shrunk font, no chrome.</summary>
internal static class OverlayContent
{
    public static UIElement Build(Int32Rect rect, string text, Config cfg, out double usedFontSize, out int linesUsed, out double textHeight)
    {
        var canvas = new Canvas
        {
            Width = Math.Max(1, rect.Width),
            Height = Math.Max(1, rect.Height),
            Background = ParseBrush(cfg.OverlayBackground, Color.FromArgb(0xF0, 0x14, 0x16, 0x20))
        };

        double pad = Math.Max(0, cfg.Padding);
        double maxW = Math.Max(16, rect.Width - pad * 2);
        double maxH = Math.Max(16, rect.Height - pad * 2);

        var tb = new TextBlock
        {
            Text = text,
            Width = maxW,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            FontFamily = new FontFamily("Microsoft YaHei UI, Microsoft YaHei, Segoe UI"),
            Foreground = ParseBrush(cfg.OverlayForeground, Color.FromArgb(0xFF, 0xF2, 0xF4, 0xF8)),
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight
        };

        double size = Math.Max(8, cfg.FontSize);
        while (size >= 8)
        {
            tb.FontSize = size;
            tb.LineHeight = size * 1.34;
            tb.Measure(new Size(maxW, double.PositiveInfinity));
            if (tb.DesiredSize.Height <= maxH) break;
            size -= 1;
        }

        usedFontSize = size;
        textHeight = tb.DesiredSize.Height;
        linesUsed = Math.Max(1, (int)Math.Round(tb.DesiredSize.Height / Math.Max(1, tb.LineHeight)));

        double y = pad + Math.Max(0, (maxH - tb.DesiredSize.Height) / 2);
        Canvas.SetLeft(tb, pad);
        Canvas.SetTop(tb, y);
        canvas.Children.Add(tb);

        // Viewbox maps the pixel-sized canvas onto the window's DIP surface 1:1,
        // so nothing drifts at non-100% display scaling.
        return new Viewbox { Stretch = Stretch.Fill, Child = canvas };
    }

    public static Brush ParseBrush(string? value, Color fallback)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            try
            {
                if (ColorConverter.ConvertFromString(value) is Color c)
                    return new SolidColorBrush(c);
            }
            catch
            {
                // use fallback
            }
        }
        return new SolidColorBrush(fallback);
    }
}
