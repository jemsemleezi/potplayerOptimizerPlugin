using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

namespace PotPlayerOptimizer.Core.FileAssoc;

public sealed record AssociationStatus(string Extension, string? CurrentProgId, string ExpectedProgId, bool IsOurs)
{
    public bool HasAssociation => !string.IsNullOrEmpty(CurrentProgId);
}

public sealed record ApplyResult(string Extension, bool Success, string Message);

/// <summary>
/// Windows 10/11 默认打开方式设置。
/// 关键点：只改 HKCU\Software\Classes 没用，必须写入带正确 Hash 的 UserChoice 才会被认为是“用户选择”。
/// </summary>
public sealed class FileAssociationService
{
    public static readonly string[] VideoExtensions =
    {
        ".mp4", ".mkv", ".avi", ".wmv", ".flv", ".mov", ".rmvb", ".rm", ".ts", ".m2ts",
        ".mts", ".webm", ".vob", ".mpg", ".mpeg", ".m4v", ".3gp", ".ogm", ".ogv", ".asf",
        ".divx", ".f4v", ".mp2v", ".mpe", ".mpv2", ".qt", ".trp", ".tp", ".dvr-ms"
    };

    public static readonly string[] AudioExtensions =
    {
        ".mp3", ".flac", ".wav", ".aac", ".m4a", ".ogg", ".wma", ".ape", ".opus",
        ".ac3", ".eac3", ".dts", ".mka", ".m4b", ".amr", ".aif", ".aiff", ".tta", ".wv"
    };

    public static readonly string[] PlaylistExtensions = { ".m3u", ".m3u8", ".pls", ".asx", ".wvx", ".xspf" };

    public static readonly string[] RecommendedVideoAndPlaylist =
        VideoExtensions.Concat(PlaylistExtensions).ToArray();

    public static readonly string[] AllExtensions =
        VideoExtensions.Concat(AudioExtensions).Concat(PlaylistExtensions).ToArray();

    private static readonly Dictionary<string, string> FriendlyNames = new(StringComparer.OrdinalIgnoreCase)
    {
        [".mp4"] = "MP4 视频文件", [".mkv"] = "Matroska 视频文件", [".avi"] = "AVI 视频文件",
        [".wmv"] = "Windows Media 视频文件", [".flv"] = "Flash 视频文件", [".mov"] = "QuickTime 视频文件",
        [".rmvb"] = "RealMedia 可变比特率视频", [".rm"] = "RealMedia 视频文件", [".ts"] = "MPEG-2 传输流",
        [".m2ts"] = "蓝光传输流", [".mts"] = "AVCHD 视频文件", [".webm"] = "WebM 视频文件",
        [".vob"] = "DVD 视频文件", [".mpg"] = "MPEG 视频文件", [".mpeg"] = "MPEG 视频文件",
        [".m4v"] = "iTunes 视频文件", [".3gp"] = "3GPP 视频文件", [".ogm"] = "Ogg 媒体文件",
        [".ogv"] = "Ogg 视频文件", [".asf"] = "高级系统格式文件", [".divx"] = "DivX 视频文件",
        [".f4v"] = "Flash MP4 视频文件",
        [".mp3"] = "MP3 音频文件", [".flac"] = "FLAC 无损音频", [".wav"] = "WAV 音频文件",
        [".aac"] = "AAC 音频文件", [".m4a"] = "MPEG-4 音频文件", [".ogg"] = "Ogg 音频文件",
        [".wma"] = "Windows Media 音频文件", [".ape"] = "Monkey's Audio 音频文件",
        [".opus"] = "Opus 音频文件", [".ac3"] = "AC-3 音频文件", [".dts"] = "DTS 音频文件",
        [".mka"] = "Matroska 音频文件", [".wv"] = "WavPack 音频文件",
        [".m3u"] = "M3U 播放列表", [".m3u8"] = "M3U8 播放列表", [".pls"] = "PLS 播放列表",
        [".asx"] = "ASX 播放列表", [".xspf"] = "XSPF 播放列表"
    };

    private static readonly Dictionary<string, string> ContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".mp4"] = "video/mp4", [".m4v"] = "video/mp4", [".mkv"] = "video/x-matroska",
        [".avi"] = "video/x-msvideo", [".wmv"] = "video/x-ms-wmv", [".flv"] = "video/x-flv",
        [".mov"] = "video/quicktime", [".webm"] = "video/webm", [".ts"] = "video/mp2t",
        [".m2ts"] = "video/mp2t", [".mpg"] = "video/mpeg", [".mpeg"] = "video/mpeg",
        [".3gp"] = "video/3gpp", [".ogv"] = "video/ogg",
        [".mp3"] = "audio/mpeg", [".flac"] = "audio/flac", [".wav"] = "audio/wav",
        [".aac"] = "audio/aac", [".m4a"] = "audio/mp4", [".ogg"] = "audio/ogg",
        [".wma"] = "audio/x-ms-wma", [".opus"] = "audio/opus", [".ac3"] = "audio/ac3",
        [".ape"] = "audio/x-ape"
    };

    private readonly string _exePath;
    private string? _sid;

    public FileAssociationService(string exePath)
    {
        _exePath = exePath;
    }

    public string ExePath => _exePath;

    private string Sid =>
        _sid ??= WindowsIdentity.GetCurrent().User?.Value.ToLowerInvariant() ?? "";

    private const string UserChoiceRoot =
        @"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts";

    public static bool IsVideo(string ext) => VideoExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase);
    public static bool IsAudio(string ext) => AudioExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase);
    public static bool IsPlaylist(string ext) => PlaylistExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase);

    public static string FriendlyName(string ext) =>
        FriendlyNames.TryGetValue(ext, out string? n) ? n : $"{ext.TrimStart('.').ToUpperInvariant()} 文件";

    /// <summary>优先复用 PotPlayer 自己在 HKLM 注册的 ProgId，否则在 HKCU 创建一个。</summary>
    public string ResolveProgId(string ext, bool createIfMissing = true)
    {
        string upper = ext.TrimStart('.').ToUpperInvariant();
        string[] candidates =
        {
            "PotPlayerMini64." + upper,
            "PotPlayerMini." + upper,
            "PotPlayer64." + upper,
            "PotPlayer." + upper
        };

        foreach (string candidate in candidates)
        {
            if (ProgIdPointsToExe(candidate)) return candidate;
        }

        string own = "PotPlayerOptimizer" + ext.ToLowerInvariant();
        if (createIfMissing) EnsureOwnProgId(own, ext);
        return own;
    }

    private bool ProgIdPointsToExe(string progId)
    {
        try
        {
            using var key = Registry.ClassesRoot.OpenSubKey(progId + @"\shell\open\command");
            if (key?.GetValue(null) is not string command) return false;
            string? exe = PotPlayerController.ExtractExePath(command);
            if (string.IsNullOrEmpty(exe)) return false;
            return PathsEqual(exe, _exePath);
        }
        catch
        {
            return false;
        }
    }

    private static bool PathsEqual(string a, string b)
    {
        try
        {
            return string.Equals(Path.GetFullPath(a).TrimEnd('\\'), Path.GetFullPath(b).TrimEnd('\\'),
                StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }
    }

    private void EnsureOwnProgId(string progId, string ext)
    {
        using (var root = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + progId, true))
        {
            string name = FriendlyName(ext);
            root.SetValue(null, name);
            root.SetValue("FriendlyTypeName", name);
            if (ContentTypes.TryGetValue(ext, out string? mime)) root.SetValue("Content Type", mime);

            string perceived = IsVideo(ext) ? "video" : IsAudio(ext) ? "audio" : "text";
            root.SetValue("PerceivedType", perceived);

            using (var icon = root.CreateSubKey("DefaultIcon", true))
                icon.SetValue(null, Quote(_exePath) + ",0");

            using (var open = root.CreateSubKey(@"shell\open\command", true))
                open.SetValue(null, Quote(_exePath) + " \"%1\"");

            using (var play = root.CreateSubKey(@"shell\play", true))
            {
                play.SetValue(null, "用 PotPlayer 播放(&P)");
                play.SetValue("LegacyDisable", "");
                using var cmd = play.CreateSubKey("command", true);
                cmd.SetValue(null, Quote(_exePath) + " \"%1\"");
            }

            using (var enqueue = root.CreateSubKey(@"shell\enqueue", true))
            {
                enqueue.SetValue(null, "添加到 PotPlayer 播放列表(&I)");
                enqueue.SetValue("LegacyDisable", "");
                using var cmd = enqueue.CreateSubKey("command", true);
                cmd.SetValue(null, Quote(_exePath) + " \"%1\" /ADD");
            }
        }

        // 出现在“打开方式”列表中
        using var extKey = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + ext + @"\OpenWithProgids", true);
        extKey.SetValue(progId, Array.Empty<byte>(), RegistryValueKind.None);
    }

    private static string Quote(string path) => "\"" + path + "\"";

    /// <summary>把一个扩展名锁定为我们的 ProgId。</summary>
    public ApplyResult Apply(string ext, bool silent = false)
    {
        ext = ext.ToLowerInvariant();
        if (!ext.StartsWith('.')) ext = "." + ext;

        try
        {
            string progId = ResolveProgId(ext);

            // 出现在“打开方式”列表
            using (var extKey = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + ext + @"\OpenWithProgids", true))
                extKey.SetValue(progId, Array.Empty<byte>(), RegistryValueKind.None);

            // 关联提示气泡计数（减少“如何打开”弹窗）
            WriteToast(progId, ext);

            // 写入 UserChoice（带正确 Hash）
            string? error = WriteUserChoice(ext, progId);
            if (error != null)
                return new ApplyResult(ext, false, error);

            Native.SHChangeNotify(Native.SHCNE_ASSOCCHANGED, Native.SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);

            if (!silent) Logger.Info($"已绑定 {ext} -> {progId}");
            return new ApplyResult(ext, true, progId);
        }
        catch (Exception ex)
        {
            Logger.Error($"绑定 {ext} 失败", ex);
            return new ApplyResult(ext, false, ex.Message);
        }
    }

    public List<ApplyResult> ApplyAll(IEnumerable<string> extensions, bool silent = false)
    {
        var results = new List<ApplyResult>();
        foreach (string ext in extensions.Distinct(StringComparer.OrdinalIgnoreCase))
            results.Add(Apply(ext, silent));
        EnsureRegisteredApplication();
        Native.SHChangeNotify(Native.SHCNE_ASSOCCHANGED, Native.SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
        return results;
    }

    /// <summary>写入 HKCU\...\FileExts\.ext\UserChoice（ProgId + 合法 Hash）。</summary>
    private string? WriteUserChoice(string ext, string progId)
    {
        string sub = $@"{UserChoiceRoot}\{ext}\UserChoice";

        // 不能用 RegistryKey.DeleteSubKeyTree：已有 UserChoice 带 DENY(KEY_SET_VALUE)，
        // .NET 会静默地不删除，随后 CreateSubKey 就会报 Access denied（见 app.log）。
        // RegDeleteKeyEx 只需要 DELETE 权限，可以正常删除这个键。
        if (!RegistryNative.TryDeleteKeyTree(sub, out int deleteError) &&
            deleteError != RegistryNative.ErrorFileNotFound &&
            deleteError != RegistryNative.ErrorPathNotFound)
        {
            string reason = RegistryNative.DescribeError(deleteError);
            Logger.Warn($"删除 UserChoice 失败（{ext}）：{reason}（Win32 {deleteError}）");
            return $"系统阻止了修改（{reason}），请在“系统默认应用”中手动设置";
        }

        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(sub, true)
                            ?? throw new InvalidOperationException("无法创建 UserChoice 键");

            key.SetValue("ProgId", progId, RegistryValueKind.String);

            // 哈希绑定的是 UserChoice 键的最后写入时间（分钟精度），这里重算并校正，
            // 防止写入恰好跨越分钟边界导致哈希失效。
            for (int attempt = 0; attempt < 6; attempt++)
            {
                DateTime keyTime = UserChoiceHash.GetKeyLastWriteTime(RegistryHive.CurrentUser, sub) ?? DateTime.Now;
                string expected = UserChoiceHash.Compute(ext, Sid, progId, keyTime);
                string? current = key.GetValue("Hash") as string;

                if (string.Equals(current, expected, StringComparison.Ordinal)) break;
                key.SetValue("Hash", expected, RegistryValueKind.String);

                Thread.Sleep(50);
            }

            // 验证 ProgId 没有被系统改回
            string? finalProgId = key.GetValue("ProgId") as string;
            if (!string.Equals(finalProgId, progId, StringComparison.Ordinal))
                return "写入后被系统还原（可能被 Windows 的 UserChoice 保护机制拦截）";

            // 最后再核对一次 Hash（键时间可能因写入 Hash 本身而变化）
            for (int attempt = 0; attempt < 3; attempt++)
            {
                DateTime lastWrite = UserChoiceHash.GetKeyLastWriteTime(RegistryHive.CurrentUser, sub) ?? DateTime.Now;
                string verify = UserChoiceHash.Compute(ext, Sid, progId, lastWrite);
                string? finalHash = key.GetValue("Hash") as string;

                if (string.Equals(finalHash, verify, StringComparison.Ordinal)) return null;

                key.SetValue("Hash", verify, RegistryValueKind.String);
                Thread.Sleep(50);
            }

            return "Hash 写入失败（键时间与哈希不匹配）";
        }
        catch (UnauthorizedAccessException)
        {
            // 极少数系统会把 DELETE 也 DENY 掉（例如部分企业策略）
            Logger.Warn($"写入 UserChoice 失败（{ext}）：访问被拒绝");
            return "系统阻止了修改，请在“系统默认应用”中手动设置";
        }
    }

    private static void WriteToast(string progId, string ext)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\ApplicationAssociationToasts", true);
            key.SetValue(progId + "_" + ext, 0, RegistryValueKind.DWord);
        }
        catch { }
    }

    public AssociationStatus Query(string ext)
    {
        ext = ext.ToLowerInvariant();
        if (!ext.StartsWith('.')) ext = "." + ext;

        string progId;
        try { progId = ResolveProgId(ext, false); }
        catch { progId = ""; }

        string? current = null;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey($@"{UserChoiceRoot}\{ext}\UserChoice");
            current = key?.GetValue("ProgId") as string;
        }
        catch { }

        bool ours = !string.IsNullOrEmpty(current) &&
                    string.Equals(current, progId, StringComparison.OrdinalIgnoreCase);
        return new AssociationStatus(ext, current, progId, ours);
    }

    /// <summary>在“默认应用 → 按应用设置默认值”中注册本程序。</summary>
    public void EnsureRegisteredApplication()
    {
        try
        {
            using var caps = Registry.CurrentUser.CreateSubKey(@"Software\PotPlayerOptimizer\Capabilities", true);
            caps.SetValue("ApplicationName", "PotPlayer 优化助手");
            caps.SetValue("ApplicationDescription", "长按倍速/倒放，并锁定 PotPlayer 为默认播放器");
            caps.SetValue("ApplicationIcon", Quote(_exePath) + ",0");

            using var fa = caps.CreateSubKey("FileAssociations", true);
            foreach (string ext in AllExtensions)
            {
                try
                {
                    string progId = ResolveProgId(ext, false);
                    if (!string.IsNullOrEmpty(progId) && ProgIdPointsToExe(progId))
                        fa.SetValue(ext, progId);
                }
                catch { }
            }

            using var reg = Registry.CurrentUser.CreateSubKey(@"Software\RegisteredApplications", true);
            reg.SetValue("PotPlayerOptimizer", @"Software\PotPlayerOptimizer\Capabilities");
        }
        catch (Exception ex)
        {
            Logger.Warn("注册应用能力信息失败：" + ex.Message);
        }
    }

    /// <summary>打开 Windows 的“默认应用”设置（Win11 无法自动写入时的兜底）。</summary>
    public static void OpenDefaultAppsSettings()
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "ms-settings:defaultapps",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Logger.Error("打开默认应用设置失败", ex);
        }
    }
}
