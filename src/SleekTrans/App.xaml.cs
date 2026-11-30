using System.Windows;
using System.Windows.Threading;

namespace SleekTrans;

public partial class App : Application
{
    private AppHost? _host;

    protected override void OnStartup(StartupEventArgs e)
    {
        var args = Environment.GetCommandLineArgs().Skip(1).ToArray();
        Log.Write($"=== start {typeof(App).Assembly.GetName().Version} args=[{string.Join(' ', args)}] ===");
        Log.Write($"exe={Environment.ProcessPath} base={AppContext.BaseDirectory}");

        AppDomain.CurrentDomain.UnhandledException += (_, ex) =>
            Log.Write("UNHANDLED(domain): " + ex.ExceptionObject);

        DispatcherUnhandledException += (_, ex) =>
        {
            Log.Exception("dispatcher", ex.Exception);
            ex.Handled = true;

            // never die silently — this is what made the earlier bugs invisible
            try
            {
                MessageBox.Show(
                    "SleekTrans 内部出错（程序会继续运行）：\n\n" + ex.Exception.Message +
                    "\n\n日志：" + Log.Path + "\n\n可以按 Ctrl+Alt+S 打开状态窗口，点「复制诊断信息」。",
                    "SleekTrans", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch
            {
                // ignore
            }
        };

        TaskScheduler.UnobservedTaskException += (_, ex) =>
        {
            Log.Exception("task", ex.Exception);
            ex.SetObserved();
        };

        if (args.Length > 0 && args[0].Equals("--diag", StringComparison.OrdinalIgnoreCase))
        {
            Diag.Run();
            Shutdown(0);
            return;
        }

        if (args.Length > 0 && args[0].StartsWith("--selftest", StringComparison.OrdinalIgnoreCase))
        {
            int code = SelfTest.Run(args);
            Log.Write($"selftest {args[0]} -> {code}");
            Shutdown(code);
            return;
        }

        base.OnStartup(e);

        // single instance: running an old build next to a new one is the #1 source of confusion
        bool createdNew;
        _mutex = new System.Threading.Mutex(true, @"Global\SleekTrans.SingleInstance.v4", out createdNew);
        if (!createdNew)
        {
            Log.Write("another instance already running, asking it to show its window");

            try
            {
                using var ev = System.Threading.EventWaitHandle.OpenExisting(@"Local\SleekTrans.ShowWindow.v4");
                ev.Set();
            }
            catch (Exception ex)
            {
                Log.Exception("signal existing instance", ex);
            }

            MessageBox.Show(
                "SleekTrans 已经在后台运行，窗口已经帮你叫出来了。\n\n" +
                "如果没看到窗口，按 Ctrl+Alt+Q 退出后重新启动。",
                "SleekTrans", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown(0);
            return;
        }

        try
        {
            _host = new AppHost();
            _host.Start();
            Log.Write("startup complete");
        }
        catch (Exception ex)
        {
            Log.Exception("AppHost.Start", ex);
            MessageBox.Show(
                "启动失败：\n" + ex.Message + "\n\n日志：" + Log.Path,
                "SleekTrans", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private System.Threading.Mutex? _mutex;

    protected override void OnExit(ExitEventArgs e)
    {
        Log.Write($"exit code={e.ApplicationExitCode}");
        _host?.Dispose();
        base.OnExit(e);
    }
}
