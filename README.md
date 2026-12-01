# PotPlayer 优化插件

> **日常使用请看 [用户使用说明 userguide.md](userguide.md)**（安装、每个按钮的含义、按键绑定、文件关联、常见问题）。

给 PotPlayer 增加两个操作，并修复 Windows 11 下“默认打开方式”设置无效的问题：

| 操作 | 默认行为 |
| --- | --- |
| 长按 `←` | 倒放（暂停后逐帧后退，松开恢复原来的播放/暂停状态） |
| 长按 `→` | 倍速到 3.0×（松开还原） |
| 短按 `←` / `→` | 保持 PotPlayer 原有功能（后退 / 前进 5 秒） |

长按逻辑是 **PotPlayer 进程内插件**，不是常驻后台程序：只在你打开 PotPlayer 时生效，关闭播放器后不残留任何进程。

---

## 工作原理

PotPlayer 自带 AngelScript 扩展接口。插件由两部分组成：

```
PotPlayer\Extension\Playback\Statistics\
├─ PlaybackStatistics - PotPlayer Optimizer.as   ← 脚本入口
└─ PPOPlugin.dll                                  ← 原生插件（键盘钩子 + 播放控制 + 屏幕提示）
```

脚本在 `OnInitialize()` 里用 `HostLoadLibrary` 把 `PPOPlugin.dll` 加载进 PotPlayer 进程，然后由 DLL：

- 在专用线程安装 `WH_KEYBOARD_LL` 键盘钩子；
- 只在 PotPlayer 是前台窗口时接管绑定按键；
- 长按超过阈值后执行动作，松开还原；
- 短按则把按键原样还回 PotPlayer。

> 注意：PotPlayer 的 `HostLoadLibrary` 只按 **文件名** 在脚本所在目录查找，绝对路径会被忽略，所以 DLL 必须和 `.as` 放在同一目录。

控制播放使用的是 PotPlayer 官方消息：
`WM_COMMAND` 的 `10246/10247/10248`（速度重置/减速/加速）、`10242`（上一帧）、`10059`（后退），以及 `WM_USER 0x5006/0x5007`（播放状态）。

---

## 系统要求

- Windows 10 / 11 x64
- PotPlayer 64 位版（带 `Extension\api.txt` 脚本接口）
- 配置器需要 .NET 8 桌面运行时（发布包为框架依赖单文件）

---

## 安装

1. 运行 `PotPlayerOptimizer.exe`。
2. 在“文件关联”页确认 PotPlayer 路径（一般会自动检测）。
3. 回到“长按插件”页，点击 **安装 / 更新插件**。
4. 如果 PotPlayer 正在运行，请重启它。

安装后随便打开一个视频，长按 `→` 应看到顶部提示 `▶▶ 3.0×` 且播放变快；长按 `←` 应看到 `◀◀ 倒放`。

配置器只是设置工具，安装完可以关闭；之后改设置再打开它保存即可，插件会在 2 秒内自动重载配置。

---

## 设置说明

| 选项 | 说明 |
| --- | --- |
| 长按判定 | 按住超过多少毫秒触发，默认 280ms |
| 显示屏幕提示 | 在 PotPlayer 窗口顶部显示当前动作 |
| 倍速方式 | 自动：能读速度就精确设置，否则增量步进（旧版 PotPlayer 用这个） |
| 调速步长 | 必须与 PotPlayer 设置里的“速度调整单位”一致，默认 0.1 |
| 按键绑定 | 可添加/编辑/删除；支持 Ctrl/Shift/Alt/Win 组合 |

配置文件：`%APPDATA%\PotPlayerOptimizer\plugin.ini`

```ini
[general]
enabled=1
hold_delay_ms=280
show_overlay=1
speed_mode=auto          ; auto / exact / absolute / delta
speed_step=0.1
rewind_interval_ms=120
binding_count=2

[binding1]
vk=37                    ; ←
mods=0                   ; 1=Ctrl 2=Shift 4=Alt 8=Win
action=reverse           ; speed / rewind / reverse
fps=24

[binding2]
vk=39                    ; →
mods=0
action=speed
speed=3.0
```

动作含义：

- `speed`：长按临时倍速，松开回到原来的速度；
- `reverse`：暂停 + 按 `fps` 逐帧后退，松开恢复播放状态；
- `rewind`：连续发送“后退”命令，按住越久越快。

---

## 文件关联（Windows 11 修复）

Windows 10/11 的 `UserChoice` 带哈希校验，系统“设置 → 默认应用”经常写入失败或被还原。本工具直接写入带合法 Hash 的 `UserChoice`，在 12 种常见视频/播放列表扩展上验证可用。

在“文件关联”页勾选需要的格式，点 **立即绑定** 即可。按你的选择，本工具 **不做后台守护**：如果之后被其它软件改掉，重新打开配置器再点一次“立即绑定”。

---

## 卸载

1. 打开配置器 → “长按插件”页 → **卸载插件**；
2. 或者手动删除：
   ```
   PotPlayer\Extension\Playback\Statistics\PPOPlugin.dll
   PotPlayer\Extension\Playback\Statistics\PlaybackStatistics - PotPlayer Optimizer.as
   ```
3. 可选：删除 `%APPDATA%\PotPlayerOptimizer\`（设置、日志、配置）。

---

## 从源码构建

需要：

- Visual Studio 2022 生成工具（“使用 C++ 的桌面开发”）
- .NET 8 SDK

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

输出：

- `src\PPOPlugin\PPOPlugin.dll`
- `dist\PotPlayerOptimizer.exe`（单文件，插件 DLL 已内嵌）

命令行安装/卸载（供脚本调用）：

```powershell
.\dist\PotPlayerOptimizer.exe --install "D:\...\PotPlayerMini64.exe"
.\dist\PotPlayerOptimizer.exe --uninstall "D:\...\PotPlayerMini64.exe"
```

---

## 排错

- **长按没反应**：确认 PotPlayer 是前台窗口；确认插件已安装（配置器状态显示“已安装”）；查看 `%APPDATA%\PotPlayerOptimizer\plugin.log`。
- **倍速数值不对**：把“调速步长”改成与 PotPlayer 设置里的速度调整单位一致。
- **安装失败 / 文件被占用**：先完全退出 PotPlayer 再安装。
- **和旧版外部长按程序同时运行**：会装两个键盘钩子，请只保留插件版。

---

## 目录结构

```
src/PPOPlugin/PPOPlugin.cpp        原生插件源码
install/PlaybackStatistics - *.as  AngelScript 入口（会被内嵌进配置器）
src/PotPlayerOptimizer/            配置器（WinForms）
tools/InputTest/                   按键注入测试工具
build.ps1                          一键构建
```
