using System.Text.RegularExpressions;
using TechLoungeOS;

internal sealed record Report(string Stage,string Detail="",double? Percent=null,string State="running",
    bool Protected=false,string? Work=null,string? Saved=null,bool Writing=false,
    int Overall=0,int StageNumber=0,int StagePercent=0,bool UpdateConflict=false,
    string? Diagnostics=null,string? CleanupWarning=null,IsoStamp? SavedStamp=null,string? UpdateNotice=null);

internal sealed class Callback<T>(Action<T> action) : IProgress<T>
{
    public void Report(T value)=>action(value);
}

// Same path for custom ISO, direct-to-USB and combined builds. A finished ISO skips servicing.
internal sealed class MediaExecution(Action<Report> publish)
{
    readonly object gate=new();
    Report current=new("Checking media");
    bool recoveryRequired;
    static readonly Regex amount=new(@"(?:^|\[)[= >-]*([0-9]{1,3}(?:\.[0-9]+)?)%\s*(?:complete|[= >-]*\])",RegexOptions.IgnoreCase);
    static readonly Regex exportAmount=new(@"^(Archiving file data|Calculating integrity table for WIM|Verifying integrity of .*?|Verifying file data): .* \((\d{1,3})%\) done");
    void Change(Func<Report,Report> update)
    {
        lock(gate){
            current=update(current);
            publish(current);
        }
    }
    void Stage(string name)=>Change(r=>r with{Stage=name,Detail="",Percent=null});
    void EngineStage(string phase)
    {
        string name=phase switch{
            "Complete"=>"ISO contents verified",
            "USB media ready"=>"Customised files ready",
            "Committing"=>"Saving changes to the Windows image",
            "Servicing"=>"Applying your Windows settings",
            _ when phase.StartsWith("Failed:",StringComparison.Ordinal)=>"Closing the build workspace",
            _=>phase
        };
        Change(r=>r with{Stage=name,Detail="",Percent=null,
            Protected=phase is "Committing" or "Finalising output filename" or "Complete" || name=="Closing the build workspace"});
    }
    void Detail(string text)
    {
        if(string.IsNullOrWhiteSpace(text))return;
        if(text.StartsWith("Recovery required for ",StringComparison.Ordinal) ||
           text.StartsWith("Setup compatibility cleanup requires recovery at ",StringComparison.Ordinal))recoveryRequired=true;
        if(text.Trim()=="Unmounting image"){
            Change(r=>r.Stage=="Saving changes to the Windows image"?r with{Stage="Closing the Windows image",Percent=null,Detail=""}:r);
            return;
        }
        var export=exportAmount.Match(text);
        if(export.Success && int.TryParse(export.Groups[2].Value,out int position) && position<=100){
            bool checksum=export.Groups[1].Value.StartsWith("Calculating",StringComparison.Ordinal);
            bool checking=export.Groups[1].Value.StartsWith("Verifying",StringComparison.Ordinal);
            Change(r=>{
                bool extracting=r.Stage=="Exporting selected edition";
                if(r.Stage=="Verifying the repacked Windows image")
                    return r with{Percent=export.Groups[1].Value=="Verifying file data"?5+position*.95:position*.05,Detail="Reading back the Windows image."};
                if(!extracting && r.Stage is not ("Repacking the installation image" or "Compressing the installation image"))return r;
                double value=checking?position*.05:checksum?95+position*.05:5+position*.90;
                return r with{Percent=Math.Max(value,r.Percent??0),Detail=checking?"Checking the Windows image.":
                    checksum?"Creating the image integrity table.":extracting?"Extracting the selected Windows edition.":"Packing Windows setup files."};
            });
            return;
        }
        var match=amount.Match(text);
        if(match.Success && double.TryParse(match.Groups[1].Value,System.Globalization.CultureInfo.InvariantCulture,out var n) && n<=100)
            Change(r=>r.Stage=="Downloading and verifying build prerequisites"?r:
                r with{Percent=n,Detail=n>=100?"Waiting for Windows to finish this operation.":""});
        else if(text.Length<=320 && !text.Contains('\n') && char.IsLetter(text[0]) &&
            !text.StartsWith("Command timing:") && !text.StartsWith("Stage timing:") &&
            !text.Contains("https://",StringComparison.OrdinalIgnoreCase) && !text.Contains('<'))
            Change(r=>r.Stage=="Downloading and verifying build prerequisites" && r.Percent.HasValue?r:r with{Detail=text.Trim()});
    }
    internal static string? ReviewText(MediaPlan p)
    {
        if(p.Choice.Mode==1 && p.Output!=null && p.Drive==null && p.Previous==null)return null;
        var message=p.Choice.Direct?"Copy this finished ISO without customising Windows?":"Build this Windows installation?";
        message+="\n\n"+p.Source;
        if(!p.Choice.Direct)message+="\n"+p.Edition.ImageName+(p.Choice.Updates?" · Include Windows updates":"");
        if(p.Output!=null)message+=(p.Previous==null?"\n\nSave a new ISO to\n":"\n\nREPLACE the existing ISO after verification\n")+p.Output;
        if(p.Drive is { } d)message+="\n\nERASE all partitions and files on disk "+d.Number+"\n"+d.Label+
            "\nNew USB name: "+BootableDrive.VolumeLabel(p.Choice.Label)+
            "\n\nThe drive will be erased automatically after the setup files pass verification.";
        return message;
    }

    internal async Task Execute(MediaPlan plan,Func<string?,bool> confirm,CancellationToken ct)
    {
        MediaWorkspace? workspace=null;
        string? failure=null;
        bool cancelled=false,conflict=false;
        try{
            plan.Validate();
            var drive=plan.Drive;
            var usb=new BootableDrive(new ProcessRunner(Detail),Detail){
                CreateWorkspace=path=>workspace!.Create(path),
                CheckingFiles=n=>Change(r=>r with{Percent=n,Detail="Checking setup files before erasing the USB."})
            };
            var options=plan.Choice;
            if(!options.Direct)MediaPlan.CheckPackage();
            Stage("Checking connected drives");
            var inventory=await usb.List(ct).WaitAsync(TimeSpan.FromSeconds(60),ct);
            if(drive!=null)plan.CheckDrive(inventory.SingleOrDefault(d=>d.Number==drive.Number)
                ?? throw new IOException("The selected USB was disconnected. Choose it again."));
            string[] exclude=inventory.Where(d=>d.BusType==7).SelectMany(d=>d.Volumes).Distinct().ToArray();
            var nvme=inventory.Where(d=>d.BusType==17&&!d.IsOffline&&!d.IsReadOnly).SelectMany(d=>d.Volumes).ToArray();
            ct.ThrowIfCancellationRequested();
            var prompt=ReviewText(plan);
            if(prompt!=null)Stage("Waiting for your confirmation");
            if(!confirm(prompt))throw new OperationCanceledException();
            ct.ThrowIfCancellationRequested();
            plan.Validate();
            var bytes=plan.Stamp.Bytes;
            var request=options.Direct?null:plan.Options(string.Empty,plan.Output??string.Empty);
            var save=request!=null && plan.Output!=null
                ? WorkspaceStorage.IsoSave.ForDesktop(plan.Output,bytes,request,drive==null && plan.Previous==null) : null;
            var work=WorkspaceStorage.NewPath(options.Direct?"usb":"build",checked(options.Direct?
                bytes*4+(4L<<30):bytes*5+(40L<<30)+(options.Updates?40L<<30:0)),exclude,nvme,save);
            workspace=new MediaWorkspace(work,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "TechLoungeOS","Builder","Logs"));
            Change(r=>r with{Work=work,Stage="Preparing the build workspace"});
            string? hash=null;
            if(!options.Direct){
                var staged=plan.Output==null?Path.Combine(Path.GetDirectoryName(work)!,".tlos-"+Guid.NewGuid().ToString("N")+".iso")
                    :IsoOutput.StagingPath(plan.Output);
                var build=request! with{Workspace=work,Output=staged};
                Policy.Validate(build,requireIsoTool:false);
                Preflight.Check(build);
                IsoOutput.Destination? destination=null;
                if(plan.Output!=null){
                    Stage("Checking the ISO destination");
                    destination=IsoOutput.Capture(plan.Output);
                    plan.Validate();
                    if((destination.PreviousHash!=null)!=(plan.Previous!=null))throw new IOException("The ISO destination changed. Review it again.");
                }
                ct.ThrowIfCancellationRequested();
                Stage("Checking setup files");
                (IsoStamp Stamp,string Hash)? receipt=null;
                var engine=new BuildEngine(Detail,progress:new Callback<string>(EngineStage)){
                    CreateWorkspace=workspace.Create,
                    VerifiedIsoHash=digest=>{
                        if(IsoStamp.Capture(staged) is {} stamp)receipt=(stamp,digest);
                    },
                    UpdateSkipped=message=>Change(r=>r with{UpdateNotice=message,Detail=message}),
                    DownloadProgress=(percent,text)=>Change(r=>percent<r.Percent?r:r with{Percent=percent,Detail=text})
                };
                await engine.Build(build,ct);
                if(destination!=null){
                    // IsoExport accepts cancellation up to the verified rename.
                    // Finish that save as one operation, then honour Stop before USB.
                    Change(r=>r with{Stage="Saving and checking your ISO",Protected=true,Detail="",Percent=null});
                    plan.Validate();
                    IsoStamp? savedStamp=null;
                    hash=IsoOutput.Commit(staged,destination,p=>Change(r=>r with{Percent=p}),
                        ()=>savedStamp=IsoStamp.Capture(destination.Path),receipt);
                    Change(r=>r with{Saved=destination.Path,SavedStamp=savedStamp,Protected=false,Detail="SHA-256 verified",Percent=100});
                }
            }
            if(drive!=null){
                ct.ThrowIfCancellationRequested();
                Stage("Preparing and checking USB setup files");
                var prepared=options.Direct?await usb.Prepare(plan.Source,work,drive,ct):
                    await usb.PrepareBuiltMedia(work,drive,ct,plan.Output,hash);
                plan.Stamp.Confirm(plan.Source);
                ct.ThrowIfCancellationRequested();
                Stage("Rechecking the selected USB before erasure");
                // Do not interrupt Windows after partitioning starts.
                await usb.Write(prepared,drive,$"ERASE {drive.Number}",CancellationToken.None,options.Label,
                    new Callback<UsbTransferProgress>(t=>Change(r=>r with{
                        Stage=t.Verifying?"Verifying every USB file":"Writing Windows setup files",Detail=t.Caption,Percent=t.Percent})),
                    ()=>{
                        ct.ThrowIfCancellationRequested();
                        Change(r=>r with{Stage="Formatting the confirmed USB",Protected=true,Writing=true,Percent=null,Detail="Keep the drive connected."});
                    });
            }
        }
        catch(OperationCanceledException){cancelled=true;}
        catch(Exception ex){
            var message=ex.Message;
            failure=message[..Math.Min(message.Length,1500)];
            conflict=ex is UpdateConflictException;
        }
        string? archive=null,warning=null;
        if(workspace?.Created==true){
            Change(r=>r with{Stage="Removing temporary build files",Detail="Saving diagnostic logs and releasing disk space.",Protected=true,Percent=null});
            try{archive=workspace.Finish(recoveryRequired);}
            catch(Exception ex){archive=workspace.Archive;warning="Some temporary files remain. "+ex.Message;}
        }
        Change(r=>r with{State=cancelled?"cancelled":failure!=null?"failed":"done",
            Stage=cancelled?"Build cancelled":failure!=null?"Build stopped":"Media verified",
            Percent=cancelled||failure!=null?null:100,Detail=failure??"",UpdateConflict=conflict,
            Protected=false,Work=warning==null?null:r.Work,Diagnostics=archive,CleanupWarning=warning});
    }
}
