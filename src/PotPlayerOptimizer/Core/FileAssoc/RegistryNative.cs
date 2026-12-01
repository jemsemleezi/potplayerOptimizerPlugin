using System.ComponentModel;
using System.Runtime.InteropServices;

namespace PotPlayerOptimizer.Core.FileAssoc;

/// <summary>
/// UserChoice 注册表键的原生操作。
///
/// Windows 会给已经存在的 <c>FileExts\.ext\UserChoice</c> 键加上一条
/// 针对当前用户的 DENY(KEY_SET_VALUE) ACE。此时 .NET 的
/// <see cref="Microsoft.Win32.RegistryKey.DeleteSubKeyTree(string, bool)"/>
/// 会先以“可写”方式打开该键，打开被拒绝后它把结果当成“键不存在”，
/// 于是静默返回、什么都没删；紧接着 CreateSubKey 又去打开这个旧键，
/// 就抛出 Access denied。
///
/// RegDeleteKeyEx 只申请 DELETE 权限（DENY 里没有 DELETE），可以正常删除，
/// 重新创建出来的键会继承父键的普通 ACL，不再带 DENY ACE。
/// </summary>
internal static class RegistryNative
{
    public const int ErrorFileNotFound = 2;
    public const int ErrorPathNotFound = 3;
    public const int ErrorAccessDenied = 5;

    private const int KeyWow64_64Key = 0x0100;

    private static readonly IntPtr HKeyCurrentUser = new(unchecked((int)0x80000001));

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int RegDeleteKeyEx(IntPtr hKey, string lpSubKey, int samDesired, int reserved);

    /// <summary>删除 HKCU 下的一个子键树。返回 false 时 <paramref name="error"/> 为 Win32 错误码。</summary>
    public static bool TryDeleteKeyTree(string subKey, out int error)
    {
        error = RegDeleteKeyEx(HKeyCurrentUser, subKey, KeyWow64_64Key, 0);
        return error == 0;
    }

    public static string DescribeError(int error) =>
        error == 0 ? "成功" : new Win32Exception(error).Message;
}
