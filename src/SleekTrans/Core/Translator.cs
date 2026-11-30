using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;

namespace SleekTrans;

/// <summary>
/// Translation facade.
///   local -> in-process LLamaSharp (default, fully offline, no ports)
///   llama -> HTTP to an external llama-server
///   off   -> passthrough
/// </summary>
internal sealed class Translator : IDisposable
{
    private const string SystemPrompt =
        "你是游戏汉化译者。把用户输入的原文翻译成简体中文。规则：" +
        "1) 只输出译文，不要解释、不要重复原文、不要加引号；" +
        "2) 即使是产品名、软件名、人名、地名、专有名词，也一律给出中文译名（音译或意译），绝对不要把英文原样留在译文中；" +
        "3) 保留数字与符号；4) 口语自然，符合游戏对话语气。";

    private readonly Config _cfg;
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(60) };
    private LocalTranslator? _local;

    public Translator(Config cfg) => _cfg = cfg;

    public bool Enabled => !string.IsNullOrWhiteSpace(_cfg.Translator)
                           && !_cfg.Translator.Equals("off", StringComparison.OrdinalIgnoreCase);

    public async Task<string> TranslateAsync(string text, CancellationToken ct = default)
    {
        if (!Enabled || string.IsNullOrWhiteSpace(text)) return text;

        if (_cfg.Translator.Equals("local", StringComparison.OrdinalIgnoreCase))
        {
            _local ??= new LocalTranslator(_cfg.ResolveModelPath(), _cfg.Threads, _cfg.ForceChinese);
            // keep CPU-heavy decoding off the UI thread entirely
            return await Task.Run(() => _local.TranslateAsync(text, ct), ct).ConfigureAwait(false);
        }

        return await TranslateViaHttpAsync(text, ct);
    }

    /// <summary>Pre-load the offline model in the background so the first hotkey isn't slow.</summary>
    public async Task WarmupAsync(CancellationToken ct = default)
    {
        if (!Enabled) return;
        if (!_cfg.Translator.Equals("local", StringComparison.OrdinalIgnoreCase)) return;

        _local ??= new LocalTranslator(_cfg.ResolveModelPath(), _cfg.Threads);
        await _local.EnsureLoadedAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Label / product-name translation (used when the term table doesn't know the word).</summary>
    public async Task<string> TranslateLabelAsync(string text, CancellationToken ct = default)
    {
        if (!Enabled || string.IsNullOrWhiteSpace(text)) return text;

        if (_cfg.Translator.Equals("local", StringComparison.OrdinalIgnoreCase))
        {
            _local ??= new LocalTranslator(_cfg.ResolveModelPath(), _cfg.Threads, _cfg.ForceChinese);
            return await Task.Run(() => _local.TranslateLabelAsync(text, ct), ct).ConfigureAwait(false);
        }

        return await TranslateViaHttpAsync(text, ct);
    }

    private async Task<string> TranslateViaHttpAsync(string text, CancellationToken ct)
    {
        var body = new
        {
            model = "local",
            temperature = 0.2,
            max_tokens = 512,
            stream = false,
            messages = new object[]
            {
                new { role = "system", content = SystemPrompt },
                new { role = "user", content = text }
            }
        };

        var url = _cfg.LlamaEndpoint.TrimEnd('/') + "/v1/chat/completions";
        using var resp = await _http.PostAsJsonAsync(url, body, ct);
        resp.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        var content = doc.RootElement
            .GetProperty("choices")[0]
            .GetProperty("message")
            .GetProperty("content")
            .GetString();

        return string.IsNullOrWhiteSpace(content) ? text : content.Trim();
    }

    public async Task<bool> ProbeAsync(CancellationToken ct = default)
    {
        if (_cfg.Translator.Equals("local", StringComparison.OrdinalIgnoreCase))
            return File.Exists(_cfg.ResolveModelPath());

        try
        {
            using var resp = await _http.GetAsync(_cfg.LlamaEndpoint.TrimEnd('/') + "/health", ct);
            return resp.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    public void Dispose()
    {
        _local?.Dispose();
        _local = null;
        _http.Dispose();
    }
}
