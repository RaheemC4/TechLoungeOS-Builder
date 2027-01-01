using System.Diagnostics;
using System.Security.Principal;
using System.Text.Json;
using TechLoungeOS;

// Opt-in acceptance test. No USB, replacement, host upgrade or automated elevation.
internal static class NativeIso
{
    internal static async Task<int> Run(string source,int index,string directory,string? target=null)
    {
        using var user=WindowsIdentity.GetCurrent();
        if(!new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator))return 2;
        directory=Path.GetFullPath(directory);
        Policy.RequireUnlinkedPath(directory);
        var disk=new DriveInfo(Path.GetPathRoot(directory)!);
        if(disk.DriveType!=DriveType.Fixed || disk.AvailableFreeSpace<((target==null?100L:200L)<<30) ||
            !Directory.Exists(directory) || Directory.EnumerateFileSystemEntries(directory).Any())return 3;
        using var log=new StreamWriter(new FileStream(Path.Combine(directory,"test.log"),FileMode.CreateNew,FileAccess.Write,FileShare.Read)){AutoFlush=true};
        var elapsed=Stopwatch.StartNew();
        try{
            var stamp=IsoStamp.Capture(source)??throw new IOException("Select a local ISO.");
            var edition=(await new BuildEngine(_=>{}).Import(source)).Single(e=>e.ImageIndex==index);
            log.WriteLine(JsonSerializer.Serialize(edition));
            const string name="Verified setup.iso";
            var output=Path.Combine(directory,name);
            string? key=null;
            if(target!=null){
                var picker=new LocalIso(null);
                var selection=JsonSerializer.SerializeToElement(await picker.Select(false,download:source));
                var report=JsonSerializer.SerializeToElement(await picker.Read(selection.GetProperty("id").GetString()!,index,"updates"));
                log.WriteLine(report);
                key=report.GetProperty("key").GetString();
                if(key==null || "10.0."+report.GetProperty("target").GetProperty("build").GetString()!=target)
                    throw new IOException("The expected reviewed test update is unavailable.");
            }
            var choices=new Choices("local",index,false,1,null,"WINDOWS 11",null,name,[],[],0,0,"waterfall.ice",null,target!=null,key);
            var plan=new MediaPlan(choices,source,stamp,edition,null,output,null,null);
            Report? last=null;
            await new MediaExecution(r=>{
                if(last?.Stage!=r.Stage || r.State!="running" || last?.Saved!=r.Saved)
                    log.WriteLine($"{elapsed.Elapsed} {JsonSerializer.Serialize(r)}");
                last=r;
            }).Execute(plan,text=>text==null,CancellationToken.None);
            if(last?.State!="done" || last.Saved!=output || !File.Exists(output))return 4;
            var saved=(await new BuildEngine(_=>{}).Import(output)).Single();
            stamp.Confirm(source);
            if(last.UpdateNotice!=null || saved.Version!=(target??edition.Version) || saved.Architecture!=edition.Architecture || saved.ImageName!=edition.ImageName)
                throw new IOException("Unexpected edition on re-import.");
            log.WriteLine($"PASS {elapsed.Elapsed} {new FileInfo(output).Length} bytes {JsonSerializer.Serialize(saved)}");
            return last.CleanupWarning==null?0:5;
        }catch(Exception ex){log.WriteLine(ex);return 1;}
    }
}
