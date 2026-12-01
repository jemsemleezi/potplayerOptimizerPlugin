/*
	PotPlayer Optimizer 插件入口（AngelScript）

	作用：把同目录下的 PPOPlugin.dll 加载进 PotPlayer 进程。
	真正的长按逻辑在 DLL 内（键盘钩子 + 播放控制 + 屏幕提示）。

	注意：HostLoadLibrary 只会按“文件名”在脚本所在目录查找，
	所以 PPOPlugin.dll 必须和本文件放在同一目录。
*/

void OnInitialize()
{
	uintptr dll = HostLoadLibrary("PPOPlugin.dll");
	if (dll == 0) return;

	uintptr install = HostGetProcAddress(dll, "PPO_Install");
	if (install != 0) HostCallProcInt(install, "");
}

void OnFinalize()
{
	uintptr dll = HostLoadLibrary("PPOPlugin.dll");
	if (dll == 0) return;

	uintptr uninstall = HostGetProcAddress(dll, "PPO_Uninstall");
	if (uninstall != 0) HostCallProcInt(uninstall, "");
}

// 这些回调让 PotPlayer 把本脚本当作播放插件并稳定初始化
void PlaybackOpen(const string &in url) { }
void PlaybackStart(const string &in url, int duration) { }
void PlaybackTime(const string &in url, int current, int total) { }
void PlaybackPause(const string &in url) { }
void PlaybackResume(const string &in url) { }
void PlaybackComplete(const string &in url) { }
void PlaybackClose(const string &in url) { }
