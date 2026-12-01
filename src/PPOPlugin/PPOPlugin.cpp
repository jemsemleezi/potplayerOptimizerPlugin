// PotPlayer Optimizer 插件（进程内原生 DLL）
//
// 由 AngelScript 宿主脚本通过 HostLoadLibrary("PPOPlugin.dll") 加载并调用：
//   int PPO_Install();
//   int PPO_Uninstall();
//
// 运行方式：在 PotPlayer 进程内创建专用线程，安装 WH_KEYBOARD_LL 键盘钩子，
// 长按绑定的按键时执行动作（倍速 / 逐帧倒放 / 连续快退），松开后还原。
// 配置读取自 %APPDATA%\PotPlayerOptimizer\plugin.ini。

#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <stdio.h>
#include <stdlib.h>
#include <stdarg.h>
#include <math.h>
#include <string>

#pragma comment(lib, "user32.lib")
#pragma comment(lib, "gdi32.lib")

// ---------------------------------------------------------------------------
//  PotPlayer 控制常量
// ---------------------------------------------------------------------------
static const UINT WM_POT_CMD          = WM_COMMAND;
static const int  CMD_JUMP_BACK       = 10059;
static const int  CMD_PREV_FRAME      = 10242;
static const int  CMD_SPEED_RESET     = 10246;
static const int  CMD_SPEED_SLOWER    = 10247;
static const int  CMD_SPEED_FASTER    = 10248;
static const int  POT_GET_PLAY_STATUS = 0x5006;
static const int  POT_SET_PLAY_STATUS = 0x5007;
static const int  POT_GET_SPEED       = 0x5015;
static const int  POT_SET_SPEED       = 0x5016;

// ---------------------------------------------------------------------------
//  基本全局
// ---------------------------------------------------------------------------
static HMODULE   g_hinst        = NULL;
static HANDLE    g_thread       = NULL;
static DWORD     g_threadId     = 0;
static HHOOK     g_hook         = NULL;
static HWND      g_potWnd       = NULL;
static DWORD     g_potSearchTick = 0;

static bool      g_installed    = false;

// 注入按键保护
static DWORD     g_ignoreInjectedUntil = 0;

// ---------------------------------------------------------------------------
//  日志
// ---------------------------------------------------------------------------
static void GetDataDir(wchar_t* out, size_t cch, const wchar_t* file)
{
    wchar_t appdata[MAX_PATH] = L"";
    if (GetEnvironmentVariableW(L"APPDATA", appdata, MAX_PATH) == 0)
        lstrcpynW(appdata, L".", MAX_PATH);
    _snwprintf_s(out, cch, _TRUNCATE, L"%s\\PotPlayerOptimizer\\%s", appdata, file);
}

static void EnsureDataDir()
{
    wchar_t appdata[MAX_PATH] = L"";
    if (GetEnvironmentVariableW(L"APPDATA", appdata, MAX_PATH) == 0) return;
    wchar_t dir[MAX_PATH];
    _snwprintf_s(dir, MAX_PATH, _TRUNCATE, L"%s\\PotPlayerOptimizer", appdata);
    CreateDirectoryW(dir, NULL);
}

static void LogW(const wchar_t* fmt, ...)
{
    wchar_t path[MAX_PATH];
    GetDataDir(path, MAX_PATH, L"plugin.log");

    wchar_t msg[2048];
    va_list ap;
    va_start(ap, fmt);
    _vsnwprintf_s(msg, _countof(msg), _TRUNCATE, fmt, ap);
    va_end(ap);

    SYSTEMTIME st;
    GetLocalTime(&st);
    wchar_t line[2300];
    int len = _snwprintf_s(line, _countof(line), _TRUNCATE,
        L"%04d-%02d-%02d %02d:%02d:%02d.%03d [pid=%lu tid=%lu] %s\r\n",
        st.wYear, st.wMonth, st.wDay, st.wHour, st.wMinute, st.wSecond, st.wMilliseconds,
        GetCurrentProcessId(), GetCurrentThreadId(), msg);

    int bytes = WideCharToMultiByte(CP_UTF8, 0, line, len, NULL, 0, NULL, NULL);
    if (bytes <= 0) return;
    std::string utf8;
    utf8.resize((size_t)bytes);
    WideCharToMultiByte(CP_UTF8, 0, line, len, &utf8[0], bytes, NULL, NULL);

    HANDLE h = CreateFileW(path, FILE_APPEND_DATA, FILE_SHARE_READ | FILE_SHARE_WRITE,
                           NULL, OPEN_ALWAYS, FILE_ATTRIBUTE_NORMAL, NULL);
    if (h == INVALID_HANDLE_VALUE) return;
    DWORD written;
    WriteFile(h, utf8.data(), (DWORD)utf8.size(), &written, NULL);
    CloseHandle(h);
}

// ---------------------------------------------------------------------------
//  配置
// ---------------------------------------------------------------------------
enum HoldActionKind { ACT_SPEED = 0, ACT_REWIND = 1, ACT_REVERSE = 2 };
enum SpeedMode      { SMODE_AUTO = 0, SMODE_EXACT = 1, SMODE_ABSOLUTE = 2, SMODE_DELTA = 3 };

struct KeyBinding
{
    int    vk    = 0;
    UINT   mods  = 0;
    int    action = ACT_SPEED;
    double speed = 3.0;
    int    fps   = 24;
};

struct Config
{
    bool       enabled = true;
    int        holdDelayMs = 280;
    bool       showOverlay = true;
    bool       processInjected = false;
    int        speedMode = SMODE_AUTO;
    double     speedStep = 0.1;
    int        rewindIntervalMs = 120;
    int        bindingCount = 2;
    KeyBinding bindings[16];
};

static Config     g_cfg;
static FILETIME   g_cfgWriteTime = {};
static DWORD      g_cfgCheckTick = 0;

static void GetConfigPath(wchar_t* out, size_t cch)
{
    GetDataDir(out, cch, L"plugin.ini");
}

static void WriteDefaultConfig(const wchar_t* path)
{
    WritePrivateProfileStringW(L"general", L"enabled", L"1", path);
    WritePrivateProfileStringW(L"general", L"hold_delay_ms", L"280", path);
    WritePrivateProfileStringW(L"general", L"show_overlay", L"1", path);
    WritePrivateProfileStringW(L"general", L"process_injected_keys", L"0", path);
    WritePrivateProfileStringW(L"general", L"speed_mode", L"auto", path);
    WritePrivateProfileStringW(L"general", L"speed_step", L"0.1", path);
    WritePrivateProfileStringW(L"general", L"rewind_interval_ms", L"120", path);
    WritePrivateProfileStringW(L"general", L"binding_count", L"2", path);

    WritePrivateProfileStringW(L"binding1", L"vk", L"37", path);       // ←
    WritePrivateProfileStringW(L"binding1", L"mods", L"0", path);
    WritePrivateProfileStringW(L"binding1", L"action", L"reverse", path);
    WritePrivateProfileStringW(L"binding1", L"fps", L"24", path);
    WritePrivateProfileStringW(L"binding1", L"speed", L"3.0", path);

    WritePrivateProfileStringW(L"binding2", L"vk", L"39", path);       // →
    WritePrivateProfileStringW(L"binding2", L"mods", L"0", path);
    WritePrivateProfileStringW(L"binding2", L"action", L"speed", path);
    WritePrivateProfileStringW(L"binding2", L"fps", L"24", path);
    WritePrivateProfileStringW(L"binding2", L"speed", L"3.0", path);
}

static int ParseAction(const wchar_t* text)
{
    if (lstrcmpiW(text, L"rewind") == 0)  return ACT_REWIND;
    if (lstrcmpiW(text, L"reverse") == 0) return ACT_REVERSE;
    return ACT_SPEED;
}

static int ParseSpeedMode(const wchar_t* text)
{
    if (lstrcmpiW(text, L"exact") == 0)    return SMODE_EXACT;
    if (lstrcmpiW(text, L"absolute") == 0) return SMODE_ABSOLUTE;
    if (lstrcmpiW(text, L"delta") == 0)    return SMODE_DELTA;
    return SMODE_AUTO;
}

static void LoadConfig()
{
    EnsureDataDir();

    wchar_t path[MAX_PATH];
    GetConfigPath(path, MAX_PATH);
    if (GetFileAttributesW(path) == INVALID_FILE_ATTRIBUTES)
    {
        WriteDefaultConfig(path);
        LogW(L"已创建默认配置 %s", path);
    }

    Config cfg;
    cfg.enabled            = GetPrivateProfileIntW(L"general", L"enabled", 1, path) != 0;
    cfg.holdDelayMs        = GetPrivateProfileIntW(L"general", L"hold_delay_ms", 280, path);
    cfg.showOverlay        = GetPrivateProfileIntW(L"general", L"show_overlay", 1, path) != 0;
    cfg.processInjected    = GetPrivateProfileIntW(L"general", L"process_injected_keys", 0, path) != 0;
    cfg.rewindIntervalMs   = GetPrivateProfileIntW(L"general", L"rewind_interval_ms", 120, path);

    wchar_t buf[64] = L"";
    GetPrivateProfileStringW(L"general", L"speed_mode", L"auto", buf, _countof(buf), path);
    cfg.speedMode = ParseSpeedMode(buf);

    GetPrivateProfileStringW(L"general", L"speed_step", L"0.1", buf, _countof(buf), path);
    cfg.speedStep = _wtof(buf);
    if (cfg.speedStep < 0.01) cfg.speedStep = 0.1;

    if (cfg.holdDelayMs < 80)  cfg.holdDelayMs = 80;
    if (cfg.holdDelayMs > 2000) cfg.holdDelayMs = 2000;
    if (cfg.rewindIntervalMs < 30) cfg.rewindIntervalMs = 30;
    if (cfg.rewindIntervalMs > 1000) cfg.rewindIntervalMs = 1000;

    cfg.bindingCount = GetPrivateProfileIntW(L"general", L"binding_count", 2, path);
    if (cfg.bindingCount < 0) cfg.bindingCount = 0;
    if (cfg.bindingCount > 16) cfg.bindingCount = 16;

    for (int i = 0; i < cfg.bindingCount; i++)
    {
        wchar_t section[32];
        _snwprintf_s(section, _countof(section), _TRUNCATE, L"binding%d", i + 1);

        KeyBinding b;
        b.vk   = GetPrivateProfileIntW(section, L"vk", 0, path);
        b.mods = (UINT)GetPrivateProfileIntW(section, L"mods", 0, path);
        b.fps  = GetPrivateProfileIntW(section, L"fps", 24, path);

        GetPrivateProfileStringW(section, L"action", L"speed", buf, _countof(buf), path);
        b.action = ParseAction(buf);

        GetPrivateProfileStringW(section, L"speed", L"3.0", buf, _countof(buf), path);
        b.speed = _wtof(buf);

        if (b.fps < 1)  b.fps = 1;
        if (b.fps > 60) b.fps = 60;
        if (b.speed < 0.2) b.speed = 3.0;
        if (b.speed > 12.0) b.speed = 12.0;

        cfg.bindings[i] = b;
    }

    g_cfg = cfg;

    WIN32_FILE_ATTRIBUTE_DATA fad;
    if (GetFileAttributesExW(path, GetFileExInfoStandard, &fad))
        g_cfgWriteTime = fad.ftLastWriteTime;

    LogW(L"配置已加载：启用=%d 长按=%dms 绑定数=%d 倍速步长=%.2f 提示=%d",
         cfg.enabled, cfg.holdDelayMs, cfg.bindingCount, cfg.speedStep, cfg.showOverlay);
}

static void MaybeReloadConfig()
{
    DWORD now = GetTickCount();
    if ((int)(now - g_cfgCheckTick) < 0) return;
    g_cfgCheckTick = now + 2000;

    wchar_t path[MAX_PATH];
    GetConfigPath(path, MAX_PATH);
    WIN32_FILE_ATTRIBUTE_DATA fad;
    if (!GetFileAttributesExW(path, GetFileExInfoStandard, &fad)) return;

    if (CompareFileTime(&fad.ftLastWriteTime, &g_cfgWriteTime) == 0) return;

    LogW(L"检测到配置变化，重新加载");
    LoadConfig();
}

// ---------------------------------------------------------------------------
//  PotPlayer 窗口 / 命令
// ---------------------------------------------------------------------------
struct FindCtx { DWORD pid; HWND best; int area; };

static BOOL CALLBACK FindWndProc(HWND h, LPARAM lp)
{
    FindCtx* ctx = (FindCtx*)lp;
    DWORD pid = 0;
    GetWindowThreadProcessId(h, &pid);
    if (pid != ctx->pid) return TRUE;
    if (!IsWindowVisible(h)) return TRUE;

    wchar_t cls[128];
    if (GetClassNameW(h, cls, 128) < 9) return TRUE;
    if (wcsncmp(cls, L"PotPlayer", 9) != 0) return TRUE;

    RECT rc;
    if (!GetWindowRect(h, &rc)) return TRUE;
    int area = (rc.right - rc.left) * (rc.bottom - rc.top);
    if (area > ctx->area) { ctx->area = area; ctx->best = h; }
    return TRUE;
}

static HWND GetPotWindow()
{
    DWORD now = GetTickCount();
    if (g_potWnd && IsWindow(g_potWnd)) return g_potWnd;
    if ((int)(now - g_potSearchTick) < 0) return g_potWnd;
    g_potSearchTick = now + 1000;

    FindCtx ctx = { GetCurrentProcessId(), NULL, -1 };
    EnumWindows(FindWndProc, (LPARAM)&ctx);
    g_potWnd = ctx.best;
    return g_potWnd;
}

static bool IsPotForeground()
{
    HWND fg = GetForegroundWindow();
    if (!fg) return false;
    DWORD pid = 0;
    GetWindowThreadProcessId(fg, &pid);
    return pid == GetCurrentProcessId();
}

static void PostCmd(int id)
{
    HWND h = GetPotWindow();
    if (h) PostMessageW(h, WM_POT_CMD, (WPARAM)id, 0);
}

static void SendCmd(int id)
{
    HWND h = GetPotWindow();
    if (h) SendMessageW(h, WM_POT_CMD, (WPARAM)id, 0);
}

static LONG QueryPot(int code, LONG value)
{
    HWND h = GetPotWindow();
    if (!h) return 0;
    return (LONG)SendMessageW(h, WM_USER, (WPARAM)code, (LPARAM)value);
}

static int GetPlayStatus()
{
    LONG v = QueryPot(POT_GET_PLAY_STATUS, 0);
    if (v < 0 || v > 2) return -1;
    return (int)v;
}

static bool TryGetSpeed(double* speed)
{
    LONG v = QueryPot(POT_GET_SPEED, 0);
    if (v < 200 || v > 12000) return false;
    *speed = v / 1000.0;
    return true;
}

static void SetPlayStatus(int status)
{
    HWND h = GetPotWindow();
    if (h) SendMessageW(h, WM_USER, (WPARAM)POT_SET_PLAY_STATUS, (LPARAM)status);
}

static void SetSpeedExact(double speed)
{
    HWND h = GetPotWindow();
    if (!h) return;
    int value = (int)lround(speed * 1000.0);
    if (value < 200) value = 200;
    if (value > 12000) value = 12000;
    SendMessageW(h, WM_USER, (WPARAM)POT_SET_SPEED, (LPARAM)value);
}

// ---------------------------------------------------------------------------
//  屏幕提示（分层窗口 + GDI）
// ---------------------------------------------------------------------------
static HWND   g_osdWnd = NULL;
static HFONT  g_osdFont = NULL;
static DWORD  g_osdHideAt = 0;
static bool   g_osdVisible = false;
static bool   g_osdSticky = false;

static bool InsideRoundedRect(int x, int y, int w, int h, int r)
{
    if (x < 0 || y < 0 || x >= w || y >= h) return false;
    if (x >= r && x < w - r) return true;
    if (y >= r && y < h - r) return true;
    int cx = (x < r) ? r : w - r - 1;
    int cy = (y < r) ? r : h - r - 1;
    int dx = x - cx, dy = y - cy;
    return dx * dx + dy * dy <= r * r;
}

static void EnsureOsdWindow()
{
    if (g_osdWnd && IsWindow(g_osdWnd)) return;

    static bool classRegistered = false;
    const wchar_t* clsName = L"PPOPluginOsdWnd";
    if (!classRegistered)
    {
        WNDCLASSEXW wc = { sizeof(wc) };
        wc.style = 0;
        wc.lpfnWndProc = DefWindowProcW;
        wc.hInstance = g_hinst;
        wc.hCursor = NULL;
        wc.lpszClassName = clsName;
        if (!RegisterClassExW(&wc)) return;
        classRegistered = true;
    }

    g_osdWnd = CreateWindowExW(
        WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE |
        WS_EX_TOOLWINDOW | WS_EX_TOPMOST,
        clsName, L"", WS_POPUP,
        0, 0, 10, 10, NULL, NULL, g_hinst, NULL);

    if (!g_osdFont)
    {
        g_osdFont = CreateFontW(-30, 0, 0, 0, FW_BOLD, FALSE, FALSE, FALSE,
            DEFAULT_CHARSET, OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS,
            ANTIALIASED_QUALITY, DEFAULT_PITCH | FF_DONTCARE,
            L"Microsoft YaHei UI");
    }
}

static void HideOsd()
{
    g_osdSticky = false;
    g_osdVisible = false;
    if (g_osdWnd && IsWindow(g_osdWnd)) ShowWindow(g_osdWnd, SW_HIDE);
}

static void ShowOsdText(const wchar_t* text, COLORREF accent, bool sticky)
{
    if (!g_cfg.showOverlay) return;

    EnsureOsdWindow();
    if (!g_osdWnd) return;

    HDC screenDc = GetDC(NULL);
    if (!screenDc) return;

    HDC memDc = CreateCompatibleDC(screenDc);
    HFONT oldFont = (HFONT)SelectObject(memDc, g_osdFont);

    SIZE textSize = {};
    GetTextExtentPoint32W(memDc, text, (int)wcslen(text), &textSize);

    int w = textSize.cx + 56;
    if (w < 150) w = 150;
    int h = textSize.cy + 26;
    if (h < 56) h = 56;
    const int radius = 14;

    BITMAPINFO bmi = {};
    bmi.bmiHeader.biSize = sizeof(BITMAPINFOHEADER);
    bmi.bmiHeader.biWidth = w;
    bmi.bmiHeader.biHeight = -h;   // 自上而下
    bmi.bmiHeader.biPlanes = 1;
    bmi.bmiHeader.biBitCount = 32;
    bmi.bmiHeader.biCompression = BI_RGB;

    void* bits = NULL;
    HBITMAP dib = CreateDIBSection(screenDc, &bmi, DIB_RGB_COLORS, &bits, NULL, 0);
    if (!dib || !bits) { DeleteDC(memDc); ReleaseDC(NULL, screenDc); return; }

    HGDIOBJ oldBmp = SelectObject(memDc, dib);

    // 背景
    RECT rc = { 0, 0, w, h };
    HBRUSH bg = CreateSolidBrush(RGB(24, 26, 32));
    FillRect(memDc, &rc, bg);
    DeleteObject(bg);

    // 左侧强调条
    RECT bar = { 0, 0, 4, h };
    HBRUSH accentBrush = CreateSolidBrush(accent);
    FillRect(memDc, &bar, accentBrush);
    DeleteObject(accentBrush);

    // 文字
    SetBkMode(memDc, TRANSPARENT);
    SetTextColor(memDc, accent);
    RECT trc = { 8, 0, w - 8, h };
    DrawTextW(memDc, text, -1, &trc, DT_CENTER | DT_VCENTER | DT_SINGLELINE | DT_NOPREFIX);

    // 圆角外像素透明
    unsigned char* px = (unsigned char*)bits;
    for (int y = 0; y < h; y++)
    {
        for (int x = 0; x < w; x++)
        {
            px[(y * w + x) * 4 + 3] = InsideRoundedRect(x, y, w, h, radius) ? 0xFF : 0x00;
        }
    }

    SelectObject(memDc, oldFont);

    // 定位：PotPlayer 窗口顶部居中
    POINT dst = { 0, 0 };
    HWND pot = GetPotWindow();
    RECT prc = {};
    if (pot && GetWindowRect(pot, &prc) && (prc.right - prc.left) > 100)
    {
        int pw = prc.right - prc.left;
        int ph = prc.bottom - prc.top;
        dst.x = prc.left + (pw - w) / 2;
        dst.y = prc.top + (ph / 12 > 24 ? ph / 12 : 24);
    }
    else
    {
        dst.x = (GetSystemMetrics(SM_CXSCREEN) - w) / 2;
        dst.y = 80;
    }

    HDC winDc = GetDC(g_osdWnd);
    SIZE size = { w, h };
    POINT src = { 0, 0 };
    BLENDFUNCTION blend = { AC_SRC_OVER, 0, 255, AC_SRC_ALPHA };
    BOOL ok = UpdateLayeredWindow(g_osdWnd, winDc, &dst, &size, memDc, &src, 0, &blend, ULW_ALPHA);

    ShowWindow(g_osdWnd, SW_SHOWNOACTIVATE);
    ReleaseDC(g_osdWnd, winDc);

    SelectObject(memDc, oldBmp);
    DeleteObject(dib);
    DeleteDC(memDc);
    ReleaseDC(NULL, screenDc);

    if (!ok)
        LogW(L"屏幕提示绘制失败：UpdateLayeredWindow 错误码 %lu（尺寸 %dx%d）", GetLastError(), w, h);

    g_osdVisible = true;
    g_osdSticky = sticky;
    if (!sticky) g_osdHideAt = GetTickCount() + 1100;
}

static void PumpOsd()
{
    if (!g_osdVisible) return;
    if (g_osdSticky) return;
    if ((int)(GetTickCount() - g_osdHideAt) >= 0) HideOsd();
}

// ---------------------------------------------------------------------------
//  动作
// ---------------------------------------------------------------------------
struct SpeedActionData
{
    int mode = SMODE_DELTA;
    int steps = 0;
    double savedSpeed = 1.0;
    bool savedSpeedKnown = false;
};

struct LoopActionData
{
    HANDLE stopEvent = NULL;
    HANDLE thread = NULL;
    bool   reverse = false;
    int    fps = 24;
    int    intervalCap = 120;
    bool   wasPlaying = false;
};

struct PressState
{
    bool      active = false;
    KeyBinding binding;
    DWORD     downTick = 0;
    USHORT    scanCode = 0;
    bool      extended = false;
    bool      triggered = false;
    int       kind = ACT_SPEED;
    SpeedActionData speed;
    LoopActionData* loop = NULL;
};

static PressState g_pressed[16];

static PressState* FindPress(int vk)
{
    for (int i = 0; i < 16; i++)
        if (g_pressed[i].active && g_pressed[i].binding.vk == vk)
            return &g_pressed[i];
    return NULL;
}

static void ReinjectShortPress(PressState* st)
{
    g_ignoreInjectedUntil = GetTickCount() + 200;

    INPUT in[2] = {};
    in[0].type = INPUT_KEYBOARD;
    in[1].type = INPUT_KEYBOARD;

    if (st->scanCode != 0)
    {
        DWORD flags = KEYEVENTF_SCANCODE | (st->extended ? KEYEVENTF_EXTENDEDKEY : 0);
        in[0].ki.wScan = st->scanCode;
        in[0].ki.dwFlags = flags;
        in[1].ki.wScan = st->scanCode;
        in[1].ki.dwFlags = flags | KEYEVENTF_KEYUP;
    }
    else
    {
        in[0].ki.wVk = (WORD)st->binding.vk;
        in[0].ki.dwFlags = 0;
        in[1].ki.wVk = (WORD)st->binding.vk;
        in[1].ki.dwFlags = KEYEVENTF_KEYUP;
    }

    SendInput(2, in, sizeof(INPUT));
}

// 可被“松开按键”打断的等待。返回 true 表示已经收到停止信号。
static bool WaitOrStop(LoopActionData* d, int ms)
{
    if (ms <= 0) return WaitForSingleObject(d->stopEvent, 0) != WAIT_TIMEOUT;
    return WaitForSingleObject(d->stopEvent, (DWORD)ms) != WAIT_TIMEOUT;
}

static DWORD WINAPI LoopThreadProc(LPVOID param)
{
    LoopActionData* d = (LoopActionData*)param;

    if (d->reverse)
    {
        // 先暂停，并等到播放状态真的变成“暂停”之后再逐帧后退。
        // 否则开始的几步会被仍在进行的播放抵消，出现“先前进几帧再倒退”。
        if (d->wasPlaying)
        {
            SetPlayStatus(1);
            int polls = 0;
            for (int i = 0; i < 40; i++)
            {
                polls = i + 1;
                if (GetPlayStatus() == 1) break;
                if (WaitOrStop(d, 10)) return 0;
            }
            LogW(L"倒放：暂停确认（查询 %d 次）", polls);
            if (WaitOrStop(d, 40)) return 0;   // 让解码器稳定在当前帧
        }

        int frameMs = 1000 / (d->fps > 0 ? d->fps : 24);
        if (frameMs < 16) frameMs = 16;

        // 按绝对时间补步，避免 SendMessage 的耗时让倒放速度越来越慢
        DWORD start = GetTickCount();
        int index = 0;
        for (;;)
        {
            SendCmd(CMD_PREV_FRAME);
            index++;
            int wait = (int)(start + (DWORD)index * (DWORD)frameMs - GetTickCount());
            if (WaitOrStop(d, wait)) break;
        }
        return 0;
    }

    DWORD start = GetTickCount();
    for (;;)
    {
        DWORD held = GetTickCount() - start;
        int interval = held < 1200 ? 150 : held < 2600 ? 80 : 40;
        if (interval > d->intervalCap) interval = d->intervalCap;
        if (interval < 30) interval = 30;

        SendCmd(CMD_JUMP_BACK);
        if (WaitOrStop(d, interval)) break;
    }
    return 0;
}

static void StartSpeedAction(PressState* st)
{
    const KeyBinding& b = st->binding;
    SpeedActionData& s = st->speed;
    double target = b.speed;
    if (target < 0.2) target = 0.2;
    if (target > 12.0) target = 12.0;

    double step = g_cfg.speedStep > 0.01 ? g_cfg.speedStep : 0.1;
    int mode = g_cfg.speedMode;
    double current = 1.0;

    if (mode == SMODE_AUTO)
        mode = TryGetSpeed(&current) ? SMODE_EXACT : SMODE_DELTA;

    s.mode = mode;
    s.steps = 0;
    s.savedSpeedKnown = false;

    if (mode == SMODE_EXACT && TryGetSpeed(&current))
    {
        s.savedSpeed = current;
        s.savedSpeedKnown = true;
        SetSpeedExact(target);
    }
    else if (mode == SMODE_EXACT || mode == SMODE_ABSOLUTE)
    {
        s.mode = SMODE_ABSOLUTE;
        PostCmd(CMD_SPEED_RESET);
        int count = (int)lround(fabs(target - 1.0) / step);
        int cmd = target >= 1.0 ? CMD_SPEED_FASTER : CMD_SPEED_SLOWER;
        for (int i = 0; i < count; i++) PostCmd(cmd);
    }
    else
    {
        s.mode = SMODE_DELTA;
        s.steps = (int)lround((target - 1.0) / step);
        int cmd = s.steps >= 0 ? CMD_SPEED_FASTER : CMD_SPEED_SLOWER;
        for (int i = 0; i < abs(s.steps); i++) PostCmd(cmd);
    }

    wchar_t text[64];
    _snwprintf_s(text, _countof(text), _TRUNCATE, L"▶▶  %.1f×", target);
    ShowOsdText(text, RGB(255, 196, 60), false);

    LogW(L"长按倍速 -> %.1fx（方式 %d，步数 %d）", target, s.mode, s.steps);
}

static void StopSpeedAction(PressState* st)
{
    const SpeedActionData& s = st->speed;
    double step = g_cfg.speedStep > 0.01 ? g_cfg.speedStep : 0.1;

    if (s.mode == SMODE_EXACT)
    {
        SetSpeedExact(s.savedSpeedKnown ? s.savedSpeed : 1.0);
    }
    else if (s.mode == SMODE_ABSOLUTE)
    {
        PostCmd(CMD_SPEED_RESET);
    }
    else
    {
        int cmd = s.steps >= 0 ? CMD_SPEED_SLOWER : CMD_SPEED_FASTER;
        for (int i = 0; i < abs(s.steps); i++) PostCmd(cmd);
    }
    (void)step;
    HideOsd();
}

static void StartLoopAction(PressState* st, bool reverse)
{
    HWND pot = GetPotWindow();
    if (!pot) return;

    LoopActionData* d = new LoopActionData();
    d->reverse = reverse;
    d->fps = st->binding.fps;
    d->intervalCap = g_cfg.rewindIntervalMs;
    d->stopEvent = CreateEventW(NULL, TRUE, FALSE, NULL);
    if (!d->stopEvent) { delete d; return; }

    if (reverse)
    {
        // 2 = 播放，1 = 暂停，0 = 停止，<0 = 查询失败。
        // 除了“已经暂停”，其它情况都按播放处理：倒放结束后恢复播放。
        int status = GetPlayStatus();
        d->wasPlaying = (status != 1);
        ShowOsdText(L"◀◀  倒放", RGB(120, 220, 160), true);
    }
    else
    {
        ShowOsdText(L"◀◀  快退", RGB(120, 200, 255), true);
    }

    d->thread = CreateThread(NULL, 0, LoopThreadProc, d, 0, NULL);
    if (!d->thread)
    {
        CloseHandle(d->stopEvent);
        if (reverse && d->wasPlaying) SetPlayStatus(2);
        delete d;
        if (reverse) HideOsd();
        return;
    }

    st->loop = d;
    LogW(reverse ? L"长按倒放（%d fps，原状态 %s）" : L"长按快退（间隔 %d ms）",
         reverse ? st->binding.fps : g_cfg.rewindIntervalMs,
         reverse ? (d->wasPlaying ? L"播放" : L"暂停") : L"-");
}

static void StopLoopAction(PressState* st)
{
    LoopActionData* d = st->loop;
    if (!d) return;

    SetEvent(d->stopEvent);
    WaitForSingleObject(d->thread, 1000);
    CloseHandle(d->thread);
    CloseHandle(d->stopEvent);

    if (d->reverse && d->wasPlaying) SetPlayStatus(2);   // 恢复播放

    delete d;
    st->loop = NULL;
    HideOsd();
}

static void StartAction(PressState* st)
{
    st->triggered = true;
    st->kind = st->binding.action;

    switch (st->kind)
    {
    case ACT_REVERSE: StartLoopAction(st, true);  break;
    case ACT_REWIND:  StartLoopAction(st, false); break;
    default:          StartSpeedAction(st);       break;
    }
}

static void StopAction(PressState* st)
{
    if (!st->triggered) return;
    if (st->kind == ACT_SPEED) StopSpeedAction(st);
    else                       StopLoopAction(st);
    st->triggered = false;
}

static void CancelAll()
{
    for (int i = 0; i < 16; i++)
    {
        PressState& st = g_pressed[i];
        if (!st.active) continue;
        StopAction(&st);
        if (st.loop) { delete st.loop; st.loop = NULL; }
        st = PressState();
    }
    HideOsd();
}

// ---------------------------------------------------------------------------
//  键盘钩子
// ---------------------------------------------------------------------------
static UINT ModifierState()
{
    UINT mods = 0;
    if (GetAsyncKeyState(VK_CONTROL) & 0x8000) mods |= 1;
    if (GetAsyncKeyState(VK_SHIFT)   & 0x8000) mods |= 2;
    if (GetAsyncKeyState(VK_MENU)    & 0x8000) mods |= 4;
    if (GetAsyncKeyState(VK_LWIN)    & 0x8000) mods |= 8;
    if (GetAsyncKeyState(VK_RWIN)    & 0x8000) mods |= 16;
    return mods;
}

static bool HandleDown(const KBDLLHOOKSTRUCT* k)
{
    int vk = (int)k->vkCode;

    PressState* existing = FindPress(vk);
    if (existing) return true;        // 已接管按键的自动重复，继续吞掉

    if (!IsPotForeground()) return false;

    UINT mods = ModifierState();
    const KeyBinding* match = NULL;
    for (int i = 0; i < g_cfg.bindingCount; i++)
    {
        if (g_cfg.bindings[i].vk == vk && g_cfg.bindings[i].mods == mods)
        {
            match = &g_cfg.bindings[i];
            break;
        }
    }
    if (!match) return false;

    for (int i = 0; i < 16; i++)
    {
        PressState& st = g_pressed[i];
        if (st.active) continue;
        st = PressState();
        st.active = true;
        st.binding = *match;
        st.downTick = GetTickCount();
        st.scanCode = (USHORT)k->scanCode;
        st.extended = (k->flags & LLKHF_EXTENDED) != 0;
        return true;
    }
    return false;
}

static bool HandleUp(const KBDLLHOOKSTRUCT* k)
{
    int vk = (int)k->vkCode;
    PressState* st = FindPress(vk);
    if (!st) return false;

    bool triggered = st->triggered;
    if (!triggered) ReinjectShortPress(st);
    else            StopAction(st);
    *st = PressState();
    return true;
}

static LRESULT CALLBACK LowLevelProc(int nCode, WPARAM wParam, LPARAM lParam)
{
    if (nCode == HC_ACTION && g_cfg.enabled)
    {
        const KBDLLHOOKSTRUCT* k = (const KBDLLHOOKSTRUCT*)lParam;
        bool injected = (k->flags & LLKHF_INJECTED) != 0;
        bool allowed = !injected || g_cfg.processInjected;
        if (injected && (int)(GetTickCount() - g_ignoreInjectedUntil) < 0)
            allowed = false;

        if (allowed)
        {
            if (wParam == WM_KEYDOWN || wParam == WM_SYSKEYDOWN)
            {
                if (HandleDown(k)) return 1;
            }
            else if (wParam == WM_KEYUP || wParam == WM_SYSKEYUP)
            {
                if (HandleUp(k)) return 1;
            }
        }
    }
    return CallNextHookEx(g_hook, nCode, wParam, lParam);
}

static void PumpStateMachine()
{
    if (!g_cfg.enabled)
    {
        static bool warned = false;
        if (!warned) { warned = true; CancelAll(); }
        return;
    }

    bool any = false;
    for (int i = 0; i < 16; i++) if (g_pressed[i].active) { any = true; break; }
    if (!any) return;

    if (!IsPotForeground())
    {
        CancelAll();
        return;
    }

    DWORD now = GetTickCount();
    for (int i = 0; i < 16; i++)
    {
        PressState& st = g_pressed[i];
        if (!st.active || st.triggered) continue;
        DWORD held = now - st.downTick;
        if (held >= (DWORD)g_cfg.holdDelayMs)
        {
            StartAction(&st);
        }
    }
}

// ---------------------------------------------------------------------------
//  线程
// ---------------------------------------------------------------------------
static DWORD WINAPI HookThreadProc(LPVOID)
{
    g_threadId = GetCurrentThreadId();

    g_hook = SetWindowsHookExW(WH_KEYBOARD_LL, LowLevelProc, g_hinst, 0);
    if (!g_hook)
    {
        LogW(L"键盘钩子安装失败，错误码 %lu", GetLastError());
    }
    else
    {
        LogW(L"键盘钩子已安装 hook=0x%p", g_hook);
    }

    SetTimer(NULL, 1, 15, NULL);

    MSG msg;
    while (GetMessageW(&msg, NULL, 0, 0))
    {
        if (msg.message == WM_TIMER && msg.hwnd == NULL)
        {
            PumpStateMachine();
            PumpOsd();
            MaybeReloadConfig();
            continue;
        }
        TranslateMessage(&msg);
        DispatchMessageW(&msg);
    }

    KillTimer(NULL, 1);
    if (g_hook) { UnhookWindowsHookEx(g_hook); g_hook = NULL; }
    LogW(L"钩子线程退出");
    return 0;
}

// ---------------------------------------------------------------------------
//  导出
// ---------------------------------------------------------------------------
extern "C" __declspec(dllexport) int __cdecl PPO_Install()
{
    if (g_installed)
    {
        LoadConfig();   // 重新打开文件时刷新配置
        return 1;
    }

    LoadConfig();

    g_thread = CreateThread(NULL, 0, HookThreadProc, NULL, 0, NULL);
    if (!g_thread)
    {
        LogW(L"创建钩子线程失败，错误码 %lu", GetLastError());
        return 0;
    }
    CloseHandle(g_thread);
    g_thread = (HANDLE)1;

    g_installed = true;
    LogW(L"插件已安装（PotPlayer 内置）");
    return 1;
}

extern "C" __declspec(dllexport) int __cdecl PPO_Uninstall()
{
    if (!g_installed) return 1;

    CancelAll();
    if (g_threadId)
        PostThreadMessageW(g_threadId, WM_QUIT, 0, 0);
    Sleep(200);

    g_installed = false;
    LogW(L"插件已卸载");
    return 1;
}

extern "C" __declspec(dllexport) int __cdecl PPO_GetVersion()
{
    return 10000;   // 1.0.0
}

BOOL APIENTRY DllMain(HMODULE hModule, DWORD reason, LPVOID)
{
    if (reason == DLL_PROCESS_ATTACH)
    {
        g_hinst = hModule;
        DisableThreadLibraryCalls(hModule);
    }
    return TRUE;
}
