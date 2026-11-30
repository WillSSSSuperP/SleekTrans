using System.Windows;
using System.Windows.Controls;

namespace SleekTrans;

/// <summary>Checks the in-place panel: does the text shrink to fit the captured box, and how small does it get?</summary>
internal static class LayoutTest
{
    private static readonly (int W, int H, string Text)[] Cases =
    {
        (900, 70,  "这前面很危险，你确定还要继续往前走吗？"),
        (900, 160, "宝箱里是一把旧钥匙，看起来还能用。"),
        (420, 60,  "「欢迎来到边境小镇，旅人。这里已经很久没有外人来过了。」——酒馆老板一边擦杯子一边说。"),
        (320, 48,  "「欢迎来到边境小镇，旅人。」"),
    };

    public static int Run()
    {
        var cfg = new Config();
        bool all = true;

        foreach (var (w, h, text) in Cases)
        {
            var rect = new Int32Rect(0, 0, w, h);
            var content = OverlayContent.Build(rect, text, cfg, out double fontSize, out int lines, out double textHeight);
            content.Measure(new Size(w, h));
            content.Arrange(new Rect(0, 0, w, h));

            double maxH = Math.Max(16, h - cfg.Padding * 2);
            bool fits = textHeight <= maxH + 0.5 && fontSize >= 8;
            all &= fits;

            Console.WriteLine($"box={w}x{h} font={fontSize:F0} lines={lines} text_h={textHeight:F1} max_text_h={maxH:F1} fits={fits}");
        }

        Console.WriteLine(all ? "RESULT=PASS" : "RESULT=FAIL");
        return all ? 0 : 2;
    }
}
