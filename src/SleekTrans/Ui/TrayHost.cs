using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace SleekTrans;

/// <summary>
/// Tray icon hosted on its own STA thread with a WinForms message loop.
/// This is the reliable pattern: NotifyIcon needs a WinForms pump, and sharing WPF's
/// dispatcher thread is exactly what made the icon fail to appear on some machines.
/// All callbacks are marshalled back to the WPF dispatcher.
/// </summary>
internal sealed class TrayHost : IDisposable
{
    private readonly string _tip;
    private readonly string _iconPath;
    private readonly Action _onCapture;
    private readonly Action _onShow;
    private readonly Action _onQuit;

    private Thread? _thread;
    private NotifyIcon? _icon;
    private ContextMenuStrip? _menu;
    private readonly ManualResetEventSlim _ready = new(false);

    public TrayHost(string tip, string iconPath, Action onCapture, Action onShow, Action onQuit)
    {
        _tip = tip;
        _iconPath = iconPath;
        _onCapture = onCapture;
        _onShow = onShow;
        _onQuit = onQuit;
    }

    public bool Started { get; private set; }

    /// <summary>Compatibility surface so callers don't care where the icon lives.</summary>
    public bool Visible
    {
        get => _icon?.Visible ?? false;
        set
        {
            try { if (_icon is not null) _icon.Visible = value; }
            catch { /* ignore */ }
        }
    }

    public void ShowBalloonTip(int ms, string title, string text, ToolTipIcon icon)
    {
        try { _icon?.ShowBalloonTip(ms, title, text, icon); }
        catch (Exception ex) { Log.Exception("TrayHost.ShowBalloonTip", ex); }
    }

    public void ReAdd()
    {
        try
        {
            if (_icon is null) return;
            _icon.Visible = false;
            _icon.Visible = true;
            Log.Write($"tray: re-added visible={_icon.Visible}");
        }
        catch (Exception ex)
        {
            Log.Exception("TrayHost.ReAdd", ex);
        }
    }

    public void Start()
    {
        _thread = new Thread(Run) { IsBackground = true, Name = "SleekTrans.Tray" };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        _ready.Wait(3000);
        Log.Write($"tray thread started: started={Started}");
    }

    private void Run()
    {
        try
        {
            _menu = new ContextMenuStrip();

            var capture = new ToolStripMenuItem("框选翻译");
            capture.Click += (_, _) => Post(_onCapture);

            var show = new ToolStripMenuItem("显示主窗口");
            show.Click += (_, _) => Post(_onShow);

            var quit = new ToolStripMenuItem("退出");
            quit.Click += (_, _) => Post(_onQuit);

            _menu.Items.Add(capture);
            _menu.Items.Add(show);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(quit);

            _icon = new NotifyIcon
            {
                Icon = LoadIcon(),
                Text = _tip,
                Visible = true,
                ContextMenuStrip = _menu
            };

            _icon.MouseClick += (_, e) =>
            {
                if (e.Button == MouseButtons.Left) Post(_onShow);
            };
            _icon.DoubleClick += (_, _) => Post(_onShow);

            Started = _icon.Visible;
            Log.Write($"tray: NotifyIcon visible={_icon.Visible} on its own thread");


            _ready.Set();

            System.Windows.Forms.Application.Run();   // pumps the tray icon's messages; exits on Application.Exit()
            Log.Write("tray: message loop ended");
        }
        catch (Exception ex)
        {
            Log.Exception("TrayHost.Run", ex);
            _ready.Set();
        }
    }

    private static void Post(Action action)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess()) action();
        else dispatcher.BeginInvoke(action);
    }

    private Icon LoadIcon()
    {
        try
        {
            if (File.Exists(_iconPath)) return new Icon(_iconPath);
        }
        catch (Exception ex)
        {
            Log.Exception("TrayHost.LoadIcon", ex);
        }

        return SystemIcons.Application;
    }

    public void Dispose()
    {
        try
        {
            if (_icon is not null)
            {
                _icon.Visible = false;
                _icon.Dispose();
                _icon = null;
            }

            _menu?.Dispose();
            if (_thread is { IsAlive: true })
            {
                // ask the WinForms loop on that thread to stop
                System.Threading.Tasks.Task.Run(() =>
                {
                    try { System.Windows.Forms.Application.Exit(); } catch { }
                });
            }
        }
        catch
        {
            // shutdown is best effort
        }
    }
}
