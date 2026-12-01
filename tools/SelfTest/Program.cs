using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using PotPlayerOptimizer.Core;
using PotPlayerOptimizer.Core.FileAssoc;

const string ext = ".ppoptest";
const string userChoicePath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\.ppoptest\UserChoice";

string? exe = PotPlayerController.FindPotPlayerPath();
Console.WriteLine("PotPlayer: " + (exe ?? "<not found>"));
if (exe == null) return 1;

var service = new FileAssociationService(exe);
string progId = service.ResolveProgId(ext, createIfMissing: false);
Console.WriteLine("Resolved ProgId: " + progId);

var apply = service.Apply(ext);
Console.WriteLine($"Apply: success={apply.Success} message={apply.Message}");

var status = service.Query(ext);
Console.WriteLine($"Query: current={status.CurrentProgId} expected={status.ExpectedProgId} ours={status.IsOurs}");

Console.WriteLine("AssocQueryString(no verify) = " + Assoc(0));
Console.WriteLine("AssocQueryString(verify)    = " + Assoc(0x40));

// ---- 守护测试：把关联改成一个错误的 ProgId，看守护能否改回来 ----
Console.WriteLine("--- guard test ---");
using (var k = Registry.CurrentUser.CreateSubKey(userChoicePath, true))
{
    k.SetValue("ProgId", "txtfile");
    k.SetValue("Hash", "AAAAAAAAAAA=");
}
Console.WriteLine("tampered -> " + service.Query(ext).CurrentProgId);

var settings = new AppSettings();
settings.Association.Extensions = new List<string> { ext };
var guard = new AssociationGuard(settings, service);
guard.Check();
Console.WriteLine("after guard -> " + service.Query(ext).CurrentProgId);
Console.WriteLine("AssocQueryString(verify) after guard = " + Assoc(0x40));

// ---- 清理 ----
Console.WriteLine("--- cleanup ---");
try { Registry.CurrentUser.DeleteSubKeyTree(userChoicePath, false); } catch { }
try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\" + progId, false); } catch { }
try
{
    using var extKey = Registry.CurrentUser.OpenSubKey(@"Software\Classes\" + ext + @"\OpenWithProgids", true);
    extKey?.DeleteValue(progId, false);
}
catch { }
SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
Console.WriteLine("cleaned");

return 0;

string Assoc(uint flags)
{
    uint len = 1024;
    var sb = new StringBuilder(1024);
    int hr = AssocQueryString(flags, 2 /* ASSOCSTR_EXECUTABLE */, ext, null, sb, ref len);
    return hr == 0 ? sb.ToString() : $"0x{hr:X8}";
}

[DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
static extern int AssocQueryString(uint flags, int str, string assoc, string? extra, StringBuilder output, ref uint outLen);

[DllImport("shell32.dll")]
static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);
