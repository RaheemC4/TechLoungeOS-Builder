using System.Text.Json;
using TechLoungeOS;

internal static class DesktopSetupChecks
{
    public static async Task Run(string root, Action<bool,string> check)
    {
        var area=Path.Combine(root,"desktop O'Brien 测试");Directory.CreateDirectory(area);
        var source=Path.Combine(area,@"source\Setup\Payload");Directory.CreateDirectory(Path.Combine(source,"Data"));
        File.WriteAllText(Path.Combine(source,@"Data\payload.dat"),"hello");
        File.WriteAllBytes(Path.Combine(source,"empty.dat"),[]);
        var step=DesktopSetup.Snapshot("Office","Windows",@"Setup\Payload",source);
        check(step.Files.Length==2 && step.Files.Single(f=>f.Destination==@"Data\payload.dat") is
            {Bytes:5,Sha256:"2CF24DBA5FB0A30E26E83B2AC5B9E29E1B161E5C1FA7425E73043362938B9824"},
            "desktop setup snapshots actual bytes with a pinned independent checksum");
        var rejected=new[]{@"..\escape",@"C:\Windows",@"file:stream",@"NUL.txt",@"data\conin$",@"data\CONOUT$",@"data\COM¹",@"trailing.\x","bad\u007f",@"\\server\share",@"data\\x"};
        foreach(var path in rejected)
            check(!DesktopSetup.Relative(path),"desktop setup rejects unsafe or device paths: "+JsonSerializer.Serialize(path));
        var cache=Path.Combine(area,"cache");var worker=Path.Combine(area,"worker.ps1");
        File.WriteAllText(worker,DesktopSetup.Worker);
        var metadata=JsonSerializer.Serialize(step.Files);
        var script=". "+Policy.Ps(worker)+" -Library\n$items=ConvertFrom-Json "+Policy.Ps(metadata)+"\n"+$$"""
            foreach($path in (ConvertFrom-Json {{Policy.Ps(JsonSerializer.Serialize(rejected))}})){if(Test-DesktopSetupRelative $path){throw 'Unsafe PowerShell cache path accepted'} }
            $source={{Policy.Ps(Path.Combine(area,"source"))}}
            $cache={{Policy.Ps(cache)}}
            foreach($item in $items){Copy-DesktopSetupInput $item $source $cache}
            """;
        var run=new ProcessRunner(_=>{});
        await run.PowerShell(script);
        var payload=Directory.CreateDirectory(Path.Combine(source,"Office")).FullName;
        foreach(var delta in new[]{-1,0,1})File.WriteAllBytes(Path.Combine(payload,$"part{delta}.dat"),new byte[(8<<20)+delta]);
        var bulk=DesktopSetup.Snapshot("Office","Windows",@"Setup\Payload",source);
        var ahead=Path.Combine(area,"early cache");
        var prepare=". "+Policy.Ps(worker)+" -Library\n$items=ConvertFrom-Json "+Policy.Ps(JsonSerializer.Serialize(bulk.Files))+"\n"+$$"""
            if(!(Test-OfficeReadAhead 4 384 512 (8GB+8MB) 8MB) -or !(Test-OfficeReadAhead 5 385 513 (8GB+8MB+2) (8MB+1)) -or
               (Test-OfficeReadAhead 3 384 512 (8GB+8MB) 8MB) -or (Test-OfficeReadAhead 4 383 512 (8GB+8MB) 8MB) -or
               (Test-OfficeReadAhead 4 384 511 (8GB+8MB) 8MB) -or (Test-OfficeReadAhead 4 384 512 (8GB+8MB-1) 8MB) -or
               (Test-OfficeReadAhead 4 384 512 (8GB+8MB) (8MB-1))){throw 'Incorrect Office overlap budget'}
            $job=Start-OfficeReadAhead $items {{Policy.Ps(Path.Combine(area,"source"))}} {{Policy.Ps(ahead)}}
            Close-OfficeReadAhead $job
            """;
        await run.PowerShell(prepare);
        var earlyFile=Path.Combine(ahead,@"Office\part0.dat");
        check(File.Exists(earlyFile) && RuntimePack.Hash(earlyFile)==RuntimePack.Hash(Path.Combine(payload,"part0.dat")) &&
            new FileInfo(Path.Combine(ahead,@"Office\part1.dat")).Length==(8<<20)+1 &&
            Directory.GetFiles(ahead,"*",SearchOption.AllDirectories).Length==2,
            "one bounded reader prepares only large verified Office files without publishing an installation receipt");
        File.Delete(earlyFile);
        using(var changed=File.OpenWrite(Path.Combine(payload,"part0.dat")))changed.WriteByte(1);
        await run.PowerShell(prepare);
        check(!File.Exists(earlyFile) && !Directory.EnumerateFiles(ahead,"*.partial",SearchOption.AllDirectories).Any(),
            "a corrupted source is never cached by early preparation and cannot leave a partial file");
        check(File.ReadAllText(Path.Combine(cache,@"Data\payload.dat"))=="hello" && new FileInfo(Path.Combine(cache,"empty.dat")).Length==0,
            "real PowerShell cache copy preserves exact data and empty files in quoted Unicode paths without running an installer");
        var bad=step.Files.Single(f=>f.Bytes==5) with{Destination="must-not-exist.dat",Sha256=new string('0',64)};
        try {await run.PowerShell(". "+Policy.Ps(worker)+" -Library\n$item=ConvertFrom-Json "+Policy.Ps(JsonSerializer.Serialize(bad))+"\nCopy-DesktopSetupInput $item "+Policy.Ps(Path.Combine(area,"source"))+" "+Policy.Ps(cache));throw new Exception("Corrupt input accepted");}
        catch(IOException ex) when(ex.Message.Contains("checksum changed"))
        {check(!File.Exists(Path.Combine(cache,"must-not-exist.dat")),"a changed input cannot create an executable cache file");}
        var retainedBad=bad with{Destination=@"Data\payload.dat"};
        try{await run.PowerShell(". "+Policy.Ps(worker)+" -Library\n$item=ConvertFrom-Json "+Policy.Ps(JsonSerializer.Serialize(retainedBad))+"\nCopy-DesktopSetupInput $item "+Policy.Ps(Path.Combine(area,"source"))+" "+Policy.Ps(cache));throw new Exception("Corrupt cache replacement accepted");}
        catch(IOException ex)when(ex.Message.Contains("checksum changed")){
            check(File.ReadAllText(Path.Combine(cache,@"Data\payload.dat"))=="hello"&&!Directory.EnumerateFiles(cache,"*.partial",SearchOption.AllDirectories).Any(),
                "checksum failure retains the previous trusted cache and removes the untrusted partial copy");
        }
        var held=Path.Combine(source,@"Data\payload.dat");
        var releaseAtBackoff=". "+Policy.Ps(worker)+" -Library\n"+$$"""
            $script:attempts=0
            function Start-Sleep([int]$Milliseconds) {
                if($Milliseconds -ne 250 -or $script:attempts -ne 0){throw 'Unexpected delay'}
                $script:attempts++
                $script:writer.Dispose()
            }
            $script:writer=[IO.File]::Open({{Policy.Ps(held)}},'Open','Write','ReadWrite')
            try {
                $inputFile=ConvertFrom-Json {{Policy.Ps(JsonSerializer.Serialize(step.Files.Single(f=>f.Bytes==5) with{Destination="unlocked.dat"}))}}
                Copy-DesktopSetupInput $inputFile {{Policy.Ps(Path.Combine(area,"source"))}} {{Policy.Ps(cache)}}
                if($script:attempts -ne 1){throw 'Lock was not observed'}
            } finally { $script:writer.Dispose() }
            """;
        await run.PowerShell(releaseAtBackoff);
        check(File.ReadAllText(Path.Combine(cache,"unlocked.dat"))=="hello","a transient sharing conflict is retried automatically with a verified cache readback");
        using(var writer=new FileStream(held,FileMode.Open,FileAccess.Write,FileShare.ReadWrite))
        {
            var refused=false;
            try{await run.PowerShell(script);throw new Exception("Concurrent writer accepted");}
            catch(IOException){refused=true;}
            check(refused && File.ReadAllText(Path.Combine(cache,@"Data\payload.dat"))=="hello","an existing writer prevents trusted copying and retains the previous cache");
        }
        await run.PowerShell(script);
        check(File.ReadAllText(Path.Combine(cache,@"Data\payload.dat"))=="hello","trusted copying resumes after the conflicting writer releases its handle");
        var malformed=step with{Files=[step.Files[0],step.Files[0] with{Destination=step.Files[0].Destination.ToUpperInvariant()}]};
        try{DesktopSetup.Validate(malformed);throw new Exception("Aliased cache names accepted");}
        catch(IOException){check(true,"case aliases cannot overwrite another protected cache entry");}
        var mount=Path.Combine(area,"mount");var shared=Path.Combine(mount,@"ProgramData\TechLoungeOS");Directory.CreateDirectory(shared);
        File.Copy(Path.Combine(AppContext.BaseDirectory,"FirstLogin.exe"),Path.Combine(shared,"FirstLogin.exe"));
        var hook=SetupHooks.ImageHook(mount);Directory.CreateDirectory(Path.GetDirectoryName(hook)!);
        File.WriteAllText(hook,"@echo preserved source hook\r\n");
        DesktopSetup.Stage(mount,[step]);
        var queued=JsonSerializer.Deserialize<DesktopSetup.Step[]>(File.ReadAllText(Path.Combine(DesktopSetup.Folder(mount),"steps.json")))!;
        check(queued is [{Id:"Office"}] && queued[0].Files.SequenceEqual(step.Files) &&
            File.ReadAllText(hook).EndsWith("@echo preserved source hook\r\n",StringComparison.Ordinal),
            "queue staging retains exact pinned inputs and the original source hook");
        var queue=Path.Combine(DesktopSetup.Folder(mount),"queue.ps1");
        var commands=await run.PowerShell("$t=$null;$e=$null;$ast=[Management.Automation.Language.Parser]::ParseFile("+Policy.Ps(queue)+",[ref]$t,[ref]$e);if($e){throw ($e|Out-String)};@($ast.FindAll({param($n)$n -is [Management.Automation.Language.CommandAst]},$true)|ForEach-Object {$_.GetCommandName()})|ConvertTo-Json -Compress");
        var names=JsonSerializer.Deserialize<string[]>(commands)!;
        check(names.Contains("Register-ScheduledTask") && !names.Contains("Start-ScheduledTask") && !names.Contains("Start-Process"),
            "generated registration parses in real PowerShell and contains no installer launch; actual scheduler execution remains a VM gate");
        var conditions=await run.PowerShell($$"""
            $t=$null;$e=$null;$ast=[Management.Automation.Language.Parser]::ParseFile({{Policy.Ps(queue)}},[ref]$t,[ref]$e)
            $guard=@($ast.FindAll({param($n)$n -is [Management.Automation.Language.IfStatementAst] -and $n.Extent.Text.Contains('hard installer timeout')},$true))
            if($guard.Count -ne 1){throw 'Expected one machine task timing guard'}
            $test=[scriptblock]::Create($guard[0].Clauses[0].Item1.Extent.Text)
            $results=@()
            foreach($case in @(@{triggers=$null;limit='PT0S'},@{triggers=@();limit='PT0S'},@{triggers=@('inert fixture');limit='PT0S'},@{triggers=$null;limit='PT1H'})){
              $existing=[pscustomobject]@{Triggers=$case.triggers;Settings=[pscustomobject]@{ExecutionTimeLimit=$case.limit} }
              $results+= [bool](& $test)
            }
            ConvertTo-Json -InputObject $results -Compress
            """);
        check(JsonSerializer.Deserialize<bool[]>(conditions)!.SequenceEqual(new[]{false,false,true,true}),
            "actual PowerShell timing guard permits null/empty triggers for idempotent registration and rejects a boot trigger or hard installer timeout");
        var rejectedMount=Path.Combine(area,"duplicate-mount");
        try{DesktopSetup.Stage(rejectedMount,[step,step]);throw new Exception("Duplicate installer accepted");}
        catch(IOException){check(!Directory.Exists(DesktopSetup.Folder(rejectedMount)),"duplicate steps fail before creating a privileged queue folder");}
        var outside=Path.Combine(area,"outside");Directory.CreateDirectory(outside);File.WriteAllText(Path.Combine(outside,"private.dat"),"fixture only");
        var link=Path.Combine(source,"linked");
        await run.PowerShell("New-Item -ItemType Junction -Path "+Policy.Ps(link)+" -Target "+Policy.Ps(outside)+"|Out-Null");
        try{
            try{DesktopSetup.Snapshot("Office","Windows",@"Setup\Payload",source);throw new Exception("Linked input tree accepted");}
            catch(IOException){check(File.ReadAllText(Path.Combine(outside,"private.dat"))=="fixture only","nested linked input folders are rejected before following their target");}
        }finally{Directory.Delete(link);}
        await CheckGamingServices(run,check);
        await CheckMissingReceipt(run,area,check);
        await DesktopWorkerChecks.Run(root,check);
    }

    private static async Task CheckMissingReceipt(ProcessRunner run,string area,Action<bool,string> check)
    {
        var common=Path.Combine(area,"common");
        var profile=Path.Combine(area,"profile");
        var state=Path.Combine(profile,"TechLoungeOS");
        var folder=Directory.CreateDirectory(Path.Combine(common,"TechLoungeOS")).FullName;
        File.WriteAllText(Path.Combine(folder,"progress-plan.json"),"""{"steps":["office","nvidia-setup"]}""");
        Directory.CreateDirectory(state);
        File.WriteAllText(Path.Combine(state,"office.done"),"Completed");
        File.WriteAllText(Path.Combine(state,"unrelated.done"),"Completed");
        var script="$env:ProgramData="+Policy.Ps(common)+";$env:LOCALAPPDATA="+Policy.Ps(profile)+";"+Provisioning.Script([],false,false);
        var complete=Path.Combine(state,"complete");
        try{await run.PowerShell(script);throw new Exception("A missing planned step was accepted");}
        catch(IOException){
            check(!File.Exists(complete)&&File.ReadAllText(Path.Combine(state,"status.txt")).Contains("nvidia-setup"),
                "another receipt cannot mask a missing planned step or finish setup");
        }
        File.WriteAllText(Path.Combine(state,"nvidia-setup.done"),"Completed");
        await run.PowerShell(script);
        check(File.Exists(complete),"a retry finishes after every planned step has a receipt");
    }

    private static async Task CheckGamingServices(ProcessRunner run,Action<bool,string> check)
    {
        var script=Provisioning.Script([],false,false,storeXbox:true,office:true,bootOptimizer:true);
        check(script.IndexOf("Invoke-Step 'store-xbox'",StringComparison.Ordinal)<script.IndexOf("Invoke-Step 'office'",StringComparison.Ordinal)
            && script.IndexOf("Invoke-Step 'gaming-services'",StringComparison.Ordinal)>script.IndexOf("Invoke-Step 'boot-optimizer'",StringComparison.Ordinal)
            && !Provisioning.Script([],false,false).Contains("Invoke-Step 'gaming-services'"),
            "selected Store packages register early and their services are checked after the other installers");
        var fixture="""
            $state='fixture'
            function Test-Path {param($LiteralPath) $true}
            function Invoke-Step {param($name,$work) & $work; 'verified'}
            function Start-Sleep {param($Seconds) $script:waits++}
            function Get-Service {param($Name,$ErrorAction)
              if($Name -eq 'GamingServicesNet'){
                if($mode -eq 'missing' -or ($mode -eq 'late' -and $script:waits -lt 18)){return}
                if($mode -eq 'disabled'){return [pscustomobject]@{StartType='Disabled'}}
              }
              [pscustomobject]@{StartType='Automatic'}
            }
            foreach($mode in 'ready','late','missing','disabled'){
              $script:waits=0
              try {
            """+"\n"+StoreXbox.VerifyGamingServices+"\n"+"""
              } catch {
                if($_.Exception.Message -notlike '*missing or disabled*: GamingServicesNet'){throw}
                'blocked'
              }
              $script:waits
            }
            """;
        var results=(await run.PowerShell(fixture)).Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
        check(results.SequenceEqual(new[]{"verified","0","verified","18","blocked","60","blocked","60"}),
            "Gaming Services verification returns immediately when ready, tolerates late registration and refuses missing or disabled services");
    }
}
