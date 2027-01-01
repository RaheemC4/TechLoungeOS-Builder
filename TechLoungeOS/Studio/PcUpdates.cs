using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using TechLoungeOS;
using CatalogReport=TechLoungeOS.WindowsReleaseCatalog.VersionReport;

// Only opaque, per-check keys cross the interface boundary. The privileged reviewer
// independently looks up the selected KB or update identity and asks for consent.
internal sealed class PcUpdates(bool test)
{
    private readonly SemaphoreSlim checking=new(1,1);
    private readonly Dictionary<string,(string Id,int Revision)> available=new();
    private WindowsPcVersion? pc;
    private CatalogReport? report;
    private Task<PcUpgrade.Inspection>? scan;
    private static string? Date(DateOnly? date)=>date?.ToString("dd/MM/yyyy",CultureInfo.InvariantCulture);
    private static object Local(WindowsPcVersion os,DateOnly? released=null)=>new{
        name=os.DisplayName,build=$"{os.Version.Build}.{os.Version.Revision}",date=Date(released),
        edition=os.Edition,architecture=os.Architecture,
        freeGb=new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!).AvailableFreeSpace/1_000_000_000
    };

    private string Key(string id,int revision)
    {
        var key=Guid.NewGuid().ToString("N");
        available.Add(key,(id,revision));
        return key;
    }

    internal async Task<object> Handle(string route,string? selection)
    {
        if(route=="local")return Local(WindowsPcVersion.Read());
        if(!await checking.WaitAsync(0))return new{error="An update check is already running."};
        try
        {
            if(route=="latest")return await Latest();
            if(pc==null||WindowsPcVersion.Read()!=pc)return new{error="Windows changed. Check again before continuing."};
            if(route=="offers")return await Offers();
            if(route!="upgrade"||selection==null||!available.TryGetValue(selection,out var item))
                return new{error="This offer has expired. Check again."};
            if(test)return new{opened=false};
            var owner=Desktop.WindowHandle;
            if(owner==0)throw new IOException();
            available.Clear();
            var command=new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory,"WindowsUpdateReview.exe")){
                Verb="runas",UseShellExecute=true,WorkingDirectory=AppContext.BaseDirectory,
                ArgumentList={owner.ToString(CultureInfo.InvariantCulture),item.Id,item.Revision.ToString(CultureInfo.InvariantCulture)}
            };
            try{
                using var review=await Task.Run(()=>Process.Start(command))??throw new IOException();
                await review.WaitForExitAsync();
                return new{opened=review.ExitCode==0};
            }catch(System.ComponentModel.Win32Exception ex)when(ex.NativeErrorCode==1223){return new{cancelled=true};}
        }
        finally{checking.Release();}
    }

    private async Task<object> Latest()
    {
        available.Clear();
        pc=WindowsPcVersion.Read();
        report=null;
        using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(12));
        try{if(pc.Version.Build>=22000)report=await pc.Check(limit.Token);}
        catch(Exception e)when(e is IOException or System.Net.Http.HttpRequestException or OperationCanceledException or System.Text.RegularExpressions.RegexMatchTimeoutException)
        { /* Device discovery works even if the release history cannot be read. */ }
        var latest=report?.LatestCompatible;
        var blocker=PcUpdateRecovery.Blocker();
        var standalone=latest!=null&&blocker==null&&PcUpdateRecovery.Supported(pc,latest)
            ?new{key=Key(latest.KnowledgeBase,latest.Version.Revision),kb=latest.KnowledgeBase,name=latest.Name,
                build=$"{latest.Version.Build}.{latest.Version.Revision}",date=Date(latest.Published)}:null;
        return new{current=Local(pc,report?.Current?.Published),standalone,blocker,
            exact=latest?.Version==pc.Version,published=latest==null?null:$"{latest.Version.Build}.{latest.Version.Revision}"};
    }

    private async Task<object> Offers()
    {
        try
        {
            var current=pc!;
            var catalog=report;
            if(scan==null||scan.IsCompleted)scan=Task.Run(()=>PcUpgrade.Inspect(current,catalog,CancellationToken.None));
            var result=await scan.WaitAsync(TimeSpan.FromSeconds(90));
            if(result.Current!=current)throw new IOException();
            if(result.RestartRequired)available.Clear();
            return new{restart=result.RestartRequired,offers=result.Offers.Select(o=>new{
                title=o.Title,kind=o.Kind,reason=o.Reason,windows=o.IsWindows,name=o.Name,build=o.Build,date=Date(o.Published),
                key=o.Reason==null?Key(o.UpdateId,o.Revision):null
            }).ToArray()};
        }
        catch(TimeoutException){return new{error="Windows Update hasn’t responded in 90 seconds. Its scan may still be running. Check again or try a standalone package if available."};}
        catch(IOException){return new{error="Windows Update didn’t return a complete list for this build. Check again."};}
        catch(COMException error){
            return new{error=(uint)error.HResult is 0x8024002E or 0x80070422?
                "Windows Update is disabled. Check the update policy on this PC.":
                $"Windows Update couldn’t finish the scan (0x{error.HResult:X8})."};
        }
    }
}
