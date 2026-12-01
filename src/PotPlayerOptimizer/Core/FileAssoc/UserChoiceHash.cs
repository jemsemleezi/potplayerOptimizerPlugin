using System;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace PotPlayerOptimizer.Core.FileAssoc
{
    /// <summary>
    /// Windows 10/11 文件关联 UserChoice 哈希算法。
    /// 算法来源：Mozilla WindowsUserChoice.cpp / PS-SFTA（逆向工程结果）。
    /// 哈希输入 = 小写(扩展名 + 用户SID + ProgId + FILETIME(精确到分) + 固定字符串)
    /// </summary>
    internal static class UserChoiceHash
    {
        // Windows 内置的固定字符串，参与哈希计算
        private const string UserExperience =
            "User Choice set via Windows User Experience {D18B6DD5-6124-4341-9318-804003BAFA0B}";

        /// <summary>计算 UserChoice 的 Hash 值（Base64）。</summary>
        public static string Compute(string extension, string userSid, string progId, DateTime timestamp)
        {
            // Windows 只使用“分钟”精度，秒和毫秒被清零
            var t = new DateTime(timestamp.Year, timestamp.Month, timestamp.Day,
                                 timestamp.Hour, timestamp.Minute, 0, DateTimeKind.Local);
            long fileTime = t.ToFileTime();
            uint hi = (uint)(fileTime >> 32);
            uint lo = (uint)(fileTime & 0xFFFFFFFFL);

            string input = (extension + userSid + progId + hi.ToString("x8") + lo.ToString("x8") + UserExperience)
                .ToLowerInvariant();

            return HashString(input);
        }

        /// <summary>读取注册表键最后写入时间（UserChoice 的时间戳就是它）。</summary>
        public static DateTime? GetKeyLastWriteTime(Microsoft.Win32.RegistryHive hive, string subKey)
        {
            const int KEY_READ = 0x20019;
            IntPtr hKey = IntPtr.Zero;
            try
            {
                int rc = RegOpenKeyEx((IntPtr)(int)hive, subKey, 0, KEY_READ, out hKey);
                if (rc != 0 || hKey == IntPtr.Zero) return null;

                var ft = new FILETIME();
                rc = RegQueryInfoKey(hKey, null, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero,
                    IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, ref ft);
                if (rc != 0) return null;

                long value = ((long)ft.dwHighDateTime << 32) | ft.dwLowDateTime;
                if (value <= 0) return null;
                return DateTime.FromFileTime(value);
            }
            finally
            {
                if (hKey != IntPtr.Zero) RegCloseKey(hKey);
            }
        }

        private static string HashString(string input)
        {
            byte[] bytes = Encoding.Unicode.GetBytes(input + "\0");
            int blockCount = bytes.Length / 8;
            if (blockCount == 0) return string.Empty;

            byte[] md5;
            using (var alg = MD5.Create()) md5 = alg.ComputeHash(bytes);

            uint m0 = BitConverter.ToUInt32(md5, 0) | 1;
            uint m1 = BitConverter.ToUInt32(md5, 4) | 1;

            uint[][] c0s =
            {
                new[] { m0, 0xCF98B111u, 0x87085B9Fu, 0x12CEB96Du, 0x257E1D83u },
                new[] { m1, 0xA27416F5u, 0xD38396FFu, 0x7C932B89u, 0xBFA49F69u }
            };
            uint[][] c1s =
            {
                new[] { m0, 0xEF0569FBu, 0x689B6B9Fu, 0x79F8A395u, 0xC3EFEA97u },
                new[] { m1, 0xC31713DBu, 0xDDCD1F0Fu, 0x59C3AF2Du, 0x35BD1EC9u }
            };

            uint h0 = 0, h1 = 0, h0Acc = 0, h1Acc = 0;

            for (int i = 0; i < blockCount; i++)
            {
                for (int j = 0; j < 2; j++)
                {
                    uint[] c0 = c0s[j];
                    uint[] c1 = c1s[j];
                    uint inputDw = BitConverter.ToUInt32(bytes, (i * 2 + j) * 4);

                    unchecked
                    {
                        h0 += inputDw;
                        h0 *= c0[0];
                        h0 = WordSwap(h0) * c0[1];
                        h0 = WordSwap(h0) * c0[2];
                        h0 = WordSwap(h0) * c0[3];
                        h0 = WordSwap(h0) * c0[4];
                        h0Acc += h0;

                        h1 += inputDw;
                        h1 = WordSwap(h1) * c1[1] + h1 * c1[0];
                        h1 = (h1 >> 16) * c1[2] + h1 * c1[3];
                        h1 = WordSwap(h1) * c1[4] + h1;
                        h1Acc += h1;
                    }
                }
            }

            unchecked
            {
                uint v0 = h0 ^ h1;
                uint v1 = h0Acc ^ h1Acc;
                var outBytes = new byte[8];
                Buffer.BlockCopy(BitConverter.GetBytes(v0), 0, outBytes, 0, 4);
                Buffer.BlockCopy(BitConverter.GetBytes(v1), 0, outBytes, 4, 4);
                return Convert.ToBase64String(outBytes);
            }
        }

        private static uint WordSwap(uint v) => (v >> 16) | (v << 16);

        [StructLayout(LayoutKind.Sequential)]
        private struct FILETIME
        {
            public uint dwLowDateTime;
            public uint dwHighDateTime;
        }

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int RegOpenKeyEx(IntPtr hKey, string subKey, int options, int samDesired, out IntPtr phkResult);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern int RegQueryInfoKey(IntPtr hKey, StringBuilder? lpClass, IntPtr lpcchClass,
            IntPtr lpReserved, IntPtr lpcSubKeys, IntPtr lpcbMaxSubKeyLen, IntPtr lpcbMaxClassLen,
            IntPtr lpcValues, IntPtr lpcbMaxValueNameLen, IntPtr lpcbMaxValueLen, IntPtr lpcbSecurityDescriptor,
            ref FILETIME lpftLastWriteTime);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern int RegCloseKey(IntPtr hKey);
    }
}
