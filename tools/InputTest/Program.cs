using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

string outDir = args.Length > 0 ? args[0] : Path.Combine(Path.GetTempPath(), "ppholdtest");
Directory.CreateDirectory(outDir);

IntPtr hwnd = FindPotPlayer();
if (hwnd == IntPtr.Zero) { Console.WriteLine("PotPlayer window not found"); return 2; }
Console.WriteLine($"PotPlayer hwnd=0x{hwnd.ToInt64():X} inputSize={Marshal.SizeOf<INPUT>()}");

ShowWindow(hwnd, 9);
SetForegroundWindow(hwnd);
Thread.Sleep(400);

// 单键模式：InputTest --press <vk> <holdMs> [screenshot]
if (args.Length >= 3 && args[0] == "--press")
{
    ushort vk = ushort.Parse(args[1]);
    int hold = int.Parse(args[2]);
    KeyDown(vk);
    Thread.Sleep(hold);
    if (args.Length >= 4) Shot(args[3]);
    KeyUp(vk);
    Thread.Sleep(150);
    if (args.Length >= 5) Shot(args[4]);
    Thread.Sleep(500);
    Console.WriteLine("done press");
    return 0;
}

Console.WriteLine("foreground = 0x" + GetForegroundWindow().ToInt64().ToString("X"));

// ---- 长按 → （倍速）----
KeyDown(0x27);
Thread.Sleep(600);
Shot(Path.Combine(outDir, "A_right_hold.png"));
Thread.Sleep(200);
KeyUp(0x27);
Thread.Sleep(700);
Shot(Path.Combine(outDir, "B_right_released.png"));

// ---- 长按 ← （倒放）----
Thread.Sleep(400);
KeyDown(0x25);
Thread.Sleep(700);
Shot(Path.Combine(outDir, "C_left_hold.png"));
Thread.Sleep(200);
KeyUp(0x25);
Thread.Sleep(700);
Shot(Path.Combine(outDir, "D_left_released.png"));

Console.WriteLine("done -> " + outDir);
return 0;

static IntPtr FindPotPlayer()
{
    IntPtr found = IntPtr.Zero;
    EnumWindows((h, _) =>
    {
        var cls = new StringBuilder(256);
        GetClassName(h, cls, 256);
        if (!cls.ToString().StartsWith("PotPlayer")) return true;
        GetWindowThreadProcessId(h, out uint pid);
        try
        {
            using var p = Process.GetProcessById((int)pid);
            if (p.ProcessName.StartsWith("PotPlayer")) { found = h; return false; }
        }
        catch { }
        return true;
    }, IntPtr.Zero);
    return found;
}

static void Shot(string path)
{
    var bounds = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
    using var bmp = new Bitmap(bounds.Width, bounds.Height);
    using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, bounds.Size);
    bmp.Save(path, ImageFormat.Png);
    Console.WriteLine("shot " + path);
}

static void KeyDown(ushort vk) => Send(vk, false);
static void KeyUp(ushort vk) => Send(vk, true);

static void Send(ushort vk, bool up)
{
    var input = new INPUT
    {
        type = 1,
        U = new InputUnion
        {
            ki = new KEYBDINPUT
            {
                wVk = vk,
                wScan = 0,
                dwFlags = up ? 0x0002u : 0u
            }
        }
    };
    uint sent = SendInput(1, new[] { input }, Marshal.SizeOf<INPUT>());
    if (sent == 0) Console.WriteLine("SendInput failed: " + Marshal.GetLastWin32Error());
}

[DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr p);
[DllImport("user32.dll")] static extern int GetClassName(IntPtr h, StringBuilder sb, int n);
[DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
[DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
[DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
[DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
[DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] inputs, int size);

delegate bool EnumProc(IntPtr h, IntPtr p);

[StructLayout(LayoutKind.Sequential)]
struct INPUT { public uint type; public InputUnion U; }

[StructLayout(LayoutKind.Explicit)]
struct InputUnion
{
    [FieldOffset(0)] public MOUSEINPUT mi;
    [FieldOffset(0)] public KEYBDINPUT ki;
    [FieldOffset(0)] public HARDWAREINPUT hi;
}

[StructLayout(LayoutKind.Sequential)]
struct MOUSEINPUT
{
    public int dx;
    public int dy;
    public uint mouseData;
    public uint dwFlags;
    public uint time;
    public IntPtr dwExtraInfo;
}

[StructLayout(LayoutKind.Sequential)]
struct HARDWAREINPUT
{
    public uint uMsg;
    public ushort wParamL;
    public ushort wParamH;
}

[StructLayout(LayoutKind.Sequential)]
struct KEYBDINPUT
{
    public ushort wVk;
    public ushort wScan;
    public uint dwFlags;
    public uint time;
    public IntPtr dwExtraInfo;
}
