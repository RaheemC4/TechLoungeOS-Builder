using System.Text.Json;

namespace TechLoungeOS;

public sealed class BuildEngine(Action<string> log, Func<Action<string>, ICommandRunner>? runnerFactory = null, Func<string, IReadOnlyDictionary<string, string>>? serviceReader = null, IProgress<string>? progress = null)
{
    private readonly ICommandRunner runner = runnerFactory?.Invoke(log) ?? new ProcessRunner(log);
    internal Action<double,string>? DownloadProgress {get;init;}
    internal Action<string>? UpdateSkipped {get;init;}
    internal Action<string>? VerifiedIsoHash {get;init;}
    internal Action<string>? CreateWorkspace {get;init;}
    int lastPackagePercent=-1;
    void PackageProgress(int item,int total,long bytes,long size)
    {
        if(DownloadProgress==null || size<=0 || total<=0)return;
        int percent=(int)(100d*(item-1+(double)bytes/size)/total);
        if(percent==lastPackagePercent)return;
        lastPackagePercent=percent;
        DownloadProgress(percent,$"Windows update package {item} of {total} · {bytes/(1<<20):N0} of {size/(1<<20):N0} MB");
    }
    private static string Q(string value) => Policy.Ps(value);

    private static readonly SemaphoreSlim sourceReader=new(1,1);
    internal Task<string> InspectImage(string iso,string query,CancellationToken ct=default)=>
        ReadSource(runner,iso,$$"""
            $images = @('sources\install.wim','sources\install.esd' | ForEach-Object { Join-Path $root $_ } | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf })
            if ($images.Count -ne 1) { throw 'Choose an ISO with one install.wim or install.esd.' }
            $image = $images[0]
            {{query}}
            """,ct);

    internal static Task<string> CopyMedia(ICommandRunner run,string iso,string media,bool writable,CancellationToken ct)
    {
        var makeWritable=writable?"Get-ChildItem -LiteralPath "+Q(media)+" -File -Recurse | ForEach-Object { $_.IsReadOnly = $false }":"";
        return ReadSource(run,iso,CopyScript(media)+"\n"+makeWritable,ct);
    }

    // Robocopy reports per-file percentages. Combine with its byte counts for
    // one bounded estimate against the mounted ISO size. Only the exit code
    // and the existing media checks determine whether the copy succeeded.
    internal static string CopyScript(string media)=>$$"""
            $totalBytes = [long]$volume[0].Size
            $copied = 0L
            $fileBytes = 0L
            $lastPercent = -1
            & "$env:SystemRoot\System32\robocopy.exe" $root {{Q(media)}} /E /COPY:DAT /DCOPY:DAT /R:1 /W:1 /XJ /NDL /BYTES /NC /NJH /NJS | ForEach-Object {
                if ($_ -match '^\s*(\d+)\s+.+$') {
                    $copied += $fileBytes
                    $fileBytes = [long]$Matches[1]
                } elseif ($totalBytes -gt 0 -and $_ -match '^\s*(\d{1,3})(?:[.,]\d+)?%\s*$') {
                    $value = [Math]::Min(99.0,[Math]::Floor((100.0*$copied + [double]$Matches[1]*$fileBytes)/$totalBytes))
                    if ($value -gt $lastPercent) {
                        "$value% complete"
                        $lastPercent = $value
                    }
                } elseif ($_.Trim()) { $_ }
            }
            if ($LASTEXITCODE -ge 8) { throw "ISO copy failed: $LASTEXITCODE" }
            Write-Output 'Windows setup files copied.'
            """;

    // A preview must never release a source volume in the middle of an import or copy.
    private static async Task<string> ReadSource(ICommandRunner run,string iso,string operation,CancellationToken ct)
    {
        if (!File.Exists(iso)) throw new FileNotFoundException("ISO not found.", iso);
        await sourceReader.WaitAsync(ct);
        try
        {
            return await run.PowerShell($$"""
                $iso = {{Q(Path.GetFullPath(iso))}}
                $disk = Get-DiskImage -ImagePath $iso -ErrorAction Stop
                $owned = $null
                try {
                  if (!$disk.Attached) {
                    $owned = Mount-DiskImage -ImagePath $iso -Access ReadOnly -PassThru -ErrorAction Stop
                    $disk = $owned
                  }
                  $volume = @($disk | Get-Volume)
                  if ($volume.Count -ne 1 -or !$volume[0].DriveLetter -or $volume[0].DriveType -ne 'CD-ROM') { throw 'ISO has no unambiguous optical volume.' }
                  $root = "$($volume[0].DriveLetter):\"
                  {{operation}}
                } finally { if ($owned -and $owned.DevicePath) { Dismount-DiskImage -DevicePath $owned.DevicePath -ErrorAction Stop | Out-Null } }
                """,ct);
        }
        finally{sourceReader.Release();}
    }

    public async Task<Edition[]> Import(string iso)
    {
        var xml = await InspectImage(iso,ImageMetadata.QueryScript);
        return ImageMetadata.Parse(xml.Trim());
    }

    public async Task Build(BuildOptions options, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        // Owned command-runner fixtures can omit downloads. Every real build enforces the standard inclusions.
        options=runnerFactory is null
            ? options with{Apps=RecommendedApps.ForBuild(options.Apps),IncludeNet8=RuntimePack.Net8Supported(DateOnly.FromDateTime(DateTime.UtcNow))}
            : options with{Apps=RecommendedApps.NormalizeIds(options.Apps)};
        // Only controlled command-runner fixtures may omit the mandatory Office payload.
        if (runnerFactory == null && !options.IncludeOffice)
            throw new InvalidOperationException("Office is required in every app-created ISO.");
        if (runnerFactory == null && !options.IncludeEdge)
            throw new InvalidOperationException("The offline Edge browser is required in every app-created ISO.");
        if (runnerFactory == null && (!options.IncludeRuntimePack || !options.IncludeStoreXbox))
            throw new InvalidOperationException("Runtimes, Microsoft Store and Xbox are required in every app-created ISO.");
        if (runnerFactory == null && (!options.AnimatedWinPe || !options.GameMode || !options.DisableSuggestions || !options.UseCurrentTweaksInstaller || !options.IncludeAmdIntelGraphics || !options.IncludeNvidiaSetup))
            throw new InvalidOperationException("The setup wizard, gaming defaults, hardware-matched graphics queues and current Tweaks integration are required in every app-created ISO.");
        if (runnerFactory == null && string.IsNullOrWhiteSpace(options.TweaksFolder))
            throw new InvalidOperationException("TechLoungeTweaks integration is required. Extract the complete Builder package or choose its support folder.");
        if(runnerFactory is null && options.ExportIso)
        {
            progress?.Report("Preparing the required Microsoft build component");
            options=options with{Oscdimg=await IsoTool.Ensure(options.Oscdimg,ct)};
        }
        Policy.Validate(options,requireIsoTool:options.ExportIso);
        if(runnerFactory is null)Preflight.ValidatePackage();
        if (options.TweaksFolder != null)
        {
            log("Checking TechLoungeTweaks files before servicing. Large bundles can take several minutes; the original files stay unchanged.");
            Provisioning.ValidatePayload(options.UseCurrentTweaksInstaller ? Path.Combine(options.TweaksFolder,"WebView2Runtime") : options.TweaksFolder, ct);
            log("TechLoungeTweaks files are readable. Checking the selected Windows image next.");
        }
        if (NvidiaSetup.Enabled(options)) NvidiaSetup.Validate(options.TweaksFolder!);
        if (runnerFactory == null) Preflight.Check(options);
        // Re-read the selected image rather than trusting stale UI metadata.
        var editions = await Import(options.Iso);
        var edition = editions.SingleOrDefault(e => e.ImageIndex == options.Index)
            ?? throw new IOException("Selected edition no longer exists.");
        if (!Version.TryParse(edition.Version, out var version) || version.Major != 10 || version.Build < 22000 || edition.Architecture != "9")
            throw new IOException("This milestone supports Windows 11 x64 images only.");
        var updatePlan = options.WindowsUpdateFolder == null ? null : WindowsImageUpdates.ReadPlan(options.WindowsUpdateFolder);
        var updateFolder = options.WindowsUpdateFolder;
        if(updatePlan != null && Version.Parse(updatePlan.SourceVersion) != version)
            throw new IOException("The Windows update plan does not match the selected edition version. Choose a matching plan before building.");
        ct.ThrowIfCancellationRequested();
        var work = Path.GetFullPath(options.Workspace);
        log("Build workspace: "+work);
        if(CreateWorkspace!=null)CreateWorkspace(work);
        else Directory.CreateDirectory(work);
        using var exclusive = new FileStream(Path.Combine(work, "build.lock"), FileMode.CreateNew, FileAccess.Write, FileShare.None);
        var logFile = new StreamWriter(Path.Combine(work, "build.log")) { AutoFlush = true };
        var logGate = new object();
        void Write(string text) { log(text); lock (logGate) logFile.WriteLine($"{DateTimeOffset.Now:O} {text}"); }
        void FailureLog(string text)
        {
            try{Write(text);}
            catch(Exception error) when(error is IOException or UnauthorizedAccessException){log("Workspace log unavailable: "+error.Message);}
        }
        var run = runnerFactory?.Invoke(Write) ?? new ProcessRunner(Write, Path.Combine(work, "scratch"));
        var media = Path.Combine(work, "media");
        var mount = Path.Combine(work, "mount");
        var wim = Path.Combine(work, "selected.wim");
        var journal = Path.Combine(work, "state.json");
        var totalTime=System.Diagnostics.Stopwatch.StartNew();var phaseTime=System.Diagnostics.Stopwatch.StartNew();
        string? currentPhase=null;var timings=new List<object>();
        void State(string phase)
        {
            if(currentPhase is not null)
            {
                var measurement=new{stage=currentPhase,seconds=Math.Round(phaseTime.Elapsed.TotalSeconds,3)};
                timings.Add(measurement);Write("Stage timing: "+JsonSerializer.Serialize(measurement));
            }
            currentPhase=phase;phaseTime.Restart();
            File.WriteAllText(journal + ".tmp", JsonSerializer.Serialize(new { phase, mount, wim, options, edition,elapsedSeconds=totalTime.Elapsed.TotalSeconds,timings }, new JsonSerializerOptions { WriteIndented = true }));
            // MoveFileEx overwrite can reject a reader even with delete sharing.
            if (File.Exists(journal)) File.Replace(journal + ".tmp", journal, null);
            else File.Move(journal + ".tmp", journal);
            progress?.Report(phase);
        }
        var mounted = false;
        bool optionalUpdate=options.UpdateWindows && options.UpdateKey!=null && UpdateSkipped!=null;
        void KeepSource(Exception error,bool discarded=false)
        {
            updatePlan=null;
            updateFolder=null;
            Write("Optional Windows update was not applied: "+error.Message);
            var reason=discarded?"Builder discarded the update because it couldn’t verify your original settings and removed components.":
                error is UpdateConflictException?"The update did not match the reviewed version or settings.":
                "Builder couldn’t download or verify this update.";
            UpdateSkipped!($"{reason} Kept Windows build {version.Build}.{version.Revision} with your other choices.");
        }
        async Task DiscardUpdate(Exception error)
        {
            State("Discarding the update and restoring your original Windows build");
            await run.Dism("/Unmount-Image","/MountDir:"+mount,"/Discard");
            mounted=false;
            ct.ThrowIfCancellationRequested();
            if(Directory.EnumerateFileSystemEntries(mount).Any())
                throw new IOException("The rejected Windows image is still mounted. No changes will be saved.");
            mounted=true;
            await MountSelectedImage();
            KeepSource(error,discarded:true);
        }
        // A deferred mount can expose an ordinary directory (including System32\Tasks)
        // as a reparse point during preservation checks. Materialise it on both paths.
        Task<string> MountSelectedImage()=>run.Dism("/Mount-Image","/ImageFile:"+wim,"/Index:1","/MountDir:"+mount,"/CheckIntegrity");
        Exception? failure=null;
        try
        {
            State("Preparing build");
            Directory.CreateDirectory(mount);
            var memory=BuildResources.AvailableMemory();
            bool overlap=runnerFactory==null && BuildResources.OverlapPreparation(Environment.ProcessorCount,memory);
            BuildDownloads.Job? updateDownload=null;
            bool CanSkip(Exception error,CancellationToken token)=>!token.IsCancellationRequested &&
                error is IOException or System.Net.Http.HttpRequestException or OperationCanceledException or InvalidDataException;
            if(optionalUpdate)
            {
                State("Checking Microsoft Windows updates for the selected ISO");
                try{
                    var offer=await ImageUpdateOffer.Check(edition,ct);
                    File.WriteAllText(Path.Combine(work,"windows-release.json"),JsonSerializer.Serialize(offer));
                    offer.RequireSelection(options.UpdateKey!);
                    // Only the edition job updates the phase journal. On capable
                    // machines use one existing installer slot for the MSUs and
                    // join the whole batch before touching a Windows image.
                    async Task GetUpdate(CancellationToken token)
                    {
                        var folder=Path.Combine(work,"windows-update-download");
                        try{
                            updatePlan=await offer.Download(edition,options.UpdateKey!,folder,Write,
                                overlap?Write:State,token,overlap?null:PackageProgress);
                            updateFolder=folder;
                        }
                        catch(Exception error) when(CanSkip(error,token)){KeepSource(error);}
                    }
                    if(overlap)updateDownload=new("Optional Windows update",GetUpdate);
                    else await GetUpdate(ct);
                }
                catch(Exception error) when(CanSkip(error,ct))
                { KeepSource(error); }
            }
            else if(options.UpdateWindows)
            {
                State("Checking Microsoft Windows updates for the selected ISO");
                var report=WindowsUpgradeRules.ForEdition(await WindowsUpdateDownload.CheckDetails(version,ct),edition.EditionId);var release=report.LatestCompatible;
                File.WriteAllText(Path.Combine(work,"windows-release.json"),JsonSerializer.Serialize(report));
                if(WindowsUpdateMigrations.Warning(edition,report.Upgrade?.Target.Version??release.Version,report.Upgrade?.RuleId) is { } warning)
                    throw new UpdateConflictException(warning);
                if(report.Upgrade is { } upgrade)
                {
                    State("Downloading and verifying Windows release upgrade packages");
                    updateFolder=Path.Combine(work,"windows-update-download");
                    updatePlan=await WindowsFeatureUpdateDownload.Prepare(updateFolder,version,upgrade,Write,ct,progress:PackageProgress);
                }
                else if(release.Version>version)
                {
                    State("Downloading and verifying Windows cumulative update packages");
                    updateFolder=Path.Combine(work,"windows-update-download");
                    updatePlan=await WindowsUpdateDownload.Prepare(updateFolder,version,release,Write,ct,progress:PackageProgress);
                }
                else Write("The source Windows version is at or above the latest offered stable cumulative update. No downgrade or unreviewed feature upgrade will be applied.");
            }
            var nvidia = Path.Combine(work, "nvidia-setup");
            var office = Path.Combine(work, "office-pack");
            var runtimes = Path.Combine(work, "runtime-pack");
            var edge = Path.Combine(work, "edge-pack");
            var recommended = Path.Combine(work, "recommended-apps");
            var hwinfo=Path.Combine(work,"hwinfo-pack");
            int downloadConcurrency=BuildResources.DownloadConcurrency(memory);
            bool showDownloads=false;
            void InstallerLog(string text)
            {
                if(Volatile.Read(ref showDownloads))Write(text);
                else lock(logGate)logFile.WriteLine($"{DateTimeOffset.Now:O} {text}");
            }
            var installerRun=overlap?new ProcessRunner(InstallerLog):run;
            var downloads=new List<BuildDownloads.Job>();
            if(updateDownload!=null)downloads.Add(updateDownload);
            int completed=0,expected=0;
            void Verified()
            {
                Interlocked.Increment(ref completed);
                ReportVerified();
            }
            void ReportVerified()
            {
                if(!Volatile.Read(ref showDownloads)||expected==0)return;
                int count=Volatile.Read(ref completed);
                DownloadProgress?.Invoke(100d*count/expected,BuildDownloads.Status(downloads,count,expected));
            }
            if(options.IncludeOffice)downloads.Add(new("Microsoft 365",token=>OfficePack.Prepare(installerRun,office,options.OfficeSource,token)));
            if(options.IncludeRuntimePack)downloads.Add(new("App and game runtimes",token=>RuntimePack.Prepare(installerRun,runtimes,options.IncludeNet8,token,Verified)));
            if(options.UseCurrentTweaksInstaller)downloads.Add(new("TechLoungeTweaks",async token=>{
                var package=await TweaksInstaller.Prepare(Path.Combine(work,"tweaks-installer"),token);
                InstallerLog($"Verified TechLoungeTweaks {package.Version} for first sign-in.");
            }));
            if(NvidiaSetup.Enabled(options))downloads.Add(new("NVIDIA setup tools",token=>NvidiaSetup.Prepare(nvidia,token)));
            if(options.IncludeEdge)downloads.Add(new("Microsoft Edge",token=>EdgePack.Prepare(installerRun,edge,token)));
            downloads.Add(new("Selected app files",token=>AppRecipes.Prepare(options.Apps,recommended,token)));
            if(options.Apps.Any(HwInfoPack.Is))
                downloads.Add(new("HWiNFO",token=>HwInfoPack.Prepare(installerRun,hwinfo,token)));
            // Finish both independent tasks before mounting or releasing the workspace.
            expected=downloads.Count+(options.IncludeRuntimePack?RuntimePack.Packages(options.IncludeNet8).Count():0);
            Write($"Preparing installers with {downloadConcurrency} download slots. Overlap with setup copy and export: {overlap}.");
            string source="";
            VerifiedCompactSource? compact=null;
            bool checkCompact=VerifiedCompactSource.Matches(edition) && (updateDownload!=null || updatePlan!=null);
            async Task PrepareMedia(CancellationToken token)
            {
                State("Copying Windows installation media");
                await CopyMedia(run,options.Iso,media,true,token);
                foreach (var required in new[] { @"boot\etfsboot.com", @"efi\microsoft\boot\efisys.bin", @"sources\boot.wim", "setup.exe" })
                    if (!File.Exists(Path.Combine(media, required))) throw new IOException("Missing boot/setup prerequisite: " + required);
                foreach (var inherited in new[] { "autounattend.xml", @"sources\unattend.xml", @"sources\PID.txt" })
                    if (File.Exists(Path.Combine(media, inherited))) Write("Preserving inherited setup file: " + inherited + ". Its deployment behaviour still requires VM validation.");
                if (Directory.EnumerateFiles(Path.Combine(media, "sources"), "install*.swm").Any()
                    || (File.Exists(Path.Combine(media, @"sources\install.wim")) && File.Exists(Path.Combine(media, @"sources\install.esd"))))
                    throw new IOException("Source contains split or ambiguous installation images.");
                token.ThrowIfCancellationRequested();
                source = Path.Combine(media, @"sources\install.wim");
                if (!File.Exists(source)) source = Path.Combine(media, @"sources\install.esd");
                State("Exporting selected edition");
                // Keep the reviewed multi-edition image read-locked through export.
                // Other images and builds without updates avoid this extra read.
                using(var input=checkCompact ? new FileStream(source,FileMode.Open,FileAccess.Read,FileShare.Read,
                    1024*1024,FileOptions.SequentialScan|FileOptions.Asynchronous) : null)
                {
                    if(input!=null)compact=await VerifiedCompactSource.Identify(edition,input,token);
                    if(runnerFactory==null && BuildResources.AvailableMemory()>=(2UL<<30) && WimPacking.SolidSource(source))
                    {
                        // Limit the larger, fast WIM to the measured COMPACT source.
                        bool fast=compact!=null && options.ExportIso && WimPacking.FastSave(options,
                            new DriveInfo(Path.GetPathRoot(work)!).AvailableFreeSpace,
                            new DriveInfo(Path.GetPathRoot(options.Output)!).AvailableFreeSpace);
                        await WimPacking.ExportEdition(run,source,wim,edition,token,fast);
                    }
                    else
                        await run.Dism("/Export-Image", "/SourceImageFile:" + source, "/SourceIndex:" + options.Index,
                            "/DestinationImageFile:" + wim, "/Compress:max", "/CheckIntegrity");
                }
                token.ThrowIfCancellationRequested();
                // This is the copied multi-edition file in our private workspace.
                // Only the exported edition is needed for mounting and packaging.
                if(!File.Exists(wim) || new FileInfo(wim).Length==0)throw new IOException("Windows did not export the selected edition.");
                File.SetAttributes(source, File.GetAttributes(source) & ~FileAttributes.ReadOnly);
                File.Delete(source);
                State("Downloading and verifying build prerequisites");
                Volatile.Write(ref showDownloads,true);
                ReportVerified();
            }
            await BuildDownloads.Prepare([
                new("Windows edition",PrepareMedia),
                new("Installers",token=>BuildDownloads.Prepare(downloads,InstallerLog,token,downloadConcurrency,Verified,ReportVerified))
            ],InstallerLog,ct,overlap?2:1);
            ct.ThrowIfCancellationRequested();
            if(checkCompact && updatePlan!=null && compact==null)
            {
                var error=new UpdateConflictException("This COMPACT image differs from the version tested with 26H2. Keep the original Windows build.");
                if(!optionalUpdate)throw error;
                KeepSource(error);
            }
            State("Mounting image");
            // Mark intent first: a failed mount may still require explicit recovery.
            mounted = true;
            await MountSelectedImage();
            ct.ThrowIfCancellationRequested();
            State("Servicing");
            Volatile.Write(ref showDownloads,false);
            // Downloads and mounting can substantially change the available
            // memory. Check again before scheduling a second DISM operation.
            var servicingMemory=BuildResources.AvailableMemory();
            bool parallelServicing=overlap && BuildResources.OverlapPreparation(Environment.ProcessorCount,servicingMemory);
            Write($"Available memory for servicing: {servicingMemory>>20} MiB. Parallel setup preparation: {parallelServicing}.");
            version=await ServiceAndStage(run,options,edition,media,mount,version,updatePlan,updateFolder,Write,State,ct,serviceReader,
                progress:progress,temporaryWorkspace:CreateWorkspace!=null,parallelInstaller:parallelServicing?installerRun:null,
                peRunner:parallelServicing?new ProcessRunner(InstallerLog,Path.Combine(work,"pe-servicing","scratch")):null,
                discardUpdate:optionalUpdate?DiscardUpdate:null,compact:compact);
            ct.ThrowIfCancellationRequested();
            State("Committing");
            await run.Dism("/Unmount-Image", "/MountDir:" + mount, "/Commit", "/CheckIntegrity");
            mounted = false;
            if(updatePlan is not null)
            {
                WimVersionMetadata.Update(wim,Path.Combine(work,"scratch"),Version.Parse(edition.Version),version);
                var metadata=await run.PowerShell("$image=Get-WindowsImage -ImagePath "+Q(wim)+" -Index 1; [string]$image.Version");
                if(!Version.TryParse(metadata.Trim(),out var reported) || reported!=version)
                    throw new IOException("The serviced image metadata does not match its verified Windows version. No ISO will be exported.");
            }
            var completedWim=wim;
            // PrepareBuiltMedia checks the actual split files and partitions before erasing a USB.
            long Project(string image)=>BootableDrive.ProjectedUsbBytes(media,source,image,options.UsbTargetBytes);
            var required=options.UsbTargetBytes.HasValue?Project(wim):0;
            if(WimPacking.Needed(options,required))
            {
                string? smaller=null;
                // Updates replace many resources. A lossless export drops the old
                // versions before deciding whether solid recompression is needed.
                if(runnerFactory==null && (updatePlan!=null || WimPacking.NearLimit(options,required,new FileInfo(wim).Length))){
                    State("Repacking the installation image");
                    smaller=await WimPacking.Repack(run,wim,work,edition with{Version=version.ToString()},
                        image=>!WimPacking.Needed(options,Project(image)),Write,ct,State);
                }
                if(smaller==null){
                    State("Compressing the installation image");
                    smaller=await WimPacking.Compact(run,wim,work,version,Write,ct);
                }
                completedWim=smaller;
            }
            else Write(options.UsbTargetBytes is null
                ?"Saving an ISO without a USB target. Keeping the verified Windows image without another compression pass."
                :"The accepted Windows image already fits the selected USB. Keeping its existing compression.");
            File.Move(completedWim, Path.Combine(media,"sources",Path.GetExtension(completedWim).Equals(".esd",StringComparison.OrdinalIgnoreCase)?"install.esd":"install.wim"));
            if(!options.AnimatedWinPe)
            {
                State("Preparing Windows Setup compatibility defaults");
                await SetupCompatibility.Prepare(run, media, work, Write, ct);
            }
            ct.ThrowIfCancellationRequested();
            if(options.ExportIso)
            {
                State("Creating ISO");
                await IsoExport.Create(run, media, options.Output, options.Oscdimg, Write, ct, State, VerifiedIsoHash);
            }
            if(completedWim!=wim)
            {
                try{File.Delete(wim);}
                catch(Exception cleanup) when(cleanup is IOException or UnauthorizedAccessException)
                {Write("The customised files are ready; the temporary unpacked WIM could not be removed: "+cleanup.Message);}
            }
            State(options.ExportIso?"Complete":"USB media ready");
            Write(options.ExportIso?"ISO exported. Installation and Secure Boot must still be validated in a VM.":"Customised setup files ready for direct USB preparation. No temporary ISO was created.");
        }
        catch (Exception ex)
        {
            failure=ex;FailureLog(ex.ToString());
            try { State("Failed: " + ex.Message); }
            catch (Exception journalFailure) when (journalFailure is IOException or UnauthorizedAccessException)
            { FailureLog("Could not record failure in build journal: " + journalFailure.Message); }
            throw;
        }
        finally
        {
            if (mounted)
            {
                try { await run.Dism("/Unmount-Image", "/MountDir:" + mount, "/Discard"); Write("Uncommitted image discarded."); }
                catch (Exception ex) { FailureLog("Recovery required for " + mount + ": " + ex.Message); }
            }
            try{logFile.Dispose();}
            catch(Exception closeFailure) when(failure is not null && closeFailure is IOException or UnauthorizedAccessException)
            {log("Could not close the workspace log: "+closeFailure.Message);}
        }
    }

    // Shared by the ordinary build and owned-VM continuation after verified Windows servicing.
    // The caller owns mounting, commit, export and recovery; this stage never publishes an image.
    internal static async Task<Version> ServiceAndStage(ICommandRunner run,BuildOptions options,Edition edition,
        string media,string mount,Version version,WindowsImageUpdates.Plan? updatePlan,string? updateFolder,
        Action<string> Write,Action<string> State,CancellationToken ct,
        Func<string,IReadOnlyDictionary<string,string>>? serviceReader=null,bool prepareWinPe=true,IProgress<string>? progress=null,
        bool temporaryWorkspace=false,ICommandRunner? parallelInstaller=null,ICommandRunner? peRunner=null,
        Func<Exception,Task>? discardUpdate=null,VerifiedCompactSource? compact=null)
    {
        var work=Path.GetFullPath(options.Workspace);
        var office=Path.Combine(work,"office-pack");var runtimes=Path.Combine(work,"runtime-pack");
        var edge=Path.Combine(work,"edge-pack");var recommended=Path.Combine(work,"recommended-apps");
        var hwinfo=Path.Combine(work,"hwinfo-pack");var nvidia=Path.Combine(work,"nvidia-setup");
        var profile = SourcePreservation.Classify(options.Iso, [edition.ImageName], mount);
        if (!File.Exists(Path.Combine(mount, @"Windows\Microsoft.NET\Framework64\v4.0.30319\mscorlib.dll")))
            throw new IOException("Quiet first-login setup requires the Windows .NET Framework 4 files. This source removed them; use a source retaining that Windows dependency.");
        foreach(var dependency in new[]{"System.Drawing.dll","System.Windows.Forms.dll","System.Web.Extensions.dll"})
            if(!File.Exists(Path.Combine(mount,@"Windows\Microsoft.NET\Framework64\v4.0.30319",dependency)))
                throw new IOException("The installed wallpaper picker requires the Windows .NET Framework desktop library "+dependency+". This source removed it.");
        File.WriteAllText(Path.Combine(work, "source-profile.json"), JsonSerializer.Serialize(profile));
        Write(profile.Classification + ". Existing source configuration is the preservation baseline.");
        PowerDefaults.ValidateSource(mount);
        var dependencies = new Dictionary<string, bool>
        {
            ["Windows Update library"] = File.Exists(Path.Combine(mount, @"Windows\System32\wuaueng.dll")),
            ["Recovery image (may live on a separate partition)"] = File.Exists(Path.Combine(mount, @"Windows\System32\Recovery\Winre.wim")),
            ["Defender built-in folder"] = Directory.Exists(Path.Combine(mount, @"Program Files\Windows Defender")),
            ["WebView2 runtime at standard image paths"] = Provisioning.HasImageRuntime(mount)
        };
        File.WriteAllText(Path.Combine(work, "dependency-presence.json"), JsonSerializer.Serialize(dependencies, new JsonSerializerOptions { WriteIndented = true }));
        foreach (var dependency in dependencies.Where(d => !d.Value))
            Write("Source warning: " + dependency.Key + " not found at its standard path. Presence checks do not establish health; this builder cannot restore stripped dependencies.");
        if (options.TweaksFolder != null && !Provisioning.HasImageRuntime(mount) && !Provisioning.HasPrivateRuntime(options.TweaksFolder))
            throw new IOException("This source has no WebView2 runtime files at the supported image paths. Choose a trusted TechLoungeTweaks integration bundle containing a complete x64 WebView2Runtime folder, or deselect Tweaks integration. System components will not be restored automatically.");
        WindowsImageUpdates.VerifiedHealthScan? updatedHealth=null;
        if(updatePlan != null)
        {
            try{
                if(options.UpdateWindows && WindowsUpdateMigrations.Warning(edition,Version.Parse(updatePlan.TargetVersion),updatePlan.Feature?.RuleId,mount) is { } warning)
                    throw new UpdateConflictException(warning);
                State("Updating Windows and checking source preservation");
                version = await WindowsImageUpdates.Apply(run,mount,work,updateFolder!,updatePlan,version,Write,ct,serviceReader,
                    verifiedHealth:health=>updatedHealth=health,progress:progress,ownedDownload:temporaryWorkspace && options.UpdateWindows,
                    compact:compact,packageRunner:parallelInstaller);
            }
            catch(Exception error) when(discardUpdate!=null && !ct.IsCancellationRequested && error is IOException or InvalidDataException)
            {
                await discardUpdate(error);
                updatedHealth=null;
                version=Version.Parse(edition.Version);
            }
            State("Servicing");
        }
        var initialWallpaper=InitialWallpaper.Stage(mount,options);
        await WindowsRecovery.ValidateSource(run,mount);
        await LegacyNetwork.ValidateSource(run,mount);
        Func<CancellationToken,Task>? prepareSetup=null;
        if(options.AnimatedWinPe && prepareWinPe)
        {
            var regional=SetupRegional.FromImage(mount,options);
            File.WriteAllText(Path.Combine(work,"setup-regional.json"),JsonSerializer.Serialize(regional));
            State("Checking and preparing the WinPE setup and tools interface");
            if(peRunner!=null)
                prepareSetup=token=>WinPeBackground.Prepare(peRunner,media,work,Write,token,regional,initialWallpaper);
            else {
                await WinPeBackground.Prepare(run,media,work,Write,ct,regional,initialWallpaper);
                State("Servicing");
            }
        }
        var storeXbox = Path.Combine(work, "store-xbox");
        Task PrepareStore(ImageServicing.Package[] packages,CancellationToken token)
        {
            var present=packages.Select(p=>p.DisplayName).ToArray();
            return StoreXbox.Prepare(parallelInstaller??run,storeXbox,options.StoreXboxPackages,token,present,version);
        }
        bool parallel=options.IncludeStoreXbox && parallelInstaller!=null;
        ImageServicing.Package[] inventory=[];
        async Task ServiceWindows(CancellationToken token)
        {
            inventory=await ImageServicing.Run(run,mount,options,Write,token,serviceReader,updatedHealth,
                parallel?PrepareStore:null,progress);
        }
        if(prepareSetup==null)await ServiceWindows(ct);
        else
        {
            // PE has its own boot.wim, mounts, runner and scratch directory. It
            // only reads the immutable regional settings and wallpaper name.
            // Wait for both operations before sharing media or discarding work.
            await BuildDownloads.Prepare([new("Windows setup environment",prepareSetup),
                new("Windows image checks and settings",ServiceWindows)],Write,ct);
        }
        if(options.IncludeStoreXbox && !parallel){
            State("Acquiring missing offline Store and Xbox packages");
            await PrepareStore(inventory,ct);
        }
        progress?.Report("Adding apps and setup files");
        if (options.Apps.Any(AppRecipes.NeedsPayload))
        {
            Provisioning.CopyTree(recommended, Path.Combine(mount, @"ProgramData\TechLoungeOS\Recommended"));
        }
        const bool setupRequested = true; // Global desktop defaults also require the preserved setup hook.
        var hadOemHook = setupRequested && SetupHooks.Prepare(media, mount);
        var desktopInstallers = new List<DesktopSetup.Step>();
        if (options.IncludeOffice)
        {
            foreach (var file in new[] { @"Windows\System32\fltmc.exe", @"Windows\System32\drivers\fltmgr.sys" })
                if (!File.Exists(Path.Combine(mount, file))) throw new IOException("Office's requested setup guard is unavailable in this source: " + file);
            desktopInstallers.Add(OfficePack.StagePrepared(media, mount, office, temporaryWorkspace));
        }
        if (options.IncludeEdge) desktopInstallers.Add(await EdgePack.Stage(run, mount, edge, ct));
        if(options.Apps.Any(HwInfoPack.Is)) desktopInstallers.Add(RuntimePack.AddSetupCommand(mount,"TechLoungeOS-HWiNFO",hwinfo));
        if (options.IncludeRuntimePack) desktopInstallers.Add(RuntimePack.Stage(mount, runtimes));
        if (options.IncludeStoreXbox) desktopInstallers.Add(RuntimePack.AddSetupCommand(mount, "TechLoungeOS-StoreXbox", storeXbox));
        var preparedUserPolicyHash=RecommendedDefaultUser.Stage(mount,options.TweaksFolder!=null);
        LockScreen.Stage(mount);
        DesktopDefaults.StageMachine(mount);
        desktopInstallers.Add(LegacyNetwork.Stage(mount));
        desktopInstallers.Add(WindowsRecovery.Stage(mount));
        DesktopSetup.Stage(mount,desktopInstallers);
        BootOptimizer.Stage(mount,options.Apps);
        PowerDefaults.Stage(mount,options.Apps);
        if (options.TweaksFolder != null)
        {
            RecommendedProfile.StageMachine(mount);
        }
        if (NvidiaSetup.Enabled(options)) NvidiaSetup.Stage(mount, options.TweaksFolder!, nvidia);
        if (options.IncludeAmdIntelGraphics) GraphicsSetup.Stage(mount);
        SourcePresentation.Stage(mount,options,Write);
        if (options.IncludeOffice || hadOemHook) SetupHooks.FinalizeOem(media, mount);
        if (setupRequested) Provisioning.WriteHashes(Path.Combine(mount, @"ProgramData\TechLoungeOS"));
        var stagedConfiguration=serviceReader?.Invoke(mount) ?? SourcePreservation.CaptureConfiguration(mount);
        var preservedConfiguration=JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText(Path.Combine(work,"services-after.json")))
            ?? throw new IOException("Missing verified configuration baseline.");
        SourcePreservation.VerifyStagedConfiguration(preservedConfiguration,stagedConfiguration,preparedUserPolicyHash);
        File.WriteAllText(Path.Combine(work,"configuration-staged.json"),JsonSerializer.Serialize(stagedConfiguration));
        return version;
    }
}
