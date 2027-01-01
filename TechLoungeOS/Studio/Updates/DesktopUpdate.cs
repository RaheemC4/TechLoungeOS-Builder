using System.Diagnostics;
using System.Text.Json;
using Microsoft.Win32;

internal static class DesktopUpdate
{
    static void CheckPath(string path){
        for(string? current=path;current!=null;current=Path.GetDirectoryName(current)){
            try{
                if((File.GetAttributes(current)&FileAttributes.ReparsePoint)!=0)
                    throw new IOException("Linked package and installation paths are not supported.");
            }catch(FileNotFoundException){}catch(DirectoryNotFoundException){}
        }
    }
    static bool Busy(){
        foreach(var name in new[]{"TechLoungeOS.Studio","WindowsUpdateReview"}){
            var processes=Process.GetProcessesByName(name);
            foreach(var p in processes)p.Dispose();
            if(processes.Length!=0)return true;
        }
        return false;
    }
    internal static string Apply(string local,string registration){
        var source=Path.Combine(local,"TechLoungeOS","MediaLab","package");
        var ticket=Path.Combine(local,"TechLoungeOS","BuilderUpdater","pending-desktop.json");
        const string main="TechLoungeOS.Studio.exe";
        const string waiting="Waiting for Builder to close";
        if(!File.Exists(ticket))return "No pending build";
        if(Busy())return waiting;
        using var installation=Registry.CurrentUser.OpenSubKey(registration,writable:true);
        var app=installation==null?Path.Combine(local,"Programs",InstallRecord.Product):InstallRecord.Location(installation);
        var owned=installation==null?null:InstallRecord.Files(installation);
        var oldIndex=installation?.GetValue(InstallRecord.Index);
        CheckPath(ticket);
        var receipt=File.ReadAllBytes(ticket);
        using var request=JsonDocument.Parse(receipt);
        var package=request.RootElement;
        var destination=package.TryGetProperty("InstallLocation",out var path)?path.GetString():null;
        if(!string.Equals(destination,installation==null?null:app,StringComparison.OrdinalIgnoreCase) ||
            !File.Exists(Path.Combine(app,main))){
            if(receipt.SequenceEqual(File.ReadAllBytes(ticket)))File.Delete(ticket);
            return "Cancelled because the installation changed";
        }
        if(destination!=null)package=package.GetProperty("Files");
        var files=package.Deserialize<Dictionary<string,string>>()??throw new IOException("Missing file inventory.");
        if(!files.ContainsKey(main)||!files.ContainsKey("TechLoungeOS.Studio.dll")||!files.ContainsKey("TechLoungeOS.Builder.dll")||
            !files.ContainsKey(@"integration\WebView2Runtime\msedgewebview2.exe"))
            throw new IOException("Incomplete package. Rebuild before updating.");
        CheckPath(app);
        var prepared=new List<(string Temp,string Destination,string? Backup)>();
        var applied=0;
        try{
            foreach(var (relative,digest) in files.OrderBy(x=>x.Key==main)){
                var target=InstallRecord.Child(app,relative);
                if(relative.Equals(InstallRecord.Remove,StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Use the full installer to change Windows removal support.");
                var input=Path.Combine(source,relative);
                CheckPath(input);CheckPath(target);
                if(InstallRecord.FileHash(input)!=digest)throw new IOException("Package changed. Waiting for a complete build.");
                bool replace=File.Exists(target);
                if(replace){
                    var current=InstallRecord.FileHash(target);
                    if(owned!=null&&(!owned.TryGetValue(relative,out var recorded)||recorded!=current))
                        throw new IOException("An installed file has changed. Review the folder before updating.");
                    if(current==digest)continue;
                }
                if(owned!=null)owned[relative]=digest;
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                var temp=target+"."+Guid.NewGuid().ToString("N");
                prepared.Add((temp,target,replace?temp+".previous":null));
                File.Copy(input,temp);
                if(InstallRecord.FileHash(temp)!=digest)throw new IOException("Update staging failed verification.");
            }
            using var gate=new Semaphore(1,1,@"Local\TechLoungeOS.Builder.Desktop");
            if(!gate.WaitOne(0))return waiting;
            try{
                if(Busy())return waiting;
                if(!receipt.SequenceEqual(File.ReadAllBytes(ticket)))throw new IOException("A newer build is queued.");
                try{
                    foreach(var item in prepared){
                        if(item.Backup!=null)File.Replace(item.Temp,item.Destination,item.Backup);
                        else File.Move(item.Temp,item.Destination);
                        applied++;
                    }
                    if(owned!=null&&installation!=null)InstallRecord.WriteFiles(installation,owned);
                    File.Delete(ticket);
                }catch{
                    foreach(var item in prepared.Take(applied).Reverse()){
                        if(item.Backup!=null)File.Replace(item.Backup,item.Destination,null);
                        else File.Delete(item.Destination);
                    }
                    if(oldIndex!=null)installation?.SetValue(InstallRecord.Index,oldIndex);
                    throw;
                }
            }finally{gate.Release();}
        }finally{
            foreach(var item in prepared)File.Delete(item.Temp);
        }
        foreach(var item in prepared)if(item.Backup!=null)File.Delete(item.Backup);
        return applied==0?"Current":"Updated";
    }
}
