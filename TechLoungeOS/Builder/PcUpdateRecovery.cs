using System.Diagnostics;
using System.Globalization;
using System.Net.Http;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using TechLoungeOS.Updates;
using Release=TechLoungeOS.WindowsReleaseCatalog.Release;

namespace TechLoungeOS;

// The standalone route services only this installed Windows 11 branch. Feature changes stay with Windows Update.
public static class PcUpdateRecovery
{
    internal delegate void Progress(string message,double? percent=null);

    public static string? Blocker()
    {
        using var machine=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,RegistryView.Registry64);
        using var policy=machine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate");
        using var au=policy?.OpenSubKey("AU");
        if(au?.GetValue("UseWUServer") is 1||policy?.GetValue("DoNotConnectToWindowsUpdateInternetLocations") is 1||
           policy?.GetValue("DisableWindowsUpdateAccess") is 1||policy?.GetValue("SetDisableUXWUAccess") is 1||
           policy?.GetValue("SetPolicyDrivenUpdateSourceForQualityUpdates") is 1)
            return "Windows updates are managed on this PC. Contact your administrator.";
        return RestartPending()?"Windows has a pending restart. Save your work and restart before trying again.":null;
    }

    private static bool RestartPending()
    {
        using var machine=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,RegistryView.Registry64);
        using var cbs=machine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending");
        using var restart=machine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired");
        return cbs!=null||restart!=null;
    }

    public static bool Supported(WindowsPcVersion pc,Release release)=>
        pc.Version is {Major:10,Minor:0,Build:>=22000,Revision:>=0}&&pc.Architecture is "x64" or "arm64"&&
        release.Version is {Major:10,Minor:0}&&release.Version.Build==pc.Version.Build&&
        release.Version>pc.Version&&release.Published<=DateOnly.FromDateTime(DateTime.UtcNow)&&
        Regex.IsMatch(release.Type,@"\A\d{4}-\d{2} (B|OOB)\z")&&Regex.IsMatch(release.KnowledgeBase,@"\AKB[0-9]{6,8}\z");

    internal static ProcessStartInfo Command(string target)=>new(Path.Combine(Environment.SystemDirectory,"dism.exe")){
        UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,
        ArgumentList={"/Online","/English","/Add-Package","/PackagePath:"+target,"/PreventPending","/NoRestart"}
    };

    internal static PcUpgrade.Result Outcome(int exit,bool reachedTarget,bool pending)
    {
        if(exit==3010)return PcUpgrade.Result.RestartToFinish;
        if(exit!=0)throw new IOException($"Windows servicing returned 0x{exit:X8}. "+((uint)exit switch{
            0x800F081E or 0x80240017=>"This package does not apply to the installed build.",
            0x80070070 or 112=>"Free space on the Windows drive, then try again.",
            _=>"Check the servicing log in Windows\\Logs\\DISM\\dism.log before retrying."
        }));
        return pending?PcUpgrade.Result.RestartToFinish:reachedTarget?PcUpgrade.Result.Installed:PcUpgrade.Result.Recheck;
    }

    internal static async Task<string> StagePackages(string folder,WindowsPcVersion pc,Release release,
        WindowsUpdateDownload.FileMetadata[] reviewed,HttpClient client,Progress status,CancellationToken ct)
    {
        status("Checking the approved packages with Microsoft Update Catalog.");
        var last=Stopwatch.StartNew();
        var packages=await WindowsUpdateDownload.DownloadPackages(folder,pc.Version,release,pc.Architecture,
            message=>status(message),ct,client,(index,total,bytes,size)=>{
                if(last.ElapsedMilliseconds<300&&bytes<size)return;
                last.Restart();
                status($"Package {index} of {total} · {bytes/1048576.0:N1} of {size/1048576.0:N1} MB · checking SHA-256",100.0*bytes/size);
            },reviewed);
        ct.ThrowIfCancellationRequested();
        if(Directory.GetFileSystemEntries(folder).Length!=packages.Length)
            throw new IOException("Windows package details changed during download. Check again.");
        return Path.Combine(folder,packages[^1].File);
    }

    internal static async Task<PcUpgrade.Result> Run(string? kb,int revision,Action<PcUpgrade.Stage> stage,
        Progress status,Func<PcUpgrade.Choice,Task<bool>> approve,CancellationToken ct)
    {
        stage(PcUpgrade.Stage.Version);
        var pc=WindowsPcVersion.Read();
        if(Blocker() is { } reason)throw new IOException(reason);
        if(pc.Version.Build<22000||pc.Architecture is not ("x64" or "arm64"))
            throw new IOException("Standalone packages are available for Windows 11 on x64 and ARM64. Use Windows Update for this PC.");
        var release=(await pc.Check(ct)).LatestCompatible;
        if(!Supported(pc,release))throw new IOException("Microsoft hasn’t published a newer stable cumulative update for this Windows release.");
        if(kb!=null&&(release.KnowledgeBase!=kb||release.Version.Revision!=revision))
            throw new IOException("Windows or the published package changed. Check again before installing.");
        kb=release.KnowledgeBase;
        revision=release.Version.Revision;
        stage(PcUpgrade.Stage.Search);
        status("Finding the exact package and its required checkpoints in Microsoft Update Catalog.");
        using var client=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(45)};
        var files=await WindowsUpdateDownload.Resolve(client,release,pc.Architecture,ct,message=>status(message));
        var title=$"Windows 11 {release.Name} · {kb} · {pc.Version.Build}.{revision} ({pc.Architecture})\nMicrosoft Update Catalog · "+
            (files.Length==1?"One package.":$"{files.Length} packages including required checkpoints.");
        stage(PcUpgrade.Stage.Review);
        if(!await approve(new(title,null,kb,revision)))return PcUpgrade.Result.Cancelled;
        ct.ThrowIfCancellationRequested();
        using var lease=UpdateStorage.ResourceLease("Windows PC servicing",true);
        string root=UpdateStorage.Root(),stageFolder=UpdateStorage.Stage();
        try
        {
            var folder=Path.Combine(stageFolder,"packages");
            stage(PcUpgrade.Stage.Download);
            var target=await StagePackages(folder,pc,release,files,client,status,ct);
            if(WindowsPcVersion.Read()!=pc)throw new IOException("Windows changed during download. Check again.");
            if(Blocker() is { } block)throw new IOException(block);
            ct.ThrowIfCancellationRequested();
            stage(PcUpgrade.Stage.Install);
            ct.ThrowIfCancellationRequested();
            using var process=Process.Start(Command(target))
                ??throw new IOException("Windows servicing could not start.");
            // Never kill active CBS servicing. Drain both streams even when it stops publishing percentages.
            var errors=process.StandardError.ReadToEndAsync();
            while(await process.StandardOutput.ReadLineAsync() is { } line)
            {
                var match=Regex.Match(line,@"(\d{1,3}(?:\.\d+)?)%");
                if(match.Success&&double.TryParse(match.Groups[1].Value,CultureInfo.InvariantCulture,out var pct)&&pct<=100)
                    status($"Windows servicing · {kb} · {pct:0.#}%",pct);
            }
            await process.WaitForExitAsync();
            await errors;
            stage(PcUpgrade.Stage.Verify);
            return Outcome(process.ExitCode,WindowsPcVersion.Read().Version>=release.Version,RestartPending());
        }
        finally{UpdateStorage.DiscardStage(stageFolder,root);}
    }
}
