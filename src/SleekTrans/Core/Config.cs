using System.IO;
using System.Text.Json;

namespace SleekTrans;

internal sealed class Config
{
    /// <summary>配置结构版本。老配置文件会被迁移到新默认值，避免"改了代码但跑的还是旧配置"。</summary>
    public int Version { get; set; } = 4;

    // 空 = 不注册额外热键（Alt+Q / Ctrl+Alt+T 是写死的，不受这里影响）
    public string Hotkey { get; set; } = "";
    public string SourceLanguage { get; set; } = "ja";
    public string TargetLanguage { get; set; } = "zh-Hans";
    public string OverlayBackground { get; set; } = "#F0141620";
    public double OverlayOpacity { get; set; } = 0.94;
    public string OverlayForeground { get; set; } = "#FFF2F4F8";
    public double FontSize { get; set; } = 20;
    public int AutoDismissMs { get; set; } = 0;
    public int Padding { get; set; } = 6;
    /// <summary>一次送进翻译的最大字符数，超了截断（避免误框一屏文字后等半天）</summary>
    public int MaxChars { get; set; } = 400;
    public string OcrEngine { get; set; } = "auto";
    /// <summary>off | local | llama</summary>
    public string Translator { get; set; } = "local";
    public string LlamaEndpoint { get; set; } = "http://127.0.0.1:8080";
    /// <summary>空 = 用程序目录下 models\gguf\qwen2.5-1.5b-instruct-q4_k_m.gguf</summary>
    public string LocalModelPath { get; set; } = "";
    public int Threads { get; set; } = 0;
    /// <summary>词表没命中时，让模型硬翻一次（可能瞎编，可关）</summary>
    public bool ForceChinese { get; set; } = true;
    /// <summary>短名字/标签先用内置词表强制翻译（NVIDIA App -> 英伟达 应用）</summary>
    public bool LabelDictionary { get; set; } = true;
    /// <summary>把整个进程降到 BelowNormal，游戏优先拿到 CPU</summary>
    public bool LowPriority { get; set; } = true;
    /// <summary>启动后自动在后台预热翻译模型，避免第一次按热键要等</summary>
    public bool WarmupOnStart { get; set; } = true;
    /// <summary>译文面板显示时，点一下屏幕任意位置就收起</summary>
    public bool ClickToDismiss { get; set; } = true;
    /// <summary>译文面板最长停留时间，0 = 不自动收（有 Esc / 点击 / 热键三条退路）</summary>
    public int MaxOverlayMs { get; set; } = 0;
    /// <summary>启动时在右下角提示一条"已在后台"，避免找不到托盘</summary>
    public bool ShowStartToast { get; set; } = true;
    /// <summary>启动时显示那个小主窗口（任务栏上有图标，右键能退出）</summary>
    public bool ShowMainWindow { get; set; } = true;

    public static string DefaultModelPath =>
        Path.Combine(AppContext.BaseDirectory, "models", "gguf", "qwen2.5-1.5b-instruct-q4_k_m.gguf");

    public string ResolveModelPath() =>
        string.IsNullOrWhiteSpace(LocalModelPath) ? DefaultModelPath : LocalModelPath;

    public static string Dir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SleekTrans");

    public static string Path_ => Path.Combine(Dir, "config.json");

    public static Config Load()
    {
        Config? cfg = null;
        try
        {
            if (File.Exists(Path_))
                cfg = JsonSerializer.Deserialize<Config>(File.ReadAllText(Path_));
        }
        catch
        {
            cfg = null;
        }

        if (cfg is null)
        {
            cfg = new Config();
            cfg.Save();
            Log.Write($"config created: hotkey={cfg.Hotkey} translator={cfg.Translator}");
            return cfg;
        }

        // 老配置里的 Hotkey 是给左 Alt 用的（或者就是默认的 Alt+Q），现在这些都写死了，清空
        if (cfg.Version < 4)
        {
            Log.Write($"migrating config v{cfg.Version} -> v4 (hotkey '{cfg.Hotkey}' -> 无，改为写死的 Alt+Q / Ctrl+Alt+T)");
            cfg.Hotkey = "";
            cfg.Version = 4;
            cfg.Save();
        }

        return cfg;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(Path_, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch
        {
            // config persistence is best effort
        }
    }
}
