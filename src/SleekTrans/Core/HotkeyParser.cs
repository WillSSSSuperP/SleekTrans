namespace SleekTrans;

internal static class HotkeyParser
{
    public static string Display(string? text)
    {
        var s = (text ?? "").Trim();
        return s.ToUpperInvariant();
    }
    /// <summary>"F9", "Ctrl+Alt+T" ... -> (virtual key, modifiers)</summary>
    public static (uint Vk, uint Mods) Parse(string text)
    {
        uint mods = 0;
        uint vk = 0x78; // F9 fallback

        if (string.IsNullOrWhiteSpace(text)) return (vk, mods);

        foreach (var raw in text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            switch (raw.ToLowerInvariant())
            {
                case "ctrl":
                case "control":
                    mods |= Native.MOD_CONTROL;
                    break;
                case "alt":
                    mods |= Native.MOD_ALT;
                    break;
                case "shift":
                    mods |= Native.MOD_SHIFT;
                    break;
                case "win":
                case "windows":
                    mods |= Native.MOD_WIN;
                    break;
                default:
                    vk = ToVirtualKey(raw);
                    break;
            }
        }

        return (vk, mods);
    }

    private static uint ToVirtualKey(string key)
    {
        var k = key.Trim().ToUpperInvariant();

        if (k.Length >= 2 && k[0] == 'F' && int.TryParse(k.AsSpan(1), out int fn) && fn is >= 1 and <= 24)
            return (uint)(0x6F + fn); // F1 = 0x70

        if (k.Length == 1)
        {
            char c = k[0];
            if (c is >= 'A' and <= 'Z') return c;
            if (c is >= '0' and <= '9') return c;
        }

        return k switch
        {
            "SPACE" => 0x20,
            "TAB" => 0x09,
            "ENTER" => 0x0D,
            "ESC" => 0x1B,
            "INSERT" => 0x2D,
            "DELETE" => 0x2E,
            "HOME" => 0x24,
            "END" => 0x23,
            "PGUP" => 0x21,
            "PGDN" => 0x22,
            _ => 0x78
        };
    }
}
