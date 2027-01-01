using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Report = TechLoungeOS.WindowsReleaseCatalog.VersionReport;

namespace TechLoungeOS;

// Windows makes the final applicability decision. A publication date alone is never permission to install.
public sealed class PcUpgrade
{
    internal enum Stage { Version, Search, Review, Download, Install, Verify }
    internal enum Result { Current, NotOffered, RestartFirst, RestartToFinish, Installed, Recheck, Cancelled }
    internal record Choice(string Title,string? Terms,string UpdateId,int Revision);
    public sealed record Offer(string Title,string UpdateId,int Revision,string Kind,string? Reason,
        string? Name=null,string? Build=null,DateOnly? Published=null)
    {
        public bool IsWindows=>Kind is "Windows" or "Feature update";
    }
    public sealed record Inspection(WindowsPcVersion Current,Report? Releases,bool RestartRequired,Offer[] Offers);
    private sealed record SearchResult(Inspection Summary,object? Session,Dictionary<Offer,object> Items);
    private readonly Func<string,object> create;
    private readonly Func<WindowsPcVersion> read;
    private readonly Func<WindowsPcVersion,CancellationToken,Task<Report>> releases;
    internal TimeSpan ReviewScanTimeout {get;init;}=TimeSpan.FromSeconds(90);
    private Task<object>? pendingScan;

    internal PcUpgrade() : this(
        name=>Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update."+name,true)!)!,
        WindowsPcVersion.Read,(pc,ct)=>pc.Check(ct)) { }

    internal PcUpgrade(Func<string,object> create,Func<WindowsPcVersion> read,Func<WindowsPcVersion,CancellationToken,Task<Report>> releases)
        =>(this.create,this.read,this.releases)=(create,read,releases);

    internal static Offer Describe(string title,string id,int revision,string[] articles,WindowsPcVersion pc,
        Report? report,bool driver,bool interactive,bool beta)
    {
        const RegexOptions flags=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
        var preview=beta||Regex.IsMatch(title,@"\b(Preview|Insider|Beta|Canary)\b",flags);
        string? reason=preview?"Preview update. Use Windows Update to opt in.":
            interactive?"This update needs an interactive installer. Use Windows Update.":null;
        var other=new Offer(title,id,revision,driver?"Driver":"Software",reason);
        if(driver||preview||Regex.IsMatch(title,@"\bDriver\b",flags))return other;
        // Match any supported stable release actually offered on this branch, independent of rollout order.
        if(report!=null)
        {
            var release=report.StableUpdates.Prepend(report.LatestCompatible)
                .FirstOrDefault(r=>r.Version.Build==pc.Version.Build&&r.Version>pc.Version&&r.KnowledgeBase.StartsWith("KB",StringComparison.Ordinal)
                    &&articles.Contains(r.KnowledgeBase[2..]));
            if(release!=null)return other with{Kind="Windows",Name=release.Name,Build=$"{release.Version.Build}.{release.Version.Revision}",Published=release.Published};
            if(report.Upgrade is { } upgrade&&upgrade.Target.Version>pc.Version&&
               articles.Contains(WindowsUpgradeRules.Get(upgrade.RuleId).KnowledgeBase[2..]))
                return other with{Kind="Feature update",Name=upgrade.Target.Name};
        }
        // Release history is descriptive. Windows Update can be ahead of it, or offer a newer feature version.
        var feature=Regex.Match(title,@"^(?:Feature update to )?Windows (?:1[0-9]),? (?:version )?(\d{2}H[12])\b",flags);
        if(feature.Success)return other with{Kind="Feature update",Name=feature.Groups[1].Value};
        var build=Regex.Match(title,@"\((\d{5,6})\.(\d{1,8})\)\s*$",flags);
        if(build.Success&&int.Parse(build.Groups[1].Value)==pc.Version.Build&&int.Parse(build.Groups[2].Value)>pc.Version.Revision
            &&articles.Length>0&&Regex.IsMatch(title,@"\b(Security|Cumulative) Update\b",flags)&&!title.Contains(".NET",StringComparison.OrdinalIgnoreCase))
            return other with{Kind="Windows",Name=pc.DisplayName,Build=build.Value.Trim().Trim('(',')')};
        return other;
    }

    private static IEnumerable<string> Articles(object source)
    {
        dynamic ids=source;
        for(int i=0;i<ids.Count;i++)yield return (string)ids.Item(i);
    }

    private static void RequireSuccess(object result,Stage stage)
    {
        // OperationResultCode.orcSucceededWithErrors must not be reported as success.
        dynamic op=result;
        if(stage==Stage.Search)
        {
            if((int)op.ResultCode!=2)throw new IOException("Windows Update returned an incomplete scan. Check again.");
            return;
        }
        dynamic item=op.GetUpdateResult(0);
        if((int)op.ResultCode==2&&(int)item.ResultCode==2)return;
        var action=stage==Stage.Download?"download":"installation";
        var code=(int)item.HResult;
        throw new IOException($"Windows couldn’t confirm the {action}"+(code==0?".":$" (0x{code:X8}).")+
            (stage==Stage.Download?" Check your connection or try the standalone package if available.":
             " Check Windows Update history before retrying."));
    }

    private static async Task<object> Retry(Func<object> action,CancellationToken ct)
    {
        try{return action();}
        catch(COMException ex)when((uint)ex.HResult is 0x80072EE2 or 0x8024401C or 0x80244022)
        {
            await Task.Delay(1500,ct).ConfigureAwait(false);
            return action();
        }
    }

    public static async Task<Inspection> Inspect(WindowsPcVersion pc,Report? report,CancellationToken ct)
        =>(await new PcUpgrade().Search(_=>{},ct,(pc,report)).ConfigureAwait(false)).Summary;

    // The device scan is synchronous COM. Limit the review's wait without interrupting
    // Windows itself. Only the read-only search may outlive a timeout, never approval.
    private async Task<object> ReviewScan(Func<object> search,CancellationToken ct)
    {
        if(pendingScan is {IsCompleted:false})
            throw new IOException("Windows Update is still finishing the previous scan. Try the standalone package if available.");
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(ct);
        var token=limit.Token;
        pendingScan=Task.Run(()=>Retry(search,token),token);
        try{return await pendingScan.WaitAsync(ReviewScanTimeout,ct).ConfigureAwait(false);}
        catch(TimeoutException)
        {
            limit.Cancel();
            throw new IOException($"Windows Update hasn’t responded in {ReviewScanTimeout.TotalSeconds:0} seconds. The scan may still be running. Nothing was installed. Try the standalone package if available.");
        }
    }

    private async Task<SearchResult> Search(Action<Stage> stage,CancellationToken ct,(WindowsPcVersion Pc,Report? Report)? known=null)
    {
        stage(Stage.Version);
        var pc=read();
        dynamic system=create("SystemInfo");
        if(system.RebootRequired)return new(new(pc,null,true,[]),null,[]);
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(12));
        if(known.HasValue&&known.Value.Pc!=pc)throw new IOException("Windows changed during the check. Check again.");
        Report? report=known?.Report;
        try{if(!known.HasValue&&pc.Version.Build>=22000)report=await releases(pc,limit.Token).ConfigureAwait(false);}
        catch(Exception ex)when(ex is IOException or System.Net.Http.HttpRequestException or OperationCanceledException or RegexMatchTimeoutException)
        {
            // Never let an unavailable Windows 11 publication table block the device's own update service.
        }
        ct.ThrowIfCancellationRequested();
        stage(Stage.Search);
        dynamic session=create("Session");
        session.ClientApplicationID="TechLoungeOS Builder";
        dynamic searcher=session.CreateUpdateSearcher();
        searcher.Online=true;
        object Find()=>searcher.Search("IsInstalled=0 and IsHidden=0");
        // The preview host already bounds and shares its own discovery task.
        dynamic found=await (known.HasValue?Retry(Find,ct):ReviewScan(Find,ct)).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        RequireSuccess((object)found,Stage.Search);
        var items=new Dictionary<Offer,object>();
        for(int i=0;i<found.Updates.Count;i++)
        {
            dynamic item=found.Updates.Item(i);
            if(item.IsInstalled||item.IsHidden)continue;
            var offer=Describe((string)item.Title,(string)item.Identity.UpdateID,(int)item.Identity.RevisionNumber,
                Articles((object)item.KBArticleIDs).ToArray(),pc,report,(int)item.Type==2,
                (bool)item.InstallationBehavior.CanRequestUserInput,(bool)item.IsBeta);
            items.Add(offer,(object)item);
        }
        if(read()!=pc)throw new IOException("Windows changed during the check. Check again.");
        if(system.RebootRequired)return new(new(pc,report,true,[]),null,[]);
        var offers=items.Keys.OrderBy(o=>o.Reason!=null).ThenBy(o=>o.Kind switch{"Feature update"=>0,"Windows"=>1,"Software"=>2,_=>3})
            .ThenByDescending(o=>Version.TryParse(o.Build,out var v)?v:null).ThenBy(o=>o.Title).ToArray();
        return new(new(pc,report,false,offers),(object)session,items);
    }

    internal async Task<Result> Run(Action<Stage> stage,Func<Choice,Task<bool>> approve,CancellationToken ct,
        Func<Inspection,Task<Offer?>>? select=null)
    {
        var search=await Search(stage,ct).ConfigureAwait(false);
        var inspection=search.Summary;
        if(inspection.RestartRequired)return Result.RestartFirst;
        var pc=inspection.Current;
        var selected=select==null?inspection.Offers.FirstOrDefault(o=>o.IsWindows&&o.Reason==null):await select(inspection).ConfigureAwait(false);
        if(selected==null)return inspection.Offers.Length==0&&inspection.Releases is {Upgrade:null} report&&pc.Version>=report.LatestCompatible.Version
            ?Result.Current:Result.NotOffered;
        if(selected.Reason!=null||!search.Items.TryGetValue(selected,out var raw))return Result.NotOffered;
        ct.ThrowIfCancellationRequested();
        dynamic update=raw;
        dynamic system=create("SystemInfo");
        dynamic session=search.Session!;
        dynamic installer=session.CreateUpdateInstaller();
        bool Restart()=>system.RebootRequired || installer.RebootRequiredBeforeInstallation;
        if(Restart())return Result.RestartFirst;
        if(installer.IsBusy)throw new IOException("Windows is installing another update. Let it finish, then check again.");
        string? terms=update.EulaAccepted?null:(string)update.EulaText;
        if(terms!=null && string.IsNullOrWhiteSpace(terms))return Result.NotOffered;
        var choice=new Choice(selected.Title,terms,selected.UpdateId,selected.Revision);
        stage(Stage.Review);
        if(!await approve(choice).ConfigureAwait(false))return Result.Cancelled;
        void CheckChoice()
        {
            ct.ThrowIfCancellationRequested();
            if(read()!=pc || update.IsInstalled || update.IsHidden || installer.IsBusy || update.IsBeta ||
               update.InstallationBehavior.CanRequestUserInput || (string)update.Title!=choice.Title ||
               (string)update.Identity.UpdateID!=choice.UpdateId || (int)update.Identity.RevisionNumber!=choice.Revision)
                throw new IOException("Windows changed during the check. Check again to review the new update.");
        }
        CheckChoice();
        if(Restart())return Result.RestartFirst;
        if(terms!=null)update.AcceptEula();
        dynamic collection=create("UpdateColl");
        collection.Add(update);
        if(!update.IsDownloaded)
        {
            stage(Stage.Download);
            dynamic downloader=session.CreateUpdateDownloader();
            downloader.Updates=collection;
            RequireSuccess(await Retry(()=>downloader.Download(),ct).ConfigureAwait(false),Stage.Download);
            if(!update.IsDownloaded)throw new IOException("The download hasn’t finished. Check your connection and try again.");
        }
        CheckChoice();
        if(Restart())return Result.RestartFirst;
        stage(Stage.Install);
        installer.Updates=collection;
        installer.AllowSourcePrompts=false;
        installer.ForceQuiet=true;
        // Installation is never repeated on an ambiguous outcome. Builder never initiates a reboot.
        dynamic installed=installer.Install();
        RequireSuccess((object)installed,Stage.Install);
        stage(Stage.Verify);
        if(installed.RebootRequired || system.RebootRequired)return Result.RestartToFinish;
        return update.IsInstalled||read().Version>pc.Version ? Result.Installed : Result.Recheck;
    }
}
