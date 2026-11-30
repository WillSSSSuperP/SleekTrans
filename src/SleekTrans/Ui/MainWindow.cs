using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SleekTrans;

/// <summary>
/// Small control window: a taskbar button, a title bar you can right-click → close,
/// and the two things you actually need (框选 / 最小化到托盘). Closing it quits the app.
/// </summary>
internal sealed class MainWindow : Window
{
    internal sealed class Actions
    {
        public Action? OnCapture;
        public Action? OnStatus;
        public Action? OnQuit;
        public Action? OnHide;
    }

    public MainWindow(string version, string hotkeyDisplay, Actions actions)
    {
        Title = $"SleekTrans v{version}";
        Width = 470;
        SizeToContent = SizeToContent.WidthAndHeight;   // 宽高都由内容决定
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = new SolidColorBrush(Color.FromRgb(0x1B, 0x1D, 0x24));
        ResizeMode = ResizeMode.CanMinimize;

        try
        {
            Icon = new BitmapImage(new Uri("pack://application:,,,/app.ico"));
        }
        catch
        {
            // icon is cosmetic
        }

        Content = Compose(version, hotkeyDisplay, actions);

        Closing += (_, _) => actions.OnQuit?.Invoke();
    }

    /// <summary>Left column: text and buttons. Right column: the illustration, kept at its
    /// original aspect ratio, flush with the top and bottom of the client area.</summary>
    private FrameworkElement Compose(string version, string hotkeyDisplay, Actions actions)
    {
        var text = BuildTextColumn(version, hotkeyDisplay, actions);

        const double ArtHeight = 196.0;

        var art = new Image
        {
            Stretch = Stretch.Uniform,
            Height = ArtHeight,
            Width = ArtHeight * 0.9114,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = System.Windows.VerticalAlignment.Center
        };

        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.UriSource = new Uri("pack://application:,,,/art.png");
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.EndInit();
            bmp.Freeze();
            art.Source = bmp;

            if (bmp.PixelHeight > 0)
                art.Width = ArtHeight * bmp.PixelWidth / bmp.PixelHeight;
        }
        catch (Exception ex)
        {
            Log.Exception("MainWindow art", ex);
        }

        var root = new Grid { Height = ArtHeight };
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        root.Children.Add(text);
        Grid.SetColumn(art, 1);
        root.Children.Add(art);

        return root;
    }

    private static StackPanel BuildTextColumn(string version, string hotkeyDisplay, Actions actions)
    {
        var panel = new StackPanel { Margin = new Thickness(18) };

        panel.Children.Add(new TextBlock
        {
            Text = $"SleekTrans v{version}",
            FontSize = 18,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(0xE8, 0xEA, 0xF0)),
            Margin = new Thickness(0, 0, 0, 6)
        });

        panel.Children.Add(new TextBlock
        {
            Text = $"框选翻译：{hotkeyDisplay} 或 Ctrl+Alt+T\n退出程序：Ctrl+Alt+Q\n收起译文：Esc 或 点一下屏幕",
            Foreground = new SolidColorBrush(Color.FromRgb(0xB8, 0xBE, 0xCC)),
            FontSize = 13,
            LineHeight = 22,
            Margin = new Thickness(0, 0, 0, 14)
        });

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(MakeButton("立即框选", actions.OnCapture, primary: true));
        row.Children.Add(MakeButton("最小化到托盘", actions.OnHide));
        panel.Children.Add(row);

        return panel;
    }

    private static Button MakeButton(string text, Action? action, bool primary = false, bool danger = false)
    {
        var button = new Button
        {
            Content = text,
            Margin = new Thickness(0, 0, 10, 0),
            Padding = new Thickness(16, 8, 16, 8),
            BorderThickness = new Thickness(0),
            Foreground = new SolidColorBrush(Color.FromRgb(0xF2, 0xF4, 0xF8)),
            Background = new SolidColorBrush(danger
                ? Color.FromRgb(0x9B, 0x2C, 0x2C)
                : primary
                    ? Color.FromRgb(0x2F, 0x6F, 0xE0)
                    : Color.FromRgb(0x2E, 0x33, 0x40))
        };

        if (action is not null)
            button.Click += (_, _) => action();

        return button;
    }
}
