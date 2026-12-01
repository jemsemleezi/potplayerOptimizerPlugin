using System.Text;

namespace PotPlayerOptimizer.Core;

internal static class Logger
{
    private static readonly object Sync = new();
    private static readonly string Dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PotPlayerOptimizer");
    private static readonly string FilePath = Path.Combine(Dir, "app.log");
    private static readonly LinkedList<string> Recent = new();

    public static string LogFilePath => FilePath;

    public static event Action<string>? LineAdded;

    public static void Info(string message) => Write("INFO", message);
    public static void Warn(string message) => Write("WARN", message);
    public static void Error(string message, Exception? ex = null) =>
        Write("ERROR", ex == null ? message : $"{message} :: {ex.GetType().Name}: {ex.Message}");

    private static void Write(string level, string message)
    {
        string line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}";
        lock (Sync)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                if (File.Exists(FilePath) && new FileInfo(FilePath).Length > 2 * 1024 * 1024)
                {
                    string bak = FilePath + ".1";
                    if (File.Exists(bak)) File.Delete(bak);
                    File.Move(FilePath, bak);
                }
                File.AppendAllText(FilePath, line + Environment.NewLine, Encoding.UTF8);
            }
            catch
            {
                // 日志失败不影晌主功能
            }

            Recent.AddLast(line);
            while (Recent.Count > 300) Recent.RemoveFirst();
        }

        try { LineAdded?.Invoke(line); } catch { }
    }

    public static string GetRecent(int maxLines = 200)
    {
        lock (Sync)
        {
            var sb = new StringBuilder();
            foreach (string line in Recent.TakeLast(maxLines)) sb.AppendLine(line);
            return sb.ToString();
        }
    }
}
