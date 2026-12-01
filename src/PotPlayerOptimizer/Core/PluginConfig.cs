using System.Globalization;
using System.Text;

namespace PotPlayerOptimizer.Core;

/// <summary>把界面设置写成插件读取的 INI（%APPDATA%\PotPlayerOptimizer\plugin.ini）。</summary>
public static class PluginConfig
{
    public static string FilePath => Path.Combine(SettingsStore.DirectoryPath, "plugin.ini");

    public static void Save(AppSettings s)
    {
        Directory.CreateDirectory(SettingsStore.DirectoryPath);

        var sb = new StringBuilder();
        sb.AppendLine("[general]");
        sb.AppendLine($"enabled={(s.Enabled ? 1 : 0)}");
        sb.AppendLine($"hold_delay_ms={s.HoldDelayMs}");
        sb.AppendLine($"show_overlay={(s.ShowOverlay ? 1 : 0)}");
        sb.AppendLine($"process_injected_keys={(s.ProcessInjectedKeys ? 1 : 0)}");
        sb.AppendLine($"speed_mode={ModeText(s.SpeedMode)}");
        sb.AppendLine($"speed_step={s.SpeedStep.ToString("0.###", CultureInfo.InvariantCulture)}");
        sb.AppendLine($"rewind_interval_ms={s.RewindIntervalMs}");
        sb.AppendLine($"binding_count={s.Bindings.Count}");

        for (int i = 0; i < s.Bindings.Count; i++)
        {
            var b = s.Bindings[i];
            sb.AppendLine();
            sb.AppendLine($"[binding{i + 1}]");
            sb.AppendLine($"vk={b.Vk}");
            sb.AppendLine($"mods={KeyNames.ToPluginMods(b.Mods)}");
            sb.AppendLine($"action={ActionText(b.Action)}");
            sb.AppendLine($"speed={b.Speed.ToString("0.###", CultureInfo.InvariantCulture)}");
            sb.AppendLine($"fps={b.Fps}");
        }

        // 插件用 GetPrivateProfileIntW / GetPrivateProfileStringW 读取，ANSI 即可；不要 BOM。
        File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(false));
    }

    private static string ModeText(SpeedControlMode mode) => mode switch
    {
        SpeedControlMode.Exact => "exact",
        SpeedControlMode.Absolute => "absolute",
        SpeedControlMode.Delta => "delta",
        _ => "auto"
    };

    private static string ActionText(HoldAction action) => action switch
    {
        HoldAction.Rewind => "rewind",
        HoldAction.Reverse => "reverse",
        _ => "speed"
    };
}
