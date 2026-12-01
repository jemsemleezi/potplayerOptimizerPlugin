using PotPlayerOptimizer.Core;
using PotPlayerOptimizer.UI;

namespace PotPlayerOptimizer;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Logger.Error("未处理异常", e.ExceptionObject as Exception);
        Application.ThreadException += (_, e) => Logger.Error("界面线程异常", e.Exception);

        var settings = SettingsStore.Load();
        if (string.IsNullOrWhiteSpace(settings.PotPlayerPath) || !File.Exists(settings.PotPlayerPath))
            settings.PotPlayerPath = PotPlayerController.FindPotPlayerPath() ?? settings.PotPlayerPath;

        // 保证插件启动时读到的是当前设置
        PluginConfig.Save(settings);

        // 命令行模式（供安装脚本调用）：--install [PotPlayer.exe] / --uninstall [PotPlayer.exe]
        if (args.Length > 0)
            return RunCommand(args, settings);

        Logger.Info($"配置器启动，PotPlayer = {settings.PotPlayerPath}");
        Application.Run(new MainForm(settings));
        return 0;
    }

    private static int RunCommand(string[] args, AppSettings settings)
    {
        string command = args[0].ToLowerInvariant();
        if (args.Length > 1 && File.Exists(args[1]))
            settings.PotPlayerPath = args[1];

        try
        {
            switch (command)
            {
                case "--install":
                    if (!File.Exists(settings.PotPlayerPath)) return 2;
                    SettingsStore.Save(settings);
                    PluginInstaller.Install(settings.PotPlayerPath);
                    Logger.Info("命令行安装插件到 " + PluginInstaller.StatisticsDir(settings.PotPlayerPath));
                    return 0;

                case "--uninstall":
                    if (!File.Exists(settings.PotPlayerPath)) return 2;
                    PluginInstaller.Uninstall(settings.PotPlayerPath);
                    Logger.Info("命令行卸载插件");
                    return 0;

                default:
                    return 3;
            }
        }
        catch (Exception ex)
        {
            Logger.Error("命令行执行失败：" + command, ex);
            return 1;
        }
    }
}
