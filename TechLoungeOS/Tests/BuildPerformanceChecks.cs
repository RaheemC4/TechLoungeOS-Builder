using System.Diagnostics;
using TechLoungeOS;

internal static class BuildPerformanceChecks
{
    internal static async Task Run(string root,BuildOptions options,Action<bool,string> check)
    {
        check(BuildResources.MemoryBudget(7UL<<30,512UL<<20)==512UL<<20 &&
            BuildResources.MemoryBudget(2UL<<30,12UL<<30)==2UL<<30 &&
            BuildResources.MemoryBudget(7UL<<30,0)==0,"respect both physical memory and remaining Windows commit capacity");
        check(!BuildResources.OverlapPreparation(2,16UL<<30) && !BuildResources.OverlapPreparation(8,(4UL<<30)-1)
            && BuildResources.OverlapPreparation(4,4UL<<30),"installer overlap requires four processors and 4 GiB available memory");
        var update=options with{ExportIso=true,UpdateWindows=true,UsbTargetBytes=null,IncludeOffice=true,IncludeEdge=true};
        const long gib=1L<<30, sourceSize=5_911_660_544;
        var required=sourceSize*5+80*gib;
        var scratch=Preflight.WorkspaceBytes(sourceSize,update,moveDownloads:true);
        var threshold=Math.Max(required,scratch+32*gib);
        string Pick(long free,string target=@"D:\",string[]? excluded=null)=>WorkspaceStorage.Select(
            [new(@"C:\","NTFS",free,true),new(@"D:\","NTFS",500*gib,true)],required,excluded??[],["C"],new(target,scratch));
        check(scratch==sourceSize*3+51*gib && Preflight.WorkspaceBytes(sourceSize,update)==scratch+20*gib &&
            Pick(119*gib)==@"C:\" && Pick(threshold)==@"C:\" && Pick(threshold-1)==@"D:\" &&
            Pick(121*gib,@"c:\")==@"D:\" && Pick(121*gib,excluded:["C:"])==@"D:\" && Pick(required-1)==@"D:\",
            "NVMe selection counts the separate ISO once and respects workspace eligibility, USB exclusions and Windows reserve");
        check(Pick(required+32*gib-1,@"C:\")==@"D:\" && Pick(required+32*gib,@"C:\")==@"C:\",
            "same-drive saves still need the full extra reserve for NVMe preference");
        string Standalone(long free,string target=@"D:\",string[]? excluded=null)=>WorkspaceStorage.Select(
            [new(@"C:\","NTFS",free,true),new(@"D:\","NTFS",500*gib,true)],required,excluded??[],["C"],new(target,scratch,2*sourceSize));
        var separateFloor=Math.Max(required-2*sourceSize,scratch+32*gib);
        check(Standalone(107*gib)==@"C:\" && Standalone(separateFloor)==@"C:\" && Standalone(separateFloor-1)==@"D:\" &&
            Standalone(107*gib,@"c:\")==@"D:\" && Standalone(107*gib,excluded:["C:"])==@"D:\" &&
            separateFloor>=Preflight.WorkspaceBytes(sourceSize,update),
            "a separate ISO destination covers only the ISO allowance and keeps the full preflight, reserve and device exclusions");
        var fresh=WorkspaceStorage.IsoSave.ForDesktop(@"D:\new.iso",sourceSize,update with{OfficeSource=null},true);
        var freshFloor=Math.Max(required-fresh.OutputAllowance,fresh.WorkspaceBytes+32*gib);
        string Fresh(long free,WorkspaceStorage.IsoSave plan)=>WorkspaceStorage.Select(
            [new(@"C:\","NTFS",free,true),new(@"D:\","NTFS",500*gib,true)],required,[],["C"],plan);
        check(freshFloor>=Preflight.WorkspaceBytes(sourceSize,update) && freshFloor<separateFloor &&
            Fresh(freshFloor-1,fresh)==@"D:\" && Fresh(freshFloor,fresh)==@"C:\" && Fresh(freshFloor+1,fresh)==@"C:\" &&
            Fresh(freshFloor,fresh with{OutputRoot=@"C:\"})==@"D:\" &&
            Fresh(freshFloor,WorkspaceStorage.IsoSave.ForDesktop(@"D:\old.iso",sourceSize,update,false))==@"D:\" &&
            Fresh(freshFloor,WorkspaceStorage.IsoSave.ForDesktop(@"D:\new.iso",sourceSize,update with{OfficeSource=@"E:\cache"},true))==@"D:\" &&
            Fresh(freshFloor,WorkspaceStorage.IsoSave.ForDesktop(@"D:\new.iso",sourceSize,update with{UsbTargetBytes=64*gib},true))==@"D:\",
            "fresh Office media counts the private move once only for new separate ISO saves with the full reserve");
        check(WimPacking.FastSave(update,32*gib,32*gib) && !WimPacking.FastSave(update,32*gib-1,100*gib) &&
            !WimPacking.FastSave(update,100*gib,32*gib-1) && !WimPacking.FastSave(update with{UpdateWindows=false},100*gib,100*gib) &&
            !WimPacking.FastSave(update with{ExportIso=false},100*gib,100*gib) &&
            !WimPacking.FastSave(update with{UsbTargetBytes=64*gib},100*gib,100*gib),
            "fast WIM save requires an ISO update without a USB target and enough space on both drives");
        var seed=Directory.CreateDirectory(Path.Combine(root,"edition seed")).FullName;
        File.WriteAllText(Path.Combine(seed,"inert.txt"),"Disposable image data for export readback.");
        var input=Path.Combine(root,"source.wim");
        var output=Path.Combine(root,"exported.wim");
        var process=new ProcessRunner(_=>{});
        using(var tool=WimPacking.OpenVerifiedTool("wimlib-imagex.exe"))
        using(var library=WimPacking.OpenVerifiedTool("libwim-15.dll"))
        {
            await process.Run(tool.Name,["capture",seed,input,"Compact test","--solid","--check","--threads=1",
                "--image-property=WINDOWS/ARCH=9","--image-property=WINDOWS/EDITIONID=Professional",
                "--image-property=WINDOWS/VERSION/MAJOR=10","--image-property=WINDOWS/VERSION/MINOR=0",
                "--image-property=WINDOWS/VERSION/BUILD=26200","--image-property=WINDOWS/VERSION/SPBUILD=9457"]);
            var expected=new Edition(1,"Compact test","9","10.0.26200.9457","Professional");
            await WimPacking.ExportEdition(process,input,output,expected,CancellationToken.None);
            await process.Run(tool.Name,["verify",output]);
            var fast=Path.Combine(root,"fast.wim");
            await WimPacking.ExportEdition(process,input,fast,expected,CancellationToken.None,fastSave:true);
            await process.Run(tool.Name,["verify",fast]);
            check((BitConverter.ToUInt32(File.ReadAllBytes(fast),16)&0x20000)!=0 &&
                (BitConverter.ToUInt32(File.ReadAllBytes(output),16)&0x40000)!=0,
                "fast XPRESS and dense LZX exports both pass real Windows edition readback and WIM integrity verification");
            const string notes=" / Personal edition";
            await process.Run(tool.Name,["info",fast,"1","--image-property=DESCRIPTION=Version 25H2 / OS Build 26200.9457"+notes]);
            WimVersionMetadata.Update(fast,Path.Combine(root,"metadata"),new Version(10,0,26200,9457),new Version(10,0,26300,9725));
            await process.Run(tool.Name,["verify",fast]);
            var report=Path.Combine(root,"metadata.xml");
            await process.Run(tool.Name,["info",fast,"--extract-xml="+report]);
            var image=System.Xml.Linq.XElement.Load(report).Element("IMAGE")!;
            check((string?)image.Element("DESCRIPTION")=="Version 26H2 / OS Build 26300.9725"+notes &&
                  (string?)image.Element("WINDOWS")?.Element("VERSION")?.Element("BUILD")=="26300",
                  "Windows rewrites the image timestamp and the verified metadata persists after closing and reopening an actual WIM");
            var altered=new System.Xml.Linq.XElement(image);
            altered.SetElementValue("NAME","Different edition");
            check(!WimVersionMetadata.Matches(image,altered),"a changed edition still fails metadata verification");
            altered=new System.Xml.Linq.XElement(image);
            altered.Element("LASTMODIFICATIONTIME")!.SetElementValue("LOWPART","invalid");
            check(!WimVersionMetadata.Matches(image,altered),"a malformed WIM modification time is refused");
            var capacity=options with{UsbTargetBytes=15_500_000_000L};
            check(WimPacking.NearLimit(capacity,15_517_364_614L,9_921_034_549L)&&
                !WimPacking.NearLimit(capacity,15_500_000_000L,9_921_034_549L)&&
                !WimPacking.NearLimit(capacity,16_000_000_000L,9_921_034_549L)&&
                !WimPacking.NearLimit(capacity with{UsbTargetBytes=14_000_000_000L},15_517_364_614L,9_921_034_549L),
                "only small overruns against the selected USB capacity try the fast WIM export");
            var packed=await WimPacking.Repack(process,output,root,expected,_=>false,_=>{},CancellationToken.None);
            check(packed==null&&File.Exists(output)&&!File.Exists(Path.Combine(root,"packed-install.wim")),
                "a WIM that still exceeds budget leaves its accepted source for the ESD fallback");
            packed=await WimPacking.Repack(process,output,root,expected,_=>true,_=>{},CancellationToken.None);
            check(File.Exists(packed)&&File.Exists(output),"a fitting repack passes edition readback and full archive verification");
            try{await WimPacking.Repack(process,output,root,expected,_=>true,_=>{},CancellationToken.None);throw new Exception("Existing repack accepted");}
            catch(IOException){check(true,"repack refuses an existing destination");}
            check(WimPacking.SolidSource(input)&&!WimPacking.SolidSource(output),
                "solid image export verifies with wimlib and Windows edition readback");
            try{await WimPacking.ExportEdition(process,input,output,expected,CancellationToken.None);throw new Exception("existing export accepted");}
            catch(IOException){check(true,"export refuses to append to a pre-existing image");}
        }
        check(BuildResources.DownloadConcurrency(512UL<<20)==1&&BuildResources.DownloadConcurrency((2UL<<30)-1)==1&&BuildResources.DownloadConcurrency(2UL<<30)==2,
            "prerequisite concurrency backs off below2GiB free memory rather than launching more workers on a pressured PC");
        static TaskCompletionSource Gate()=>new(TaskCreationOptions.RunContinuationsAsynchronously);
        var entered=Gate();var release=Gate();int active=0,started=0,finished=0;
        using(var cancel=new CancellationTokenSource())
        {
            var jobs=Enumerable.Range(0,4).Select(i=>new BuildDownloads.Job("inert "+i,async token=>
            {
                var count=Interlocked.Increment(ref active);
                if(count>2)throw new Exception("Too many prerequisite jobs started concurrently");
                if(Interlocked.Increment(ref started)==2)entered.TrySetResult();
                try{await release.Task.WaitAsync(token);Interlocked.Increment(ref finished);}
                finally{Interlocked.Decrement(ref active);}
            })).ToArray();
            int verified=0;
            var batch=BuildDownloads.Prepare(jobs,_=>{},cancel.Token,verified:()=>Interlocked.Increment(ref verified));
            try
            {
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
                check(started==2&&active==2&&finished==0&&verified==0,"two independent prerequisites really overlap, while additional jobs stay queued");
                check(BuildDownloads.Status(jobs,0,4)=="0 of 4 prerequisites verified · Preparing inert 0 and inert 1",
                    "waiting for installers shows the active downloads and excludes queued work");
                release.SetResult();await batch;
                check(finished==4&&active==0&&verified==4,"the bounded prerequisite batch counts each successful job once");
                check(BuildDownloads.Status(jobs,verified,4)=="4 of 4 prerequisites verified","completed downloads disappear from the waiting message");
            }
            finally{cancel.Cancel();release.TrySetResult();try{await batch;}catch(OperationCanceledException){}}
        }
        foreach(var fail in new[]{false,true})
        {
            var both=Gate();int running=0,completedCleanup=0,calls=0;
            using var cancel=new CancellationTokenSource();
            var jobs=Enumerable.Range(0,4).Select(i=>new BuildDownloads.Job("cancel fixture "+i,async token=>
            {
                Interlocked.Increment(ref calls);if(Interlocked.Increment(ref running)==2)both.TrySetResult();
                try
                {
                    await both.Task.WaitAsync(token);
                    if(fail&&i==0)throw new IOException("Inert download failure");
                    await Task.Delay(Timeout.Infinite,token);
                }
                finally{Interlocked.Decrement(ref running);Interlocked.Increment(ref completedCleanup);}
            }));
            int verified=0;
            var batch=BuildDownloads.Prepare(jobs,_=>{},cancel.Token,verified:()=>Interlocked.Increment(ref verified));
            try
            {
                await both.Task.WaitAsync(TimeSpan.FromSeconds(5));if(!fail)cancel.Cancel();
                try{await batch.WaitAsync(TimeSpan.FromSeconds(5));throw new Exception("Incomplete downloads accepted");}
                catch(Exception error) when(fail?error is IOException:error is OperationCanceledException){}
                check(calls==2&&running==0&&completedCleanup==2&&verified==0,fail?
                    "a failed prerequisite cancels queued work and joins its active peer before returning":
                    "cancellation joins both active prerequisites without launching queued work");
            }
            finally{cancel.Cancel();try{await batch;}catch(Exception error) when(error is IOException or OperationCanceledException){}}
        }

        foreach(var handoff in new[]{"No component store corruption detected.","unrecognised scan","The component store is repairable."})
        {
            var workspace=Path.Combine(root,"health-handoff-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(workspace);
            var mount=Path.Combine(workspace,"mount");var runner=new FixtureRunner(workspace);
            await runner.Dism("/Mount-Image","/MountDir:"+mount);
            try
            {
                var apps=ImageServicing.Packages(await runner.Dism("/Image:"+mount,"/Get-ProvisionedAppxPackages"));
                var features=ImageServicing.Features(await runner.Dism("/Image:"+mount,"/Get-Features","/Format:List"));
                int before=runner.Commands.Count;
                await ImageServicing.Run(runner,mount,options with{Workspace=workspace},_=>{},CancellationToken.None,_=>new Dictionary<string,string>(),new WindowsImageUpdates.VerifiedHealthScan(mount,handoff,apps,features));
                var after=runner.Commands.Skip(before).ToArray();
                check(after.Count(c=>c.Contains("/Get-ProvisionedAppxPackages"))==1&&after.Count(c=>c.Contains("/Get-Features"))==1,
                    "reuse the checked update inventories once and still read both inventories independently after customisation");
                check(handoff.StartsWith("No component")&&runner.Commands.Count(c=>c.Contains("/ScanHealth"))==1&&
                    File.Exists(Path.Combine(workspace,@"mount\ProgramData\TechLoungeOS\first-login.ps1"))&&
                    File.ReadAllText(Path.Combine(workspace,"health-before.txt"))==handoff&&
                    File.ReadAllText(Path.Combine(workspace,"health-after.txt"))=="No component store corruption detected.",
                    "a same-transaction healthy result replaces only the adjacent pre-scan; final full scan and provisioning remain");
            }
            catch(IOException) when(!handoff.StartsWith("No component"))
            {check(!Directory.Exists(Path.Combine(mount,@"ProgramData\TechLoungeOS")),"an unhealthy or unrecognised health handoff cannot reach provisioning");}
        }
        foreach(string mode in new[]{"success","scan-failed","download-failed","cancel"})
        {
            string work=Directory.CreateDirectory(Path.Combine(root,"joined-"+mode)).FullName;
            string mount=Path.Combine(work,"mount");
            using var stop=new CancellationTokenSource();
            var startedStore=Gate();
            var fixture=new FixtureRunner(work,healthResults:new Queue<string>([mode=="scan-failed"?
                "The component store is repairable.":"No component store corruption detected."]),afterDism:args=>{
                if(args.Contains("/ScanHealth")&&!startedStore.Task.Wait(TimeSpan.FromSeconds(5)))
                    throw new Exception("Store download never overlapped the final scan");
            });
            await fixture.Dism("/Mount-Image","/MountDir:"+mount);
            bool joined=false;
            async Task Download(ImageServicing.Package[] packages,CancellationToken token)
            {
                try{
                    if(!packages.Any(p=>p.DisplayName=="Microsoft.BingNews"))throw new Exception("Missing package inventory");
                    startedStore.TrySetResult();
                    if(mode=="cancel")stop.Cancel();
                    await Task.Delay(35,token);
                    if(mode=="download-failed")throw new IOException("Package fixture failed");
                }finally{joined=true;}
            }
            try{
                await ImageServicing.Run(fixture,mount,options with{Workspace=work},_=>{},stop.Token,
                    _=>new Dictionary<string,string>(),new WindowsImageUpdates.VerifiedHealthScan(mount,"No component store corruption detected."),Download);
                check(mode=="success"&&File.Exists(Path.Combine(work,"services-after.json")),"joined health and package checks preserve final service checks");
            }catch(IOException error)when(mode=="scan-failed"&&error.Message.Contains("health changed") ||
                mode=="download-failed"&&error.Message.Contains("Package fixture failed")){}
            catch(OperationCanceledException)when(mode=="cancel"){}
            check(joined && (mode=="success"||!File.Exists(Path.Combine(work,"services-after.json"))),
                "both operations finish before returning or discarding the workspace on "+mode);
        }
        var oneImage=Path.Combine(root,"scan-image");
        var singleUse=new WindowsImageUpdates.VerifiedHealthScan(oneImage,"No component store corruption detected.");
        try{singleUse.Take(Path.Combine(root,"another-image"));throw new Exception("Health scan crossed image boundaries");}
        catch(IOException){check(true,"a verified health handoff rejects a different image mount");}
        check(singleUse.Take(oneImage).Health=="No component store corruption detected.","a mismatched mount does not consume the correct image's scan");
        try{singleUse.Take(oneImage);throw new Exception("Health scan reused twice");}
        catch(IOException){check(true,"a verified health handoff is single-use, preventing stale repeated reuse");}
        var timings=new List<double>();
        foreach(var parallel in new[]{false,true})
        {
            var watch=Stopwatch.StartNew();
            var jobs=Enumerable.Range(0,4).Select(i=>new BuildDownloads.Job("timed inert "+i,token=>Task.Delay(150,token))).ToArray();
            await BuildDownloads.Prepare(jobs,_=>{},CancellationToken.None,parallel?2:1);
            timings.Add(watch.Elapsed.TotalMilliseconds);
        }
        Console.WriteLine($"Synthetic prerequisite scheduling sample: serial {timings[0]:F1}ms; bounded parallel {timings[1]:F1}ms. Not an internet or whole-build benchmark.");
    }
}
