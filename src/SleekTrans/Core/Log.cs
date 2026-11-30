using System.IO;
using System.Text;

namespace SleekTrans;

/// <summary>Append-only startup/runtime log. First choice %APPDATA%\SleekTrans, fallback next to the exe.</summary>
internal static class Log
{
    private static string? _path;
    private static readonly object Gate = new();

    public static string Path
    {
        get
        {
            if (_path is not null) return _path;

            try
            {
                var dir = Config.Dir;
                Directory.CreateDirectory(dir);
                var candidate = System.IO.Path.Combine(dir, "SleekTrans.log");
                File.AppendAllText(candidate, "");
                _path = candidate;
            }
            catch
            {
                _path = System.IO.Path.Combine(AppContext.BaseDirectory, "SleekTrans.log");
            }

            return _path;
        }
    }

    public static void Write(string message)
    {
        try
        {
            lock (Gate)
            {
                File.AppendAllText(Path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}  {message}{Environment.NewLine}", Encoding.UTF8);
            }
        }
        catch
        {
            // logging must never take the app down
        }
    }

    public static void Exception(string where, Exception ex) =>
        Write($"EXCEPTION in {where}: {ex.GetType().Name}: {ex.Message}{Environment.NewLine}{ex.StackTrace}");
}
