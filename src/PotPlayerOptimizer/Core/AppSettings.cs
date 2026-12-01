using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using PotPlayerOptimizer.Core.FileAssoc;

namespace PotPlayerOptimizer.Core;

public enum HoldAction
{
    /// <summary>长按倍速播放（松开恢复）</summary>
    Speed = 0,
    /// <summary>长按连续快退（相当于连续按 ←，可加速）</summary>
    Rewind = 1,
    /// <summary>长按逐帧倒放（暂停后逐帧后退，松开恢复播放）</summary>
    Reverse = 2
}

public enum SpeedControlMode
{
    /// <summary>自动：新版本用精确 API，旧版本用增量步进（保留原速）</summary>
    Auto = 0,
    /// <summary>精确：直接设置到目标倍速（需要 2023-08-30 之后的 PotPlayer）</summary>
    Exact = 1,
    /// <summary>绝对：先回到 1×，再步进到目标倍速，松开回 1×</summary>
    Absolute = 2,
    /// <summary>增量：在当前速度上增加固定倍率，松开再减回去（保留原速）</summary>
    Delta = 3
}

public sealed class KeyBinding
{
    /// <summary>虚拟键码，例如 0x25 = 左方向键</summary>
    public int Vk { get; set; }

    /// <summary>修饰键：1=Ctrl 2=Shift 4=Alt 8=Win</summary>
    public uint Mods { get; set; }

    public HoldAction Action { get; set; } = HoldAction.Speed;

    /// <summary>Speed 动作使用的目标倍速</summary>
    public double Speed { get; set; } = 3.0;

    /// <summary>Reverse 动作使用的帧率</summary>
    public int Fps { get; set; } = 24;

    [JsonIgnore]
    public string KeyText => KeyNames.Describe(Vk, Mods);

    [JsonIgnore]
    public string ActionText => Action switch
    {
        HoldAction.Speed => $"倍速 {Speed:0.0}×",
        HoldAction.Rewind => "连续快退",
        HoldAction.Reverse => $"逐帧倒放 {Fps} fps",
        _ => Action.ToString()
    };

    public KeyBinding Clone() => (KeyBinding)MemberwiseClone();

    public bool SameKey(KeyBinding other) => Vk == other.Vk && Mods == other.Mods;
}

public sealed class AssociationSettings
{
    public bool Enabled { get; set; } = true;

    /// <summary>守护：关联被系统/其他软件改掉时自动改回来</summary>
    public bool Guard { get; set; } = true;

    /// <summary>守护检查间隔（秒）</summary>
    public int GuardIntervalSeconds { get; set; } = 2;

    public List<string> Extensions { get; set; } = new(FileAssociationService.RecommendedVideoAndPlaylist);
}

public sealed class AppSettings
{
    public string PotPlayerPath { get; set; } = "";

    public bool Enabled { get; set; } = true;

    public bool StartWithWindows { get; set; } = false;

    public int HoldDelayMs { get; set; } = 280;

    public bool ShowOverlay { get; set; } = true;

    /// <summary>同时让 PotPlayer 自己的 OSD 显示信息（新版本支持）</summary>
    public bool UsePlayerOsd { get; set; } = false;

    public SpeedControlMode SpeedMode { get; set; } = SpeedControlMode.Auto;

    /// <summary>PotPlayer 的倍速调节步长（默认 0.1，需与 PotPlayer 设置“速度调整单位”一致）</summary>
    public double SpeedStep { get; set; } = 0.1;

    public int RewindIntervalMs { get; set; } = 120;

    public List<KeyBinding> Bindings { get; set; } = CreateDefaultBindings();

    public AssociationSettings Association { get; set; } = new();

    /// <summary>调试用：是否处理注入的按键（默认关闭，防止自己注入的按键被再次拦截）</summary>
    public bool ProcessInjectedKeys { get; set; } = false;

    public static List<KeyBinding> CreateDefaultBindings() => new()
    {
        new KeyBinding { Vk = 0x25, Mods = 0, Action = HoldAction.Reverse, Fps = 24 }, // ← 倒放
        new KeyBinding { Vk = 0x27, Mods = 0, Action = HoldAction.Speed, Speed = 3.0 } // → 倍速
    };

    public AppSettings Clone()
    {
        var json = JsonSerializer.Serialize(this, SettingsStore.JsonOptions);
        return JsonSerializer.Deserialize<AppSettings>(json, SettingsStore.JsonOptions) ?? new AppSettings();
    }
}

public static class SettingsStore
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static string DirectoryPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PotPlayerOptimizer");

    public static string FilePath => Path.Combine(DirectoryPath, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                string json = File.ReadAllText(FilePath, Encoding.UTF8);
                var s = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (s != null)
                {
                    s.Bindings ??= AppSettings.CreateDefaultBindings();
                    s.Association ??= new AssociationSettings();
                    s.Association.Extensions ??= new List<string>();

                    // 修正历史版本写入的 WinForms 修饰键格式
                    foreach (var b in s.Bindings)
                        b.Mods = KeyNames.ToPluginMods(b.Mods);

                    return s;
                }
            }
        }
        catch (Exception ex)
        {
            Logger.Error("读取设置失败，使用默认设置", ex);
        }

        return new AppSettings();
    }

    public static void Save(AppSettings settings)
    {
        Directory.CreateDirectory(DirectoryPath);
        string json = JsonSerializer.Serialize(settings, JsonOptions);
        string tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, json, new UTF8Encoding(true));
        File.Copy(tmp, FilePath, true);
        File.Delete(tmp);
    }
}

public static class KeyNames
{
    private static readonly Dictionary<int, string> Special = new()
    {
        [0x08] = "Backspace", [0x09] = "Tab", [0x0D] = "Enter", [0x13] = "Pause",
        [0x14] = "CapsLock", [0x1B] = "Esc", [0x20] = "Space", [0x21] = "PgUp",
        [0x22] = "PgDn", [0x23] = "End", [0x24] = "Home", [0x25] = "←",
        [0x26] = "↑", [0x27] = "→", [0x28] = "↓", [0x2C] = "PrtSc",
        [0x2D] = "Insert", [0x2E] = "Delete", [0x5B] = "Win", [0x5C] = "RWin",
        [0x5D] = "Menu", [0x90] = "NumLock", [0x91] = "ScrollLock",
        [0xBA] = ";", [0xBB] = "=", [0xBC] = ",", [0xBD] = "-", [0xBE] = ".",
        [0xBF] = "/", [0xC0] = "`", [0xDB] = "[", [0xDC] = "\\", [0xDD] = "]",
        [0xDE] = "'"
    };

    /// <summary>
    /// 把 WinForms 的 Keys.Modifiers（Ctrl=0x20000 Shift=0x10000 Alt=0x40000）
    /// 转成插件使用的格式：1=Ctrl 2=Shift 4=Alt 8=Win 16=RWin。
    /// 已经是插件格式（< 0x10000）的值原样返回。
    /// </summary>
    public static uint ToPluginMods(uint mods)
    {
        if (mods < 0x10000) return mods;

        uint result = 0;
        if ((mods & 0x20000) != 0) result |= 1;   // Keys.Control
        if ((mods & 0x10000) != 0) result |= 2;   // Keys.Shift
        if ((mods & 0x40000) != 0) result |= 4;   // Keys.Alt
        return result;
    }

    public static string Describe(int vk, uint mods)
    {
        mods = ToPluginMods(mods);
        var sb = new StringBuilder();
        if ((mods & 1) != 0) sb.Append("Ctrl + ");
        if ((mods & 2) != 0) sb.Append("Shift + ");
        if ((mods & 4) != 0) sb.Append("Alt + ");
        if ((mods & 8) != 0) sb.Append("Win + ");
        if ((mods & 16) != 0) sb.Append("RWin + ");

        if (Special.TryGetValue(vk, out string? name)) sb.Append(name);
        else if (vk >= 0x70 && vk <= 0x87) sb.Append("F").Append(vk - 0x6F);
        else if (vk >= 0x30 && vk <= 0x39) sb.Append((char)vk);
        else if (vk >= 0x41 && vk <= 0x5A) sb.Append((char)vk);
        else if (vk >= 0x60 && vk <= 0x69) sb.Append("Num").Append(vk - 0x60);
        else if (vk >= 0x6A && vk <= 0x6F)
        {
            string[] ops = { "Num*", "Num+", "NumEnter", "Num-", "Num.", "Num/" };
            sb.Append(ops[vk - 0x6A]);
        }
        else sb.Append("VK_").Append(vk.ToString("X2"));

        return sb.ToString();
    }
}
