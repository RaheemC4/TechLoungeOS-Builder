using System.Security.Cryptography;
using System.Text.Json;
using TechLoungeOS;

static class WindowsImageUpdateChecks
{
    private static readonly Version Source = new(10,0,26200,9457), Target = new(10,0,26200,9725);
    public static async Task Run(string root, Action<bool,string> check)
    {
        var folder=Path.Combine(root,"update source O'Brien 测试");Directory.CreateDirectory(folder);
        var packages=new[]{1,2}.Select(n=>{
            var name="windows11.0-kb"+(n==1?"5043080":"5134133")+"-x64_"+new string((char)('a'+n),40)+".msu";
            var bytes=System.Text.Encoding.UTF8.GetBytes("INERT MSU fixture "+n);File.WriteAllBytes(Path.Combine(folder,name),bytes);
            return new WindowsImageUpdates.Payload(name,bytes.Length,Convert.ToHexString(SHA256.HashData(bytes)));
        }).ToArray();
        var plan=new WindowsImageUpdates.Plan(1,Source.ToString(),Target.ToString(),packages);
        var compact=new Edition(1,"WINDOWS 11 IoT ENT - COMPACT","9",Source.ToString(),"IoTEnterprise");
        const string rule="win11-26h2-x64";
        var unreviewed=new Version(10,0,26300,10253);
        var withDef=compact with{ImageName=compact.ImageName+" + DEF",ImageIndex=2};
        var published=new DateOnly(2026,10,26);
        WindowsReleaseCatalog.Release[] releases=[
            new("26H2",new Version(10,0,26300,9457),published,"GA",""),
            new("25H2",Target,published,"2026-10 OOB","KB5134133"),
            new("26H2",new Version(10,0,26300,9725),published,"2026-10 OOB","KB5134133"),
            new("25H2",new Version(10,0,26200,10253),published,"2026-12 B","KB5143899"),
            new("26H2",unreviewed,published,"2026-12 B","KB5143899")];
        ImageUpdateOffer Offer(Edition e)=>ImageUpdateOffer.Select(e,releases,new DateTimeOffset(2026,12,13,0,0,0,TimeSpan.Zero));
        var route=WindowsUpdateMigrations.Reviewed(compact.Version).Single();
        var approved=Offer(withDef).Bind(withDef,route.PackageSha256);
        var reviewedCompact=Offer(compact).Bind(compact,route.PackageSha256);
        check(reviewedCompact is {Warning:null,Key:not null} && reviewedCompact.Target.Version.ToString()==route.TargetVersion &&
            approved.Key!=null && reviewedCompact.Key!=approved.Key &&
            approved.Target.Version.ToString()==route.TargetVersion &&
            Offer(compact with{ImageName="Windows 11 Pro",EditionId="Professional"}).Target.Version==unreviewed,
            "COMPACT and COMPACT + DEF have separate reviewed offers while stock media keeps its current offer");
        foreach(var other in new[]{compact with{ImageIndex=2},compact with{Architecture="12"},compact with{EditionId="Professional"},
            compact with{ImageName=compact.ImageName+" EDITED"}})
            check(WindowsUpdateMigrations.Warning(other,reviewedCompact.Target.Version,rule)!=null,
                "a different COMPACT index, architecture, edition or name cannot inherit the reviewed offer");
        check(Offer(compact).Bind(compact,route.PackageSha256.Reverse()) is {Key:null,Warning:not null},
            "COMPACT cannot use an unreviewed order of update files");
        var paired=Offer(compact with{Version=Target.ToString()});
        check(paired.Warning==null && paired.Upgrade?.Baseline.Version==Target && paired.Target.Version.Revision==Target.Revision,
            "a stripped source already at the reviewed baseline can try only the paired enablement package");
        check(approved.Bind(withDef,route.PackageSha256.Skip(1)).Key==null &&
            approved.Bind(withDef with{ImageIndex=1},route.PackageSha256).Key!=approved.Key,
            "a changed package set or edition cannot reuse update approval");
        try{approved.RequireSelection(new string('0',64));throw new Exception("Stale selection accepted");}
        catch(UpdateConflictException){check(true,"a stale update cannot be downloaded as the reviewed update");}
        check(WindowsUpdateMigrations.Warning(compact,unreviewed,rule)?.Contains("26200.9457")==true &&
            WindowsUpdateMigrations.Warning(compact,new Version(10,0,26300,9725),rule)==null &&
            WindowsUpdateMigrations.Warning(withDef,new Version(10,0,26300,9725),rule)==null &&
            WindowsUpdateMigrations.Warning(withDef,unreviewed,rule)!=null &&
            WindowsUpdateMigrations.Warning(compact with{ImageName="Windows 11 Pro"},unreviewed,rule)==null,
            "custom edition rejects the unreviewed release before servicing, retaining reviewed routes and ordinary sources");
        var options=new BuildOptions("unused.iso",1,Path.Combine(root,"work"),"unused-output.iso","unused.exe",[],[],false,false,null);
        check(!options.UpdateWindows,"ordinary builds keep the source Windows version unless updating is explicitly requested");
        try{Policy.Validate(options with{UpdateWindows=true,WindowsUpdateFolder=folder});throw new Exception("Ambiguous Windows update sources accepted");}
        catch(InvalidOperationException error){check(error.Message.Contains("not both"),"automatic discovery and a prepared offline plan cannot be silently mixed");}
        File.WriteAllText(Path.Combine(folder,"update-plan.json"),JsonSerializer.Serialize(plan));
        check(WindowsImageUpdates.ReadPlan(folder).Packages.Length==2,"offline update plan retains checkpoint and target package order with Unicode source paths");
        foreach(var bad in new[]{
            plan with{Schema=2}, plan with{TargetVersion="10.0.26300.9725"},plan with{TargetVersion=Source.ToString()},
            plan with{TargetVersion="10.0.26200"},plan with{SourceVersion="10.0.19045.1"},
            plan with{Packages=[]},plan with{Packages=[packages[0],packages[0]]},
            plan with{Packages=[packages[0] with{File="..\\payload.msu"}]},
            plan with{Packages=[packages[0] with{File="windows11.0-kb5043080-arm64_"+new string('a',40)+".msu"}]},
            plan with{Packages=[packages[0] with{Bytes=0}]},plan with{Packages=[packages[0] with{Bytes=8589934593}]},
            plan with{Packages=[packages[0] with{Sha256="not a checksum"}]}})
        {
            try{WindowsImageUpdates.ValidatePlan(bad);throw new Exception("Unsafe update plan accepted");}
            catch(IOException){check(true,"invalid schema, version, architecture, identity, budget or checksum rejected before servicing");}
        }
        var runner=new UpdateRunner();var work=Path.Combine(root,"update success");Directory.CreateDirectory(work);
        bool locked=false;
        runner.OnAdd=()=>{
            try{File.WriteAllText(Path.Combine(work,"windows-update",packages[0].File),"must not alter pinned checkpoint");}
            catch(IOException){locked=true;}
        };
        WindowsImageUpdates.VerifiedHealthScan? reusableHealth=null;
        var actual=await Apply(work,runner,plan,onVerified:health=>reusableHealth=health);
        check(reusableHealth?.Take(Path.Combine(work,"mount")) is { Health:"No component store corruption detected.", Packages:not null, Features:not null },
            "only a successful update/preservation transaction hands its final full scan and both inventories to the next servicing stage");
        check(actual==Target && runner.Signatures==2 && locked && ReadResult(work).GetProperty("preservationPassed").GetBoolean(),
            "verified payloads remain locked against mutation through update and readback, then an exact-version preservation pass is recorded");
        check(runner.AddArguments!.SequenceEqual(new[]{"/Image:"+Path.Combine(work,"mount"),"/Add-Package","/PackagePath:"+Path.Combine(work,"windows-update",packages[^1].File),"/PreventPending","/NoRestart"}),
            "DISM receives the final target in its isolated verified checkpoint folder with normal applicability checks and no forced restart");
        check(ReadDifferences(work).GetArrayLength()==0,"unchanged update readback records an empty preservation-difference report");
        await CheckRestoration(root,folder,plan,check);
        File.WriteAllText(Path.Combine(work,"windows-update",packages[0].File),"lease released after verification");
        check(File.ReadAllText(Path.Combine(folder,packages[0].File))=="INERT MSU fixture 1","private update staging leaves original package bytes untouched");
        var privateWork=Path.Combine(root,"private downloaded update");
        var incoming=Directory.CreateDirectory(Path.Combine(privateWork,"windows-update-download")).FullName;
        foreach(var p in packages)File.Copy(Path.Combine(folder,p.File),Path.Combine(incoming,p.File));
        bool singleCopy=false;
        var owned=new UpdateRunner{OnAdd=()=>singleCopy=packages.All(p=>
            !File.Exists(Path.Combine(incoming,p.File)) && File.Exists(Path.Combine(privateWork,"windows-update",p.File)))};
        await WindowsImageUpdates.Apply(owned,Path.Combine(privateWork,"mount"),privateWork,incoming,plan,Source,_=>{},CancellationToken.None,
            _=>new Dictionary<string,string>(),_=>owned.Applied?Target:Source,ownedDownload:true);
        check(singleCopy && owned.Signatures==packages.Length && owned.Scans==2 &&
            packages.All(p=>!File.Exists(Path.Combine(privateWork,"windows-update",p.File)) && File.Exists(Path.Combine(folder,p.File))) &&
            File.Exists(Path.Combine(privateWork,"windows-update","verified-plan.json")),
            "private downloads occupy one copy through checks, then release only the worker packages and retain the plan");
        foreach(var mode in new[]{"ok","health-before","signature","cancel"})
        {
            using var stop=new CancellationTokenSource();
            var trial=Path.Combine(root,"parallel "+mode);
            var staged=Directory.CreateDirectory(Path.Combine(trial,"windows-update-download")).FullName;
            foreach(var p in packages)File.Copy(Path.Combine(folder,p.File),Path.Combine(staged,p.File));
            var scan=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            var seen=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var verifier=new UpdateRunner{Failure=mode,OnSignature=()=>seen.TrySetResult()};
            var image=new UpdateRunner{InitialScan=scan.Task};
            var pending=WindowsImageUpdates.Apply(image,Path.Combine(trial,"mount"),trial,staged,plan,Source,_=>{},stop.Token,
                _=>new Dictionary<string,string>(),_=>image.Applied?Target:Source,ownedDownload:true,packageRunner:verifier);
            try
            {
                await seen.Task.WaitAsync(TimeSpan.FromSeconds(5));
                check(image.Scans==1 && !image.Applied && !pending.IsCompleted,
                    "signatures overlap the source scan without starting servicing or releasing the worker: "+mode);
                if(mode=="cancel")stop.Cancel();
            }
            finally{scan.TrySetResult(mode=="health-before"?"Repairable":"No component store corruption detected.");}
            try{await pending;if(mode!="ok")throw new Exception("Unsafe parallel update accepted");}
            catch(IOException) when(mode is "signature" or "health-before"){}
            catch(OperationCanceledException) when(mode=="cancel"){}
            check(image.Applied==(mode=="ok") && image.Signatures==0 && (mode!="ok"||verifier.Signatures==packages.Length) &&
                ReadResult(trial).GetProperty("preservationPassed").GetBoolean()==image.Applied,
                "both concurrent checks must pass before the image can change: "+mode);
        }
        foreach(var mode in new[]{"checksum","signature","health-before","health-after","features","services","combined","wrong-version","pending","cancel"})
        {
            var failing=new UpdateRunner{Failure=mode};var destination=Path.Combine(root,"update failure "+mode);Directory.CreateDirectory(destination);
            using var cancellation=new CancellationTokenSource();
            if(mode=="cancel")failing.OnAdd=cancellation.Cancel;
            var selected=mode=="checksum"?plan with{Packages=[packages[0] with{Sha256=new string('0',64)},packages[1]]}:plan;
            bool publishedHealth=false;
            try{await Apply(destination,failing,selected,cancellation.Token,_=>publishedHealth=true);throw new Exception("Expected failed update: "+mode);}
            catch(Exception error) when(error is IOException or OperationCanceledException)
            {
                var report=ReadResult(destination);
                bool expectedApplied=mode is not "checksum" and not "signature" and not "health-before";
                check(!publishedHealth && failing.Applied==expectedApplied && !report.GetProperty("preservationPassed").GetBoolean() && report.GetProperty("error").GetString()!.Length>0,
                    "update failure retained diagnostic evidence and never claimed preservation success: "+mode);
                if(mode=="combined")
                {
                    check(error is UpdateConflictException && failing.Scans==1,"an incompatible candidate stops before the redundant final scan");
                    var differences=ReadDifferences(destination).EnumerateArray().ToArray();
                    check(differences.Length==2 && differences.Any(d=>d.GetProperty("Kind").GetString()=="feature" && d.GetProperty("Name").GetString()=="UnexpectedCamera" && d.GetProperty("Before").ValueKind==JsonValueKind.Null && d.GetProperty("After").GetString()=="Enabled") &&
                        differences.Any(d=>d.GetProperty("Kind").GetString()=="configuration" && d.GetProperty("Name").GetString()=="service:Kept" && d.GetProperty("Before").GetString()=="disabled" && d.GetProperty("After").GetString()=="automatic"),
                        "feature rejection still retains the independent changed startup setting, with concrete old and new values");
                }
                if(expectedApplied)File.WriteAllText(Path.Combine(destination,"windows-update",packages[0].File),"lease released after failure");
            }
        }
        var mismatch=Path.Combine(root,"update wrong source");Directory.CreateDirectory(mismatch);
        try{await WindowsImageUpdates.Apply(new UpdateRunner(),"unused",mismatch,folder,plan,new Version(10,0,26200,9000),_=>{},CancellationToken.None);throw new Exception("Mismatched source accepted");}
        catch(IOException){check(!Directory.Exists(Path.Combine(mismatch,"windows-update")),"a stale update plan is rejected before allocating a staging folder or invoking servicing");}
        var ordinary=Path.Combine(root,"update-plan.json");
        File.WriteAllText(ordinary,JsonSerializer.Serialize(plan).TrimEnd('}')+",\"UnreviewedCommand\":\"must not run\"}");
        try{WindowsImageUpdates.ReadPlan(root);throw new Exception("Unknown plan property accepted");}
        catch(JsonException){check(true,"unknown update-plan instructions are rejected rather than ignored or executed");}

        Task<Version> Apply(string workspace,UpdateRunner commands,WindowsImageUpdates.Plan selected,CancellationToken ct=default,Action<WindowsImageUpdates.VerifiedHealthScan>? onVerified=null) =>
            WindowsImageUpdates.Apply(commands,Path.Combine(workspace,"mount"),workspace,folder,selected,Source,_=>{},ct,
                _=>new Dictionary<string,string>{{"service:Kept",commands.Applied&&(commands.Failure is "services" or "combined")?"automatic":"disabled"}},
                _=>commands.Applied&&commands.Failure is not "wrong-version" and not "pending"?Target:Source,verifiedHealth:onVerified);
    }
    private static async Task CheckRestoration(string root,string folder,WindowsImageUpdates.Plan plan,Action<bool,string> check)
    {
        const string advanced=@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
        const string weather="Microsoft.BingWeather_4.53.42091.0_neutral_~_8wekyb3d8bbwe";
        const string success="The operation completed successfully.";
        foreach(var scenario in new[]{"restore","unchanged","unrelated","type-change","wrong-publisher","new-version","ignored","security","service","pending","cancel"})
        {
            var work=Path.Combine(root,"recover "+scenario);
            var mount=Path.Combine(work,"mount");
            var user=Path.Combine(mount,@"Users\Default\NTUSER.DAT");
            var system=Path.Combine(mount,@"Windows\System32\config\SYSTEM");
            const string service=@"ControlSet001\Services\Fixture";
            SettingsChecks.WriteHive(system,service,3);
            SettingsChecks.WriteHive(Path.Combine(mount,@"Windows\System32\config\SOFTWARE"),@"Policies\Fixture",1);
            void WriteUser(uint compact,uint other,bool includeTips)
            {
                if(File.Exists(user))File.Delete(user);
                List<(string,string,uint,byte[])> values=[
                    (advanced,"UseCompactMode",scenario=="type-change" && compact==0?3u:4u,BitConverter.GetBytes(compact)),
                    (advanced,"OtherSetting",4,BitConverter.GetBytes(other))];
                if(includeTips)values.Add((advanced,"ShowInfoTip",4,BitConverter.GetBytes(0u)));
                SettingsChecks.WriteValues(user,values);
            }
            WriteUser(1,42,true);
            var original=SourcePreservation.DefaultUserHash(user);
            using var stop=new CancellationTokenSource();
            var runner=new UpdateRunner();
            bool app=false,feature=false;
            var edits=new List<string>();
            var package=scenario=="wrong-publisher"?weather.Replace("8wekyb3d8bbwe","123456789abcd"):weather;
            runner.OnAdd=()=>{
                app=scenario is "restore" or "new-version" or "wrong-publisher" or "ignored" or "cancel";
                feature=scenario is "restore" or "cancel";
                if(scenario is "restore" or "unrelated" or "type-change" or "service")WriteUser(0,scenario=="unrelated"?43u:42u,scenario=="type-change");
                if(scenario=="service"){File.Delete(system);SettingsChecks.WriteHive(system,service,2);}
                if(scenario=="security")Directory.CreateDirectory(Path.Combine(mount,@"Program Files\Windows Defender"));
            };
            runner.Inventory=args=>{
                if(args.Contains("/Get-ProvisionedAppxPackages"))
                {
                    var name=!runner.Applied && scenario=="new-version"?weather.Replace("4.53","4.52"):app?package:null;
                    return "DisplayName : Kept.App\nPackageName : Kept.App_1.0_x64\n"+
                        (name==null?"":"DisplayName : Microsoft.BingWeather\nPackageName : "+name+"\n")+success;
                }
                if(args.Contains("/Get-Features"))
                    return "Feature Name : WorkFolders-Client\nState : "+(scenario=="pending" && runner.Applied?"Enable Pending":feature?"Enabled":"Disabled")+"\n"+success;
                if(args.SequenceEqual(new[]{"/Image:"+mount,"/Remove-ProvisionedAppxPackage","/PackageName:"+weather}))
                {edits.Add("weather");if(scenario!="ignored")app=false;}
                else if(args.SequenceEqual(new[]{"/Image:"+mount,"/Disable-Feature","/FeatureName:WorkFolders-Client","/NoRestart"}))
                {edits.Add("work folders");feature=false;}
                else return null;
                if(scenario=="cancel")stop.Cancel();
                return success;
            };
            try
            {
                var version=await WindowsImageUpdates.Apply(runner,mount,work,folder,plan,Source,_=>{},stop.Token,
                    versionReader:_=>runner.Applied?Target:Source);
                check(scenario is "restore" or "unchanged" && version==Target && runner.Scans==2 &&
                    SourcePreservation.DefaultUserHash(user)==original && SourcePreservation.ReadDwordValue(user,advanced,"UseCompactMode")==1 &&
                    SourcePreservation.ReadDwordValue(user,advanced,"ShowInfoTip")==0 && !feature && !app &&
                    edits.Order().SequenceEqual(scenario=="restore"?new[]{"weather","work folders"}:Array.Empty<string>()) &&
                    ReadDifferences(work).GetArrayLength()==0 && ReadResult(work).GetProperty("preservationPassed").GetBoolean(),
                    "update keeps the original Explorer choices, optional apps and features after full readback: "+scenario);
            }
            catch(OperationCanceledException) when(scenario=="cancel")
            {
                check(edits.Count==1 && runner.Scans==1 && !ReadResult(work).GetProperty("preservationPassed").GetBoolean(),
                    "cancellation during restoration prevents the next write and final success");
            }
            catch(UpdateConflictException) when(scenario is "unrelated" or "type-change" or "wrong-publisher" or "new-version" or "ignored" or "security" or "service" or "pending")
            {
                check(!ReadResult(work).GetProperty("preservationPassed").GetBoolean() && runner.Scans==1 &&
                    ReadDifferences(work).GetArrayLength()>0 && edits.Count==(scenario=="ignored"?1:0) &&
                    (scenario!="unrelated" || (SourcePreservation.ReadDwordValue(user,advanced,"OtherSetting")==43 &&
                        SourcePreservation.ReadDwordValue(user,advanced,"UseCompactMode")==0)) &&
                    !Directory.EnumerateFiles(Path.GetDirectoryName(user)!,"*.tmp").Any() &&
                    (scenario!="service" || (SourcePreservation.DefaultUserHash(user)==original &&
                        ReadDifferences(work).EnumerateArray().Single().GetProperty("Name").GetString()==@"ControlSet001\Fixture")) &&
                    (scenario!="security" || Directory.Exists(Path.Combine(mount,@"Program Files\Windows Defender"))),
                    "restoration cannot hide a preservation conflict: "+scenario);
            }
        }
    }
    private static JsonElement ReadResult(string work)
    {
        using var report=JsonDocument.Parse(File.ReadAllText(Path.Combine(work,"windows-update","result.json")));return report.RootElement.Clone();
    }
    private static JsonElement ReadDifferences(string work)
    {
        using var report=JsonDocument.Parse(File.ReadAllText(Path.Combine(work,"windows-update","preservation-differences.json")));return report.RootElement.Clone();
    }

    // Inert command boundary: no fixture payload is signed, installed or sent to DISM.
    private sealed class UpdateRunner : ICommandRunner
    {
        public string Failure="";
        public bool Applied;
        public int Signatures,Scans;
        public string[]? AddArguments;
        public Action? OnAdd;
        public Action? OnSignature;
        public Task<string>? InitialScan;
        public Func<string[],string?>? Inventory;
        public Task<string> PowerShell(string script,CancellationToken ct=default)
        {
            if(!script.Contains("Get-AuthenticodeSignature")||!script.Contains("Microsoft Corporation"))throw new Exception("Unexpected fixture PowerShell");
            Signatures++;OnSignature?.Invoke();if(Failure=="signature")throw new IOException("Fixture signature is invalid");return Task.FromResult("");
        }
        public Task<string> Run(string exe,IEnumerable<string> args,CancellationToken ct=default) => throw new Exception("No executable may run in this fixture");
        public Task<string> Dism(params string[] args)
        {
            if(Inventory?.Invoke(args) is { } response)return Task.FromResult(response);
            if(args.Contains("/Get-ProvisionedAppxPackages"))return Task.FromResult("DisplayName : Kept.App\nPackageName : Kept.App_1.0_x64\nThe operation completed successfully.");
            if(args.Contains("/Get-Features"))return Task.FromResult("Feature Name : KeptFeature\nState : Disabled with Payload Removed\n"+(Applied&&(Failure is "features" or "combined")?"Feature Name : UnexpectedCamera\nState : Enabled\n":"")+"The operation completed successfully.");
            if(args.Contains("/ScanHealth")){
                if(++Scans==1 && InitialScan!=null)return InitialScan;
                return Task.FromResult((Failure=="health-before"||Applied&&Failure=="health-after")?"The component store is repairable.":"No component store corruption detected.");
            }
            if(args.Contains("/Add-Package")){Applied=true;AddArguments=args;OnAdd?.Invoke();return Task.FromResult("The operation completed successfully.");}
            throw new Exception("Unexpected fixture DISM command");
        }
    }
}
