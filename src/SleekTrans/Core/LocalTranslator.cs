using System.IO;
using System.Text;
using LLama;
using LLama.Common;

namespace SleekTrans;

/// <summary>
/// Fully in-process offline translation via LLamaSharp (llama.cpp). No server, no port, no network.
/// Model loads lazily on first use, so the game keeps the machine to itself until you actually need a line.
/// </summary>
internal sealed class LocalTranslator : IDisposable
{
    private const string SystemPrompt =
        "你是游戏汉化译者。把用户输入的原文翻译成简体中文。规则：" +
        "1) 只输出译文，不要解释、不要重复原文、不要加引号；" +
        "2) 即使是产品名、软件名、人名、地名、专有名词，也一律给出中文译名（音译或意译），绝对不要把英文原样留在译文中；" +
        "3) 保留数字与符号；4) 口语自然，符合游戏对话语气。";

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly string _modelPath;
    private readonly int _threads;
    private readonly bool _forceChinese;

    private ModelParams? _parameters;
    private LLamaWeights? _weights;
    private string? _loadError;

    public LocalTranslator(string modelPath, int threads, bool forceChinese = true)
    {
        _modelPath = modelPath;
        _forceChinese = forceChinese;
        // threads <= 0 means "auto": a quarter of the cores, so a game keeps the rest
        int wanted = threads <= 0 ? Math.Max(2, Environment.ProcessorCount / 4) : threads;
        _threads = Math.Clamp(wanted, 1, Math.Max(1, Environment.ProcessorCount - 1));
    }

    public bool ModelExists => File.Exists(_modelPath);

    /// <summary>Loads the weights ahead of time so the first real translation isn't stuck paying for it.</summary>
    public async Task<bool> EnsureLoadedAsync(CancellationToken ct = default)
    {
        if (!ModelExists) return false;
        if (_weights is not null) return true;

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_weights is not null) return true;
            var parameters = GetParameters();
            _weights = await Task.Run(() => LLamaWeights.LoadFromFile(parameters), ct).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex)
        {
            _loadError ??= ex.Message;
            return false;
        }
        finally
        {
            _gate.Release();
        }
    }

    private ModelParams GetParameters() => _parameters ??= new ModelParams(_modelPath)
    {
        ContextSize = 1024,
        GpuLayerCount = 0,   // CPU only: the GPU stays with the game
        Threads = _threads,
        BatchSize = 128
    };

    public async Task<string> TranslateAsync(string text, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(text)) return text;
        if (!ModelExists) return text + "\n\n[缺少模型文件：" + _modelPath + "]";

        var prompt =
            "<|im_start|>system\n" + SystemPrompt + "<|im_end|>\n" +
            "<|im_start|>user\n" + text + "<|im_end|>\n" +
            "<|im_start|>assistant\n";

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_loadError is not null) return "[本地翻译不可用：" + _loadError + "]";

            var parameters = GetParameters();

            _weights ??= await Task.Run(() => LLamaWeights.LoadFromFile(parameters), ct).ConfigureAwait(false);
            var executor = new StatelessExecutor(_weights, parameters);
            var inference = new InferenceParams
            {
                MaxTokens = 192,
                AntiPrompts = new[] { "<|im_end|>", "<|endoftext|>" }
            };

            async Task<string> InferAsync(string p)
            {
                var acc = new StringBuilder();
                await foreach (var token in executor.InferAsync(p, inference, ct).ConfigureAwait(false))
                    acc.Append(token);
                return Clean(acc.ToString());
            }

            var result = await InferAsync(prompt).ConfigureAwait(false);

            // One neutral retry only when the model literally echoed the input back.
            // (No example-driven "forced translation": a 1.5B model hallucinates wildly
            //  under that prompt — e.g. "NVIDIA App" -> "网易云音乐".)
            if (Normalize(result) == Normalize(text))
            {
                var retry =
                    "<|im_start|>system\n" + SystemPrompt + "<|im_end|>\n" +
                    "<|im_start|>user\n把这句译成简体中文，只输出译文：" + text + "<|im_end|>\n" +
                    "<|im_start|>assistant\n";

                var second = await InferAsync(retry).ConfigureAwait(false);
                if (Normalize(second) != Normalize(text)) result = second;
            }

            return result;
        }
        catch (Exception ex)
        {
            _loadError ??= ex.Message;
            return "[本地翻译出错：" + ex.Message + "]";
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Label / product-name translation: general by design (no word list), but told to
    /// transliterate rather than invent, so unknown names come out as Chinese instead of
    /// 网易云音乐-style nonsense.
    /// </summary>
    public async Task<string> TranslateLabelAsync(string text, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(text)) return text;
        if (!ModelExists) return text;

        const string labelSystem =
            "你是软件名和产品名的本地化译员。把英文名称译成简体中文。规则：" +
            "1) 有通行中文译名的用通行译名；" +
            "2) 没有通行中文译名的，按读音音译成汉字（例：Blockbench 译作布洛克本奇）；" +
            "3) 绝不输出英文原文，绝不解释，绝不编造与原意无关的内容；" +
            "4) 只输出译文。";

        var prompt =
            "<|im_start|>system\n" + labelSystem + "<|im_end|>\n" +
            "<|im_start|>user\n" + text + "<|im_end|>\n" +
            "<|im_start|>assistant\n";

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_loadError is not null) return text;

            var parameters = GetParameters();
            _weights ??= await Task.Run(() => LLamaWeights.LoadFromFile(parameters), ct).ConfigureAwait(false);

            var executor = new StatelessExecutor(_weights, parameters);
            var inference = new InferenceParams
            {
                MaxTokens = 48,
                AntiPrompts = new[] { "<|im_end|>", "<|endoftext|>" }
            };

            var sb = new StringBuilder();
            await foreach (var token in executor.InferAsync(prompt, inference, ct).ConfigureAwait(false))
                sb.Append(token);

            var result = Clean(sb.ToString());
            return string.IsNullOrWhiteSpace(result) ? text : result;
        }
        catch (Exception ex)
        {
            _loadError ??= ex.Message;
            return text;
        }
        finally
        {
            _gate.Release();
        }
    }

    private static string Normalize(string s) =>
        new string(s.Where(c => !char.IsWhiteSpace(c) && !char.IsPunctuation(c)).ToArray()).ToLowerInvariant();

    private static bool HasChinese(string s) =>
        s.Any(c => c is >= '\u4E00' and <= '\u9FFF');

    private static string Clean(string raw)
    {
        var s = raw.Trim();
        int cut = s.IndexOf("译文：", StringComparison.Ordinal);
        if (cut is >= 0 and < 12) s = s[(cut + 3)..].Trim();
        return s.Trim('"', '「', '」', '\'', ' ');
    }

    public void Dispose()
    {
        _weights?.Dispose();
        _weights = null;
        _parameters = null;
        _gate.Dispose();
    }
}
