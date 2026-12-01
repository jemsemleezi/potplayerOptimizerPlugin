using System.Reflection;

namespace PotPlayerOptimizer.Core;

/// <summary>把内嵌的插件 DLL 与 AngelScript 入口释放到 PotPlayer 扩展目录。</summary>
public static class PluginInstaller
{
    public const string DllName = "PPOPlugin.dll";
    public const string ScriptName = "PlaybackStatistics - PotPlayer Optimizer.as";

    public static string StatisticsDir(string potPlayerExe) =>
        Path.Combine(Path.GetDirectoryName(potPlayerExe) ?? "", "Extension", "Playback", "Statistics");

    public static string DllPath(string potPlayerExe) => Path.Combine(StatisticsDir(potPlayerExe), DllName);
    public static string ScriptPath(string potPlayerExe) => Path.Combine(StatisticsDir(potPlayerExe), ScriptName);

    public static bool HasPayload =>
        Assembly.GetExecutingAssembly().GetManifestResourceInfo("PPOPlugin.dll") != null;

    public static bool IsInstalled(string potPlayerExe) =>
        File.Exists(DllPath(potPlayerExe)) && File.Exists(ScriptPath(potPlayerExe));

    public static void Install(string potPlayerExe)
    {
        if (!File.Exists(potPlayerExe))
            throw new FileNotFoundException("没有找到 PotPlayer 主程序。", potPlayerExe);

        string dir = StatisticsDir(potPlayerExe);
        Directory.CreateDirectory(dir);

        ExtractResource("PPOPlugin.dll", DllPath(potPlayerExe));
        ExtractResource("PPOPlugin.as", ScriptPath(potPlayerExe));
    }

    public static void Uninstall(string potPlayerExe)
    {
        TryDelete(DllPath(potPlayerExe));
        TryDelete(ScriptPath(potPlayerExe));
    }

    private static void ExtractResource(string name, string target)
    {
        using Stream? stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        if (stream == null)
            throw new InvalidOperationException($"程序内缺少资源 {name}，请重新生成配置器。");

        string tmp = target + ".tmp";
        using (var file = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            stream.CopyTo(file);

        if (File.Exists(target)) File.Delete(target);
        File.Move(tmp, target);
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }
}
