using System.Security.Principal;
using Microsoft.Win32;
using PotPlayerOptimizer.Core.FileAssoc;

string sid = WindowsIdentity.GetCurrent().User!.Value.ToLowerInvariant();
Console.WriteLine("SID        = " + sid);
Console.WriteLine("Experience = " + "User Choice set via Windows User Experience {D18B6DD5-6124-4341-9318-804003BAFA0B}");

string[] exts = { ".txt", ".pdf", ".jpg", ".png", ".html", ".mp3", ".mkv", ".avi", ".wmv", ".flac", ".zip", ".mp4" };

foreach (string ext in exts)
{
    string sub = $@"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\{ext}\UserChoice";
    using var key = Registry.CurrentUser.OpenSubKey(sub);
    if (key == null) { Console.WriteLine($"{ext,-6} <none>"); continue; }

    string progId = key.GetValue("ProgId") as string ?? "";
    string stored = key.GetValue("Hash") as string ?? "";
    var lastWrite = UserChoiceHash.GetKeyLastWriteTime(RegistryHive.CurrentUser, sub);
    if (lastWrite == null) { Console.WriteLine($"{ext,-6} no-lastwrite"); continue; }

    // Windows 使用分钟精度
    string calc = UserChoiceHash.Compute(ext, sid, progId, lastWrite.Value);
    Console.WriteLine($"{ext,-6} progid={progId,-32} stored={stored,-14} calc={calc,-14} {(stored == calc ? "MATCH" : "diff")}  keyTime={lastWrite:yyyy-MM-dd HH:mm:ss}");
}
