using System.Diagnostics;
using System.Text;

namespace PotPlayerOptimizer.Core;

/// <summary>PotPlayer 外部控制（官方 SDK：WM_USER 消息 + WM_COMMAND 命令）</summary>
public sealed class PotPlayerController
{
    // ---- 官方 SDK（InternalSimpleCmd.h）----
    public const int POT_GET_PLAY_STATUS = 0x5006; // 0:停止 1:暂停 2:播放
    public const int POT_SET_PLAY_STATUS = 0x5007; // 0:切换 1:暂停 2:播放
    public const int POT_GET_SPEED = 0x5015;       // 200 ~ 12000 (0.2x ~ 12x)，2023-08-30 之后版本
    public const int POT_SET_SPEED = 0x5016;
    public const int POT_SET_SHOW_MESSAGE = 0x6040;

    // ---- WM_COMMAND 命令 ID ----
    public const int CMD_PLAY_PAUSE = 10014;
    public const int CMD_JUMP_BACK = 10059;
    public const int CMD_JUMP_FORWARD = 10060;
    public const int CMD_NEXT_FRAME = 10241;
    public const int CMD_PREV_FRAME = 10242;
    public const int CMD_GOTO_START = 10243;
    public const int CMD_SPEED_RESET = 10246;
    public const int CMD_SPEED_SLOWER = 10247;
    public const int CMD_SPEED_FASTER = 10248;

    private static readonly HashSet<string> ProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "PotPlayerMini64", "PotPlayerMini", "PotPlayer64", "PotPlayer"
    };

    private readonly object _sync = new();
    private IntPtr _hwnd;
    private uint _pid;
    private DateTime _lastSearch = DateTime.MinValue;
    private bool? _exactSpeedSupported;

    /// <summary>找到（或刷新）PotPlayer 主窗口。</summary>
    public IntPtr GetWindow(bool forceRefresh = false)
    {
        lock (_sync)
        {
            if (!forceRefresh && _hwnd != IntPtr.Zero && Native.IsWindow(_hwnd))
                return _hwnd;

            if (!forceRefresh && (DateTime.UtcNow - _lastSearch).TotalMilliseconds < 800 && _hwnd != IntPtr.Zero)
                return _hwnd;

            _hwnd = FindMainWindow(out uint pid);
            _pid = pid;
            _lastSearch = DateTime.UtcNow;
            return _hwnd;
        }
    }

    public uint ProcessId
    {
        get
        {
            lock (_sync) return _pid;
        }
    }

    public bool IsRunning => GetWindow() != IntPtr.Zero;

    public bool IsForeground
    {
        get
        {
            IntPtr fg = Native.GetForegroundWindow();
            if (fg == IntPtr.Zero) return false;
            Native.GetWindowThreadProcessId(fg, out uint pid);
            return IsPotPlayerProcess(pid);
        }
    }

    /// <summary>当前是否有一部影片处于播放/暂停状态。</summary>
    public int GetPlayStatus()
    {
        IntPtr h = GetWindow();
        if (h == IntPtr.Zero) return -1;
        long v = Send(h, POT_GET_PLAY_STATUS, 0);
        return v < 0 ? -1 : (int)v;
    }

    public bool TryGetSpeed(out double speed)
    {
        speed = 1.0;
        IntPtr h = GetWindow();
        if (h == IntPtr.Zero) return false;

        long v = Send(h, POT_GET_SPEED, 0);
        if (v < 200 || v > 12000) return false;

        speed = v / 1000.0;
        _exactSpeedSupported = true;
        return true;
    }

    /// <summary>是否支持精确倍速控制（2023-08-30 之后的版本）。</summary>
    public bool ExactSpeedSupported
    {
        get
        {
            if (_exactSpeedSupported == true) return true;
            return TryGetSpeed(out _);
        }
    }

    public void SetSpeedExact(double speed)
    {
        IntPtr h = GetWindow();
        if (h == IntPtr.Zero) return;
        int value = (int)Math.Round(Math.Clamp(speed, 0.2, 12.0) * 1000.0);
        Send(h, POT_SET_SPEED, value);
    }

    public void SetPaused(bool paused)
    {
        IntPtr h = GetWindow();
        if (h == IntPtr.Zero) return;
        Send(h, POT_SET_PLAY_STATUS, paused ? 1 : 2);
    }

    public void SetPlaying()
    {
        IntPtr h = GetWindow();
        if (h == IntPtr.Zero) return;
        Send(h, POT_SET_PLAY_STATUS, 2);
    }

    /// <summary>发送 WM_COMMAND 命令（异步，避免卡住界面线程）。</summary>
    public void Command(int commandId)
    {
        IntPtr h = GetWindow();
        if (h == IntPtr.Zero) return;
        Native.PostMessage(h, Native.WM_COMMAND, (IntPtr)commandId, IntPtr.Zero);
    }

    /// <summary>同步发送 WM_COMMAND（用于需要限速的动作，例如逐帧倒放）。</summary>
    public void CommandSync(int commandId)
    {
        IntPtr h = GetWindow();
        if (h == IntPtr.Zero) return;
        Native.SendMessage(h, Native.WM_COMMAND, (IntPtr)commandId, IntPtr.Zero);
    }

    /// <summary>通过步进方式（±0.1）把速度设置到目标值；先回到 1×。</summary>
    public void SetSpeedBySteps(double target, double step)
    {
        if (step <= 0.01) step = 0.1;
        Command(CMD_SPEED_RESET);
        int count = (int)Math.Round(Math.Abs(target - 1.0) / step);
        int cmd = target >= 1.0 ? CMD_SPEED_FASTER : CMD_SPEED_SLOWER;
        for (int i = 0; i < count; i++) Command(cmd);
    }

    /// <summary>在当前速度基础上步进（正数加速，负数减速）。</summary>
    public void StepSpeed(int steps, double step)
    {
        int cmd = steps >= 0 ? CMD_SPEED_FASTER : CMD_SPEED_SLOWER;
        for (int i = 0; i < Math.Abs(steps); i++) Command(cmd);
    }

    public void ShowPlayerOsd(string text)
    {
        IntPtr h = GetWindow();
        if (h == IntPtr.Zero) return;
        Native.SendCopyData(h, POT_SET_SHOW_MESSAGE, text);
    }

    public long Send(IntPtr hWnd, int wParam, long lParam = 0)
    {
        return Native.SendMessage(hWnd, Native.WM_USER, (IntPtr)wParam, (IntPtr)lParam).ToInt64();
    }

    private static bool IsPotPlayerProcess(uint pid)
    {
        if (pid == 0) return false;
        try
        {
            using var p = Process.GetProcessById((int)pid);
            return ProcessNames.Contains(p.ProcessName);
        }
        catch
        {
            return false;
        }
    }

    private static IntPtr FindMainWindow(out uint pid)
    {
        IntPtr best = IntPtr.Zero;
        uint bestPid = 0;
        int bestArea = -1;

        Native.EnumWindows((h, _) =>
        {
            if (!Native.IsWindowVisible(h)) return true;

            var cls = new StringBuilder(256);
            Native.GetClassName(h, cls, 256);
            if (!cls.ToString().StartsWith("PotPlayer", StringComparison.OrdinalIgnoreCase)) return true;

            Native.GetWindowThreadProcessId(h, out uint p);
            if (!IsPotPlayerProcess(p)) return true;

            Native.GetWindowRect(h, out var rect);
            int area = rect.Width * rect.Height;
            if (area > bestArea)
            {
                bestArea = area;
                best = h;
                bestPid = p;
            }
            return true;
        }, IntPtr.Zero);

        pid = bestPid;
        return best;
    }

    /// <summary>在常见位置查找 PotPlayer 可执行文件。</summary>
    public static string? FindPotPlayerPath()
    {
        // 1. 正在运行的进程
        foreach (string name in ProcessNames)
        {
            try
            {
                foreach (var p in Process.GetProcessesByName(name))
                {
                    try
                    {
                        string? path = p.MainModule?.FileName;
                        if (!string.IsNullOrEmpty(path) && File.Exists(path)) return path;
                    }
                    catch { }
                    finally { p.Dispose(); }
                }
            }
            catch { }
        }

        // 2. 本机已知位置
        string[] candidates =
        {
            @"D:\驱动&工具\工具\PotPlayer64\PotPlayerMini64.exe",
            @"C:\Program Files\DAUM\PotPlayer\PotPlayerMini64.exe",
            @"C:\Program Files (x86)\DAUM\PotPlayer\PotPlayerMini.exe",
            @"C:\Program Files\PotPlayer\PotPlayerMini64.exe"
        };
        foreach (string c in candidates)
            if (File.Exists(c)) return c;

        // 3. 注册表（卸载信息 / ProgId）
        try
        {
            using var key = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey("PotPlayerMini64.MP4\\shell\\open\\command");
            if (key?.GetValue(null) is string cmd)
            {
                string? exe = ExtractExePath(cmd);
                if (exe != null && File.Exists(exe)) return exe;
            }
        }
        catch { }

        return null;
    }

    public static string? ExtractExePath(string command)
    {
        command = command.Trim();
        if (command.StartsWith('"'))
        {
            int end = command.IndexOf('"', 1);
            return end > 1 ? command.Substring(1, end - 1) : null;
        }
        int idx = command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return idx > 0 ? command.Substring(0, idx + 4).Trim() : null;
    }
}
