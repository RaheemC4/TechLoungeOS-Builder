using System.IO.Compression;

internal static class WorkspaceChecks
{
    internal static void Run(string folder,Action<bool,string> check)
    {
        var test=Directory.CreateDirectory(Path.Combine(folder,"cleanup-"+Guid.NewGuid().ToString("N"))).FullName;
        var evidence=Path.Combine(test,"logs");
        try{
            var preserved=Path.Combine(test,"original.iso");
            File.WriteAllText(preserved,"unchanged");
            check(IsoTransfer.AvailableName(test,"original.iso")=="original (2).iso","existing download gets a distinct suggested name");
            var store=new TechLoungeOS.RecentIsoStore(Path.Combine(test,"recent.json"));
            var recent=new LocalIso(store);
            var id=recent.RememberOutput(preserved,TechLoungeOS.IsoStamp.Capture(preserved)!);
            check(id!=null && store.Read() is {Finished:true} entry && entry.Id==id && entry.State()=="ready","verified output shortcut survives a restart");
            File.AppendAllText(preserved,"!");
            check(store.Read()?.State()=="changed","changed output cannot be silently reused");
            File.WriteAllText(preserved,"unchanged");
            var parent=Path.Combine(test,"TechLoungeOS-Work");
            var path=Path.Combine(parent,"build-"+Guid.NewGuid().ToString("N"));
            var work=new MediaWorkspace(path,evidence);
            work.Create(path);
            var collision=new MediaWorkspace(path,evidence);
            try{collision.Create(path);throw new Exception("Reused existing workspace");}
            catch(IOException){check(!collision.Created,"a worker cannot claim an existing folder");}
            var media=Directory.CreateDirectory(Path.Combine(path,"media")).FullName;
            var file=Path.Combine(media,"install.wim");
            File.WriteAllText(file,"temporary");
            File.SetAttributes(file,FileAttributes.ReadOnly);
            File.WriteAllText(Path.Combine(path,"build.log"),"verified diagnostic");
            File.WriteAllText(Path.Combine(path,"state.json"),"{}");
            File.WriteAllText(Path.Combine(media,"not-a-log.json"),"private setup");
            var language=Directory.CreateDirectory(Path.Combine(media,"boot","en-us"));
            language.Attributes|=FileAttributes.ReadOnly;
            language.Parent!.Attributes|=FileAttributes.ReadOnly;
            File.SetAttributes(media,File.GetAttributes(media)|FileAttributes.ReadOnly);
            using(var archive=ZipFile.OpenRead(work.Finish())){
                using var log=archive.GetEntry("build.log")!.Open();
                using var reader=new StreamReader(log);
                check(!Directory.Exists(parent) && archive.Entries.Count==2 && reader.ReadToEnd()=="verified diagnostic" &&
                    File.ReadAllText(preserved)=="unchanged","owned workspace cleared including nested read-only ISO folders, with diagnostics retained");
            }
            Directory.CreateDirectory(parent);
            var other=Path.Combine(parent,"build-"+Guid.NewGuid().ToString("N"));
            var shared=new MediaWorkspace(other,evidence);
            shared.Create(other);
            shared.Finish();
            check(Directory.Exists(parent) && !Directory.Exists(other),"an existing work folder belongs to its creator");
            foreach(var mode in new[]{"mount","compatibility-pe-2","recovery","locked","log-locked"}){
                var active=Path.Combine(test,"usb-"+Guid.NewGuid().ToString("N"));
                var job=new MediaWorkspace(active,evidence);
                job.Create(active);
                var marker=Path.Combine(Directory.CreateDirectory(Path.Combine(active,mode)).FullName,mode=="log-locked"?"build.log":"keep");
                File.WriteAllText(marker,"fixture");
                var payload=Path.Combine(active,"selected.wim");
                File.WriteAllText(payload,"unused");
                var locked=mode.EndsWith("locked",StringComparison.Ordinal);
                using var lease=locked?File.Open(marker,FileMode.Open,FileAccess.Read,FileShare.None):null;
                try{job.Finish(mode=="recovery");throw new Exception("Unexpected cleanup of "+mode);}
                catch(IOException){
                    check(File.Exists(marker) && File.Exists(payload)==!locked && (job.Archive!=null)==(mode=="locked"),
                        "cleanup preserves "+mode+" files and releases only safe payloads");
                }
            }
        }finally{Directory.Delete(test,true);}
    }
}
