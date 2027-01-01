using System.Text.Json;
using Microsoft.Win32;

internal static class InstallUpdateChecks
{
    internal static void Run(string lab, Action<bool,string> check)
    {
        var local = Path.GetFullPath(lab);
        if (Directory.Exists(local)) throw new IOException("Supply a new test folder.");
        var custom = Path.Combine(local,"My apps","Builder");
        var legacy = Path.Combine(local,"Programs",InstallRecord.Product);
        var source = Path.Combine(local,"TechLoungeOS","MediaLab","package");
        var ticket = Path.Combine(local,"TechLoungeOS","BuilderUpdater","pending-desktop.json");
        var key = @"Software\TechLoungeOS\UpdateTests-" + Guid.NewGuid().ToString("N");
        var names = new[] { InstallRecord.Main, "TechLoungeOS.Studio.dll", "TechLoungeOS.Builder.dll",
            @"integration\WebView2Runtime\msedgewebview2.exe" };
        static string Write(string dir, string name, string text)
        {
            var file = Path.Combine(dir,name);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file,text);
            return InstallRecord.FileHash(file);
        }
        var files = names.ToDictionary(n => n, n => Write(source,n,"new"));
        var owned = names.Append(InstallRecord.Remove).ToDictionary(n => n, n => Write(custom,n,"old"));
        Write(legacy,InstallRecord.Main,"legacy");
        Directory.CreateDirectory(Path.GetDirectoryName(ticket)!);
        void Queue(string folder) => File.WriteAllBytes(ticket,JsonSerializer.SerializeToUtf8Bytes(new { InstallLocation=folder, Files=files }));
        string Apply() => DesktopUpdate.Apply(local,key);
        try
        {
            using var info = Registry.CurrentUser.CreateSubKey(key);
            info.SetValue("DisplayName",InstallRecord.Product);
            info.SetValue("InstallLocation",custom);
            info.SetValue("UninstallString","\"" + Path.Combine(custom,InstallRecord.Remove) + "\"");
            InstallRecord.WriteFiles(info,owned);
            Queue(legacy);
            check(Apply().StartsWith("Cancelled") && !File.Exists(ticket), "stale location cancelled");
            Queue(custom);
            check(Apply()=="Updated" && !File.Exists(ticket), "applied to custom location");
            var current = InstallRecord.Files(info);
            check(files.All(f => current[f.Key]==f.Value && InstallRecord.FileHash(Path.Combine(custom,f.Key))==f.Value)
                && current[InstallRecord.Remove]==owned[InstallRecord.Remove], "uninstall inventory follows updates");
            Queue(custom);
            Write(custom,InstallRecord.Main,"user change");
            try { Apply(); throw new Exception("Replaced modified app file"); }
            catch(IOException) { check(File.ReadAllText(Path.Combine(custom,InstallRecord.Main))=="user change","edited file kept"); }
        }
        finally { Registry.CurrentUser.DeleteSubKey(key,false); }
        check(Apply().StartsWith("Cancelled") && !File.Exists(ticket) &&
            File.ReadAllText(Path.Combine(legacy,InstallRecord.Main))=="legacy","removed installation cannot redirect to old copy");
        File.WriteAllBytes(ticket,JsonSerializer.SerializeToUtf8Bytes(files));
        check(Apply()=="Updated" && File.ReadAllText(Path.Combine(legacy,InstallRecord.Main))=="new","existing local package still works");
    }
}
