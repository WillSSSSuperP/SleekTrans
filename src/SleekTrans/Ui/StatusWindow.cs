using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SleekTrans;

/// <summary>Small on-demand status window (Ctrl+Alt+S or tray menu). Nothing persistent.</summary>
internal sealed class StatusWindow : Window
{
    internal sealed class Actions
    {
        public Action? OnTest;
        public Action? OnOpenLog;
        public Action? OnQuit;
        public Action? OnCopyDiag;
    }

    public StatusWindow(string info, Actions actions)
    {
        Title = "SleekTrans 状态";
        Width = 620;
        Height = 420;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = new SolidColorBrush(Color.FromRgb(0x1B, 0x1D, 0x24));
        ResizeMode = ResizeMode.CanResizeWithGrip;

        var grid = new Grid { Margin = new Thickness(14) };
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var text = new TextBox
        {
            Text = info,
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            AcceptsReturn = true,
            Background = new SolidColorBrush(Color.FromRgb(0x24, 0x27, 0x30)),
            Foreground = new SolidColorBrush(Color.FromRgb(0xE8, 0xEA, 0xF0)),
            BorderThickness = new Thickness(0),
            FontSize = 13,
            Padding = new Thickness(10),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        Grid.SetRow(text, 0);
        grid.Children.Add(text);

        var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };

        var test = MakeButton("立即框选测试");
        test.Click += (_, _) => actions.OnTest?.Invoke();

        var copy = MakeButton("复制诊断信息");
        copy.Click += (_, _) => actions.OnCopyDiag?.Invoke();

        var log = MakeButton("打开日志");
        log.Click += (_, _) => actions.OnOpenLog?.Invoke();

        var quit = MakeButton("退出程序");
        quit.Click += (_, _) => actions.OnQuit?.Invoke();

        var close = MakeButton("关闭");
        close.Click += (_, _) => Close();

        bar.Children.Add(test);
        bar.Children.Add(copy);
        bar.Children.Add(log);
        bar.Children.Add(quit);
        bar.Children.Add(close);

        Grid.SetRow(bar, 1);
        grid.Children.Add(bar);

        Content = grid;
    }

    private static Button MakeButton(string text) => new()
    {
        Content = text,
        Margin = new Thickness(0, 0, 8, 0),
        Padding = new Thickness(14, 6, 14, 6),
        Background = new SolidColorBrush(Color.FromRgb(0x2E, 0x33, 0x40)),
        Foreground = new SolidColorBrush(Color.FromRgb(0xE8, 0xEA, 0xF0)),
        BorderThickness = new Thickness(0)
    };
}
