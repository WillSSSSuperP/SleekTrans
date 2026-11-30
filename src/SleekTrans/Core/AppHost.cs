using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SleekTrans;

/// <summary>Owns the tray icon, the global hotkey and the hotkey -> select -> capture -> OCR -> translate -> overlay cycle.</summary>
internal sealed class AppHost : IDisposable
{
    private const int HotkeyId = 0xA1;
    private const int BackupHotkeyId = 0xA2;
    private const int EscHotkeyId = 0xA3;
    private const int CustomHotkeyId = 0xA7;
    private const int StatusHotkeyId = 0xA5;
    private const int ExitHotkeyId = 0xA6;

    private DateTime _lastTrigger = DateTime.MinValue;

    private readonly Config _cfg = Config.Load();
    private readonly OcrService _ocr = new();
    private readonly Translator _translator;

    private HwndSource? _msgWindow;
    private TrayHost? _tray;
    private RegionSelectorWindow? _selector;
    private OverlayWindow? _overlay;
    private OverlayWindow? _toast;
    private StatusWindow? _status;
    private MainWindow? _main;
    private System.Threading.EventWaitHandle? _showEvent;
    private DismissCatcherWindow? _catcher;
    private string _lastSummary = "还没用过";
    private string _lastOcr = "";
    private string _lastTranslation = "";
    private string _lastError = "";
    private int _taskbarCreatedMessage;
    private bool _busy;

    public AppHost()
    {
        _translator = new Translator(_cfg);
    }

    #region 启动 / 生命周期

    public void Start()
    {
        if (_cfg.LowPriority)
        {
            try { System.Diagnostics.Process.GetCurrentProcess().PriorityClass = System.Diagnostics.ProcessPriorityClass.BelowNormal; }
            catch { /* not fatal */ }
        }

        Log.Write($"Start: hotkey={_cfg.Hotkey} translator={_cfg.Translator}");

        _msgWindow = new HwndSource(new HwndSourceParameters("SleekTransMessageWindow")
        {
            Width = 0,
            Height = 0,
            WindowStyle = 0
        });
        _msgWindow.AddHook(WndProc);
        _taskbarCreatedMessage = (int)Native.RegisterWindowMessage("TaskbarCreated");
        Log.Write("message window created");

        // 两个热键是写死的：Alt+Q 和 Ctrl+Alt+T，不可修改
        bool primaryOk = Native.RegisterHotKey(_msgWindow.Handle, HotkeyId,
            Native.MOD_ALT | Native.MOD_NOREPEAT, 0x51 /*Q*/);
        Log.Write($"RegisterHotKey(Alt+Q) = {primaryOk}");

        bool backupOk = Native.RegisterHotKey(_msgWindow.Handle, BackupHotkeyId,
            Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_NOREPEAT, 0x54 /*T*/);
        Log.Write($"RegisterHotKey(Ctrl+Alt+T) = {backupOk}");

        // 用户自己填的那个（config.json 的 Hotkey，默认空 = 没有额外热键）
        bool customOk = false;
        if (!string.IsNullOrWhiteSpace(_cfg.Hotkey))
        {
            var (vk, mods) = HotkeyParser.Parse(_cfg.Hotkey);
            bool sameAsFixed = (vk == 0x51 && mods == Native.MOD_ALT)
                               || (vk == 0x54 && mods == (Native.MOD_CONTROL | Native.MOD_ALT));
            if (sameAsFixed)
            {
                Log.Write($"custom hotkey '{_cfg.Hotkey}' 与固定热键重复，跳过");
            }
            else
            {
                customOk = Native.RegisterHotKey(_msgWindow.Handle, CustomHotkeyId, mods | Native.MOD_NOREPEAT, vk);
                Log.Write($"RegisterHotKey(custom '{_cfg.Hotkey}') = {customOk}");
            }
        }
        else
        {
            Log.Write("custom hotkey: 未设置（Hotkey 为空）");
        }

        bool statusOk = Native.RegisterHotKey(_msgWindow.Handle, StatusHotkeyId,
            Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_NOREPEAT, 0x53 /*S*/);
        Log.Write($"RegisterHotKey(Ctrl+Alt+S status window) = {statusOk}");

        bool exitOk = Native.RegisterHotKey(_msgWindow.Handle, ExitHotkeyId,
            Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_NOREPEAT, 0x51 /*Q*/);
        Log.Write($"RegisterHotKey(Ctrl+Alt+Q quit) = {exitOk}");

        if (!primaryOk && !backupOk)
            MessageBox.Show(
                "Alt+Q 和 Ctrl+Alt+T 都被别的软件占了。\n\n日志：" + Log.Path,
                "SleekTrans", MessageBoxButton.OK, MessageBoxImage.Error);

        CreateTray();
        WarnIfModelMissing();
        StartWarmup();
        CreateMainWindow();
        _tray?.ShowBalloonTip(7000, "SleekTrans 已在后台", "按 Alt+Q 或 Ctrl+Alt+T 开始框选。", System.Windows.Forms.ToolTipIcon.Info);

        if (_cfg.ShowStartToast && _cfg.ClickToDismiss && !_cfg.ShowMainWindow)
        {
            ShowToast($"SleekTrans v{typeof(AppHost).Assembly.GetName().Version} 已在后台\n按 Alt+Q 或 Ctrl+Alt+T 框选 · Ctrl+Alt+Q 退出\n（这条 6 秒后自己消失）");
        }
    }

    #endregion

    #region 主窗口 / 提示

    private void CreateMainWindow()
    {
        try
        {
            _main = new MainWindow(
                typeof(AppHost).Assembly.GetName().Version?.ToString() ?? "?",
                "Alt+Q",
                new MainWindow.Actions
                {
                    OnCapture = () => { _main?.Hide(); TryToggle("main-window"); },
                    OnStatus = ShowStatusWindow,
                    OnQuit = () => Application.Current.Shutdown(),
                    OnHide = HideMainWindow
                });

                if (_cfg.ShowMainWindow) _main.Show();
            Log.Write("main window created, shown=" + _cfg.ShowMainWindow);
            StartShowWindowListener();
            }
        catch (Exception ex)
        {
            Log.Exception("CreateMainWindow", ex);
        }
    }

    /// <summary>Launching the exe again brings the existing window back instead of doing nothing.</summary>
    /// <summary>
    /// Raw Input (RIDEV_INPUTSINK) is the one mechanism that both sees every key and needs no
    /// hook. Registered on the real main window, because hidden 0x0 windows sometimes never
    /// receive WM_INPUT. Also doubles as the "is this process receiving keys at all" probe
    /// shown in the status window.
    /// </summary>

    private void StartShowWindowListener()
    {
        try
        {
            _showEvent = new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.AutoReset,
                @"Local\SleekTrans.ShowWindow.v4");

            var thread = new System.Threading.Thread(() =>
            {
                while (!_disposed)
                {
                    bool signaled = _showEvent.WaitOne(1000);
                    if (_disposed) return;
                    if (!signaled) continue;

                    Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (_main is null) return;
                        _main.Show();
                        _main.WindowState = WindowState.Normal;
                        _main.Activate();
                        Log.Write("another launch asked to show the window");
                    }));
                }
            })
            { IsBackground = true, Name = "SleekTrans.ShowWindow" };

            thread.Start();
            Log.Write("show-window listener started");
        }
        catch (Exception ex)
        {
            Log.Exception("StartShowWindowListener", ex);
        }
    }

    private bool _disposed;

    private void HideMainWindow()
    {
        _main?.Hide();
        Log.Write("main window hidden to tray");
        _tray?.ShowBalloonTip(7000, "SleekTrans 已最小化到托盘", "按 Alt+Q 框选；双击 SleekTrans.exe 可把窗口叫回来。", System.Windows.Forms.ToolTipIcon.Info);
    }

    private void ShowToast(string text)
    {
        try
        {
            var v = ScreenCapture.VirtualScreen();
            var rect = new Int32Rect(v.X + v.Width - 540, v.Y + v.Height - 200, 520, 130);
            var content = OverlayContent.Build(rect, text, _cfg, out _, out _, out _);
            _toast = new OverlayWindow(rect, content, 5000);
            _toast.Closed += (_, _) => _toast = null;
            _toast.Show();
            Log.Write("start toast shown");
        }
        catch (Exception ex)
        {
            Log.Exception("ShowToast", ex);
        }
    }

    /// <summary>All triggers funnel here: de-duplicates when both Alt routes fire at once.</summary>
    private void TryToggle(string source)
    {
        var now = DateTime.UtcNow;
        if ((now - _lastTrigger).TotalMilliseconds < 400)
        {
            Log.Write($"trigger '{source}' ignored (debounce)");
            return;
        }

        _lastTrigger = now;
        Log.Write($"trigger '{source}'");
        Toggle();
    }

    #endregion

    #region 状态 / 诊断

    private void ShowStatusWindow()
    {
        if (_status is not null)
        {
            _status.Activate();
            return;
        }

        _status = new StatusWindow(BuildStatusText(), new StatusWindow.Actions
        {
            OnTest = () => { _status?.Close(); TryToggle("status-window"); },
            OnOpenLog = OpenLogFile,
            OnQuit = () => Application.Current.Shutdown(),
            OnCopyDiag = CopyDiagnostics
        });
        _status.Closed += (_, _) => _status = null;
        _status.Show();
    }


    internal string BuildStatusText()
    {
        var lines = new List<string>
        {
            $"SleekTrans {typeof(AppHost).Assembly.GetName().Version}",
            "",
            $"热键：Alt+Q / Ctrl+Alt+T（固定）　自定义：{(string.IsNullOrWhiteSpace(_cfg.Hotkey) ? "无" : _cfg.Hotkey)}　退出：Ctrl+Alt+Q",
            $"托盘：{(_tray is null ? "无" : (_tray.Started ? "已创建" : "创建失败"))}",
            "",
            $"翻译：{(_translator.Enabled ? "启用" : "关闭")}，{((File.Exists(_cfg.ResolveModelPath())) ? "模型就位" : "缺少模型")}",
            $"上次识别：{_lastSummary}",
            "",
            $"上次原文：{Clip(_lastOcr)}",
            $"上次译文：{Clip(_lastTranslation)}",
            _lastError.Length > 0 ? $"上次错误：{Clip(_lastError)}" : "",
            "",
            "日志：" + Log.Path
        };
        return string.Join(Environment.NewLine, lines);
    }

    private static string Clip(string s)
    {
        var oneLine = s.Replace("\r", " ").Replace("\n", " ").Trim();
        return oneLine.Length <= 200 ? oneLine : oneLine[..200] + "…";
    }

    private void CopyDiagnostics()
    {
        try
        {
            var text = BuildStatusText() + Environment.NewLine + Environment.NewLine +
                       "----- 日志尾部 -----" + Environment.NewLine +
                       TailOfLog(40);
            System.Windows.Clipboard.SetText(text);
            _tray?.ShowBalloonTip(7000, "已复制", "诊断信息已复制到剪贴板，直接粘贴发给开发者即可。", System.Windows.Forms.ToolTipIcon.Info);
        }
        catch (Exception ex)
        {
            Log.Exception("CopyDiagnostics", ex);
        }
    }

    private static string TailOfLog(int lines)
    {
        try
        {
            var all = File.ReadAllLines(Log.Path);
            return string.Join(Environment.NewLine, all.Skip(Math.Max(0, all.Length - lines)));
        }
        catch
        {
            return "(读不到日志)";
        }
    }

    private void OpenLogFile()
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Log.Path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Exception("OpenLogFile", ex);
        }
    }


    private void StartWarmup()
    {
        if (!_cfg.WarmupOnStart) return;

        // let the game / desktop settle first, then quietly load the model in the background
        _ = Task.Run(async () =>
        {
            await Task.Delay(2500).ConfigureAwait(false);
            try { await _translator.WarmupAsync().ConfigureAwait(false); }
            catch { /* warmup is best effort */ }
        });
    }

    private void WarnIfModelMissing()
    {
        if (!_translator.Enabled) return;
        if (File.Exists(_cfg.ResolveModelPath())) return;

        _tray?.ShowBalloonTip(7000, "SleekTrans：翻译模型没找到", "会先只做 OCR。跑一次仓库里的 download-models.ps1，或把 GGUF 放到：\n" + _cfg.ResolveModelPath(), System.Windows.Forms.ToolTipIcon.Info);
    }


    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == 0x00FF) // WM_INPUT
        {
            handled = true;
            return IntPtr.Zero;
        }

        // Explorer restarted: our tray icon is gone, put it back
        if (_taskbarCreatedMessage != 0 && msg == _taskbarCreatedMessage)
        {
            Log.Write("TaskbarCreated received -> re-adding tray icon");
            if (_tray is not null) { _tray.Visible = false; _tray.Visible = true; }
            handled = true;
            return IntPtr.Zero;
        }

        if (msg == Native.WM_HOTKEY)
        {
            int id = wParam.ToInt32();
            if (id == HotkeyId || id == BackupHotkeyId)
            {
                Log.Write($"hotkey message id=0x{id:X}");
                Toggle();
                handled = true;
            }
            else if (id == EscHotkeyId)
            {
                if (_selector is not null)
                {
                    Log.Write("Esc pressed -> cancel selection");
                    _selector.Close();
                    _selector = null;
                }
                else
                {
                    Log.Write("Esc pressed -> dismiss overlay");
                    DismissOverlay();
                }
                handled = true;
            }
            else if (id == CustomHotkeyId)
            {
                TryToggle("custom");
                handled = true;
            }
            else if (id == StatusHotkeyId)
            {
                ShowStatusWindow();
                handled = true;
            }
            else if (id == ExitHotkeyId)
            {
                Log.Write("Ctrl+Alt+Q -> quit");
                Application.Current.Shutdown();
                handled = true;
            }
        }
        return IntPtr.Zero;
    }

    #endregion

    #region 托盘

    private void CreateTray()
    {
        // The icon lives on its own STA thread with a WinForms message loop.
        // Sharing WPF's dispatcher thread is what made it silently fail before.
        _tray = new TrayHost(
            $"SleekTrans v{typeof(AppHost).Assembly.GetName().Version}",
            IconPath,
            () => TryToggle("tray-menu"),
            () => ShowMainWindow("tray"),
            () => Application.Current.Shutdown());

        _tray.Start();

    }

    private static string IconPath
    {
        get
        {
            var local = Path.Combine(AppContext.BaseDirectory, "app.ico");
            return File.Exists(local) ? local : Path.Combine(AppContext.BaseDirectory, "app.ico");
        }
    }


    private void ShowMainWindow(string source)
    {
        if (_main is null) return;

        Log.Write($"show main window from {source}");
        _main.Show();
        _main.WindowState = WindowState.Normal;
        _main.Activate();
    }

    #endregion

    #region 框选 / 抓图 / 覆盖层

    private async void Toggle()
    {
        Log.Write($"Toggle: busy={_busy} overlay={_overlay is not null} selector={_selector is not null}");
        if (_busy) return;

        if (_overlay is not null || _catcher is not null)
        {
            DismissOverlay();
            return;
        }

        if (_selector is not null)
        {
            _selector.Close();
            _selector = null;
            return;
        }

        _busy = true;
        try
        {
            var selector = new RegionSelectorWindow();
            _selector = selector;

            var tcs = new TaskCompletionSource<Int32Rect?>();
            selector.RegionSelected += (_, r) => tcs.TrySetResult(r);
            selector.Closed += (_, _) => tcs.TrySetResult(null);

            selector.Show();

            // 选择器打开期间 Esc 也要能取消：注册成临时全局热键，和覆盖层同一套
            if (_msgWindow is not null)
            {
                bool escOk = Native.RegisterHotKey(_msgWindow.Handle, EscHotkeyId, Native.MOD_NOREPEAT, 0x1B);
                Log.Write($"Esc hotkey (selector) registered={escOk}");
            }

            var rect = await tcs.Task;
            _selector = null;
            UnregisterEsc();

            if (rect is null) return;

            // let the dim layer actually leave the screen before we grab pixels
            await Task.Delay(140);

            var bmp = ScreenCapture.Capture(rect.Value);
            await ProcessAsync(rect.Value, bmp);
        }
        catch (Exception ex)
        {
            MessageBox.Show("框选翻译失败：" + ex.Message, "SleekTrans",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _busy = false;
        }
    }

    private async Task ProcessAsync(Int32Rect rect, BitmapSource bmp)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        string text;
        string lang = "?";
        double score = 0;
        try
        {
            var read = await Task.Run(() => _ocr.RecognizeAuto(bmp));
            text = read.Text;
            lang = read.Language;
            score = read.Score;
        }
        catch (Exception ex)
        {
            ShowText(rect, "识别失败：\n" + ex.Message);
            return;
        }
        long ocrMs = clock.ElapsedMilliseconds;

        if (string.IsNullOrWhiteSpace(text))
        {
            ShowText(rect, "（没有识别到文字）");
            return;
        }

        // already Chinese: translating it would only damage it
        if (lang == "zh")
        {
            Log.Write($"ocr={ocrMs}ms lang=zh score={score:F2} -> already Chinese, no translation");
            ShowText(rect, text);
            return;
        }

        long trMs = 0;
        string ocrText = text;

        // Japanese: measured honestly — a JMdict-derived table gives 装備→装备 but also
        // 設定→确立, 実績→业绩, 宝箱→宝物胸. The model is better, so the dictionary is only a
        // fallback for when no model is available.
        bool handled = false;
        bool hasModel = _translator.Enabled && File.Exists(_cfg.ResolveModelPath());
        if (lang == "ja" && !hasModel && JaDictionary.Available && LooksLikeLabel(text))
        {
            var (jaText, coverage) = JaDictionary.Translate(text);
            if (coverage >= 0.80 && jaText.Any(c => c is >= '\u4E00' and <= '\u9FFF'))
            {
                text = jaText;
                handled = true;
                Log.Write($"ja label by dictionary (no model) coverage={coverage:F2}: '{Trim(ocrText)}' -> '{Trim(text)}'");
            }
        }

        // Per-language rules:
        //   English  -> dictionary FIRST (it gives 方块工作台 for Blockbench), model only when
        //               the dictionary maps nothing, transliteration as the last resort.
        //   Japanese -> model first, Japanese dictionary only when the model fails.
        bool label = LooksLikeLabel(text);
        if (handled)
        {
            // already produced upstream
        }
        else if (label && _cfg.LabelDictionary)
        {
            if (lang == "ja")
            {
                bool done = false;

                if (_translator.Enabled)
                {
                    var sw0 = System.Diagnostics.Stopwatch.StartNew();
                    var guess = await _translator.TranslateLabelAsync(text);
                    trMs = sw0.ElapsedMilliseconds;

                    if (IsUsableLabelGuess(guess, ocrText))
                    {
                        text = guess;
                        done = true;
                        Log.Write($"ja label by model: '{Trim(ocrText)}' -> '{Trim(text)}'");
                    }
                }

                if (!done)
                {
                    text = FallbackJapanese(text);
                    Log.Write($"ja label by dictionary: '{Trim(ocrText)}' -> '{Trim(text)}'");
                }
            }
            else
            {
                var (forced, mapped) = TermDictionary.TranslateLabel(text);

                if (mapped)
                {
                    text = forced;
                    Log.Write($"label by dictionary: '{Trim(ocrText)}' -> '{Trim(text)}'");
                }
                else if (_cfg.ForceChinese && _translator.Enabled)
                {
                    var sw0 = System.Diagnostics.Stopwatch.StartNew();
                    var guess = await _translator.TranslateLabelAsync(text);
                    trMs = sw0.ElapsedMilliseconds;

                    if (IsUsableLabelGuess(guess, ocrText))
                    {
                        text = guess;
                        Log.Write($"label by model: '{Trim(ocrText)}' -> '{Trim(text)}'");
                    }
                    else
                    {
                        text = TermDictionary.ForceChinese(text);
                        Log.Write($"label transliterated: '{Trim(ocrText)}' -> '{Trim(text)}'");
                    }
                }
                else
                {
                    text = TermDictionary.ForceChinese(text);
                }
            }
        }
        else if (_translator.Enabled)
        {
            if (_cfg.MaxChars > 0 && text.Length > _cfg.MaxChars)
                text = text[.._cfg.MaxChars];

            var trClock = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                text = await _translator.TranslateAsync(text);
            }
            catch (Exception ex)
            {
                text += "\n\n[翻译服务未响应：" + ex.Message + "]";
            }
            trMs = trClock.ElapsedMilliseconds;
        }
        else
        {
            Log.Write("translate skipped: Translator is off");
        }

        Log.Write($"ocr={ocrMs}ms({ocrText.Length}ch) lang={lang} score={score:F2} translate={trMs}ms enabled={_translator.Enabled} " +
                  $"model_exists={File.Exists(_cfg.ResolveModelPath())} " +
                  $"in='{Trim(ocrText)}' out='{Trim(text)}'");
        // 只保留纯译文：去掉 [地名]【计】 这类标注、词性前缀、义项列表
        var rawText = text;
        text = OutputText.Clean(text);
        if (OutputText.Differs(rawText, text))
            Log.Write($"output cleaned: '{Trim(rawText)}' -> '{Trim(text)}'");

        _lastSummary = $"{lang} 分数{score:F2} · 识别 {ocrText.Length} 字 · 翻译 {trMs}ms";
        _lastOcr = ocrText;
        _lastTranslation = text;
        Console.WriteLine($"[sleektrans] ocr={ocrMs}ms translate={trMs}ms chars={text.Length}");
        ShowText(rect, text);
    }

    private static string Trim(string s) => s.Length <= 60 ? s.Replace('\n', ' ') : s[..60].Replace('\n', ' ') + "…";

    /// <summary>Japanese label fallback: dictionary if it covers the whole label, else transliterate.</summary>
    private static string FallbackJapanese(string text)
    {
        var (jaText, coverage) = JaDictionary.Translate(text);
        return coverage >= 0.80 && jaText.Any(c => c is >= '\u4E00' and <= '\u9FFF')
            ? jaText
            : text;
    }

    /// <summary>Rejects model output that echoed the prompt, stayed English, or rambled.</summary>
    internal static bool IsUsableLabelGuess(string guess, string source)
    {
        if (string.IsNullOrWhiteSpace(guess)) return false;
        if (guess.Contains("译") || guess.Contains("英文") || guess.Contains('：') || guess.Contains(':')) return false;

        // a label translation should be label-shaped: no sentence punctuation, not longer than the source
        if (guess.IndexOfAny(new[] { '，', '。', '；', '、', '！', '？', '（', '）', '(', ')' }) >= 0) return false;

        var letters = guess.Count(char.IsAsciiLetter);
        if (letters > guess.Length * 0.5) return false;

        // a label must stay label-sized: at most a few characters longer than the source
        int limit = Math.Max(6, source.Length + 6);
        if (guess.Length > limit) return false;

        return guess.Any(c => c is >= '\u4E00' and <= '\u9FFF');
    }

    /// <summary>One to four words, no sentence punctuation -> a name/label, not a sentence.</summary>
    internal static bool LooksLikeLabel(string text)
    {
        var s = text.Trim();
        if (s.Length is 0 or > 28) return false;
        if (s.Any(c => "。！？!?；;：，、".Contains(c))) return false;
        if (s.Contains('.') && s.Length > 12) return false;

        var words = s.Split(new[] { ' ', '\t', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
        return words.Length <= 4;
    }

    private void ShowText(Int32Rect rect, string text)
    {
        CloseOverlay();

        var content = OverlayContent.Build(rect, text, _cfg, out _, out _, out _);

        if (_cfg.ClickToDismiss && _msgWindow is not null)
        {
            _catcher = new DismissCatcherWindow();
            _catcher.Clicked += (_, _) => DismissOverlay();
            _catcher.Show();
        }

        int dismissMs = _cfg.AutoDismissMs > 0 ? _cfg.AutoDismissMs : _cfg.MaxOverlayMs;
        _overlay = new OverlayWindow(rect, content, dismissMs);
        _overlay.Closed += (_, _) =>
        {
            UnregisterEsc();
            _catcher?.Close();
            _catcher = null;
            _overlay = null;
        };
        _overlay.Show();

        // while the panel is up, Esc closes it (registered as a temporary global hotkey)
        if (_msgWindow is not null)
        {
            bool ok = Native.RegisterHotKey(_msgWindow.Handle, EscHotkeyId, Native.MOD_NOREPEAT, 0x1B);
            Log.Write($"Esc hotkey registered={ok}");
        }
    }

    private void UnregisterEsc()
    {
        if (_msgWindow is not null)
            Native.UnregisterHotKey(_msgWindow.Handle, EscHotkeyId);
    }

    private void DismissOverlay()
    {
        _overlay?.Dismiss();
        _overlay = null;
        _catcher?.Close();
        _catcher = null;
        UnregisterEsc();
    }

    private void CloseOverlay()
    {
        if (_overlay is null && _catcher is null) return;
        DismissOverlay();
    }

    // ---- test hooks (used by --selftest-pipeline) ----
    internal IntPtr MessageHandle => _msgWindow?.Handle ?? IntPtr.Zero;
    internal RegionSelectorWindow? CurrentSelector => _selector;
    internal OverlayWindow? CurrentOverlay => _overlay;
    internal const int HotkeyMessageId = HotkeyId;
    internal const int BackupHotkeyMessageId = BackupHotkeyId;
    internal const int EscHotkeyMessageId = EscHotkeyId;
    internal void ToggleForTest() => Toggle();

    public void Dispose()
    {
        _disposed = true;
        _showEvent?.Set();
        _showEvent?.Dispose();
        _showEvent = null;
        Native.UnregisterHotKey(_msgWindow?.Handle ?? IntPtr.Zero, HotkeyId);
        Native.UnregisterHotKey(_msgWindow?.Handle ?? IntPtr.Zero, BackupHotkeyId);
        Native.UnregisterHotKey(_msgWindow?.Handle ?? IntPtr.Zero, CustomHotkeyId);
        Native.UnregisterHotKey(_msgWindow?.Handle ?? IntPtr.Zero, StatusHotkeyId);
        Native.UnregisterHotKey(_msgWindow?.Handle ?? IntPtr.Zero, ExitHotkeyId);
        _msgWindow?.Dispose();
        _msgWindow = null;

        if (_tray is not null)
        {
            _tray.Visible = false;
            _tray.Dispose();
            _tray = null;
        }

        _overlay?.Close();
        _toast?.Close();
        _status?.Close();
        _main?.Close();
        _catcher?.Close();
        _selector?.Close();
        _ocr.Dispose();
    }

    #endregion
}
