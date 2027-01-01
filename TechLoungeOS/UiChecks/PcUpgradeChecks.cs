using TechLoungeOS;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal static class PcUpgradeChecks
{
    internal static async Task DeclineLiveOffers()
    {
        using var limit=new CancellationTokenSource(TimeSpan.FromMinutes(2));
        void Stage(PcUpgrade.Stage step)
        {
            if(step>=PcUpgrade.Stage.Download)throw new InvalidOperationException("Read-only check ended at review.");
        }
        Task<bool> Decline(PcUpgrade.Choice choice)
        {
            Console.WriteLine("Declined "+choice.Title);
            return Task.FromResult(false);
        }
        var service=await Task.Run(()=>new PcUpgrade().Run(Stage,Decline,limit.Token)).WaitAsync(limit.Token);
        Console.WriteLine("Windows Update result "+service);
        var pc=WindowsPcVersion.Read();
        var release=(await pc.Check(limit.Token)).LatestCompatible;
        if(PcUpdateRecovery.Supported(pc,release)&&PcUpdateRecovery.Blocker()==null)
        {
            var result=await PcUpdateRecovery.Run(release.KnowledgeBase,release.Version.Revision,Stage,(message,_)=>Console.WriteLine(message),Decline,limit.Token);
            if(result!=PcUpgrade.Result.Cancelled)throw new IOException("Standalone approval was not declined.");
            Console.WriteLine("Standalone result "+result);
        }
    }

    internal static async Task ReadCatalog(bool readback)
    {
        var pc=WindowsPcVersion.Read();
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var release=(await pc.Check(timeout.Token)).LatestCompatible;
        Console.WriteLine($"{pc.Version} {pc.Architecture} -> {release.Version} {release.KnowledgeBase} eligible {PcUpdateRecovery.Supported(pc,release)}");
        using var client=new System.Net.Http.HttpClient(new System.Net.Http.HttpClientHandler{AllowAutoRedirect=false});
        var files=await WindowsUpdateDownload.Resolve(client,release,pc.Architecture,timeout.Token);
        foreach(var item in files)Console.WriteLine(item.File+" · "+item.Sha256.Length+" hash digits");
        if(!readback)
        {
            Console.WriteLine("PASS read-only catalogue metadata. No package downloads or servicing.");
            return;
        }
        if(!PcUpdateRecovery.Supported(pc,release))throw new IOException("No eligible stable update for readback.");
        if(PcUpdateRecovery.Blocker() is { } reason)throw new IOException(reason);
        // This opt-in test ends at byte verification. It never launches a servicing process.
        var drive=new DriveInfo(Path.GetPathRoot(Path.GetTempPath())!);
        if(drive.DriveType!=DriveType.Fixed||drive.AvailableFreeSpace<(120L<<30))
            throw new IOException("Readback requires local temporary storage with room for the transfer and 100 GiB free.");
        Policy.RequireUnlinkedPath(Path.GetTempPath());
        Console.WriteLine("Before transfer, free bytes "+drive.AvailableFreeSpace);
        var temp=Directory.CreateTempSubdirectory("Builder-PC-");
        var folder=Path.Combine(temp.FullName,"packages");
        using var limit=new CancellationTokenSource(TimeSpan.FromMinutes(20));
        try
        {
            var last=System.Diagnostics.Stopwatch.StartNew();
            var target=await PcUpdateRecovery.StagePackages(folder,pc,release,files,client,(message,percent)=>{
                if(percent is <0 or >100)throw new IOException("Invalid package percentage.");
                if(last.Elapsed.TotalSeconds<20&&message.StartsWith("Package "))return;
                Console.WriteLine(message);last.Restart();
            },limit.Token);
            if(target!=Path.Combine(folder,files[^1].File))throw new IOException("Unexpected target package.");
            Console.WriteLine("After transfer, free bytes "+drive.AvailableFreeSpace);
            foreach(var file in files)
            {
                await using var stream=File.OpenRead(Path.Combine(folder,file.File));
                var hash=await System.Security.Cryptography.SHA256.HashDataAsync(stream,limit.Token);
                if(Convert.ToHexString(hash)!=file.Sha256)throw new IOException("Readback digest mismatch.");
                Console.WriteLine($"{file.File} · {stream.Length} bytes · SHA-256 {file.Sha256}");
            }
        }
        finally
        {
            Console.WriteLine("Before cleanup, free bytes "+drive.AvailableFreeSpace);
            Policy.RequireUnlinkedPath(folder);
            if(Directory.Exists(folder))
            {
                foreach(var file in files)File.Delete(Path.Combine(folder,file.File));
                Directory.Delete(folder);
            }
            temp.Delete();
            Console.WriteLine("After cleanup, free bytes "+drive.AvailableFreeSpace);
        }
        Console.WriteLine("PASS full catalogue package readback and cleanup. No servicing.");
    }

    internal static void Run(string? evidence=null)
    {
        static void Require(bool value,string message)
        {
            if(!value)throw new IOException(message);
        }
        var pc=new WindowsPcVersion(new Version(10,0,26200,100),"25H2","Professional","x64");
        var release=new WindowsReleaseCatalog.Release("25H2",new Version(10,0,26200,150),new DateOnly(2026,1,1),"GA","KB1234567");
        var report=new WindowsReleaseCatalog.VersionReport(release,null,null,DateTimeOffset.UtcNow);
        var stages=new List<PcUpgrade.Stage>();
        PcUpgrade.Result Check(FakeUpdateAgent agent,bool consent=true,Action? review=null)
        {
            stages.Clear();
            var service=new PcUpgrade(_=>agent,()=>pc,(_,_)=>Task.FromResult(report));
            return service.Run(stages.Add,choice=>{
                Require(choice.Title==agent.Title && choice.UpdateId==agent.UpdateID,"Wrong update for review.");
                review?.Invoke();
                return Task.FromResult(consent);
            },default).GetAwaiter().GetResult();
        }
        var pending=new FakeUpdateAgent{RebootRequired=true};
        var offered=release with{Type="2026-01 B"};
        var published=offered with{Type="2026-01 OOB",Version=new Version(10,0,26200,151),KnowledgeBase="KB1234568"};
        report=WindowsReleaseCatalog.Summarise([offered,published],pc.Version,DateTimeOffset.UtcNow);
        var original=PcUpgrade.Describe("Security Update","a",1,["1234567"],pc,report,false,false,false);
        Require(original.Build=="26200.150"&&report.LatestCompatible.Version==published.Version,"Published update hid the offered update.");
        Require(PcUpgrade.Describe("2026-01 Security Update (KB1234567) (26200.150)","a",1,["1234567"],pc,null,false,false,false).IsWindows,
            "Failed to recognise an offer without the release table.");
        Require(PcUpgrade.Describe("Windows 11, version 26H2","b",1,[],pc,null,false,false,false).Kind=="Feature update",
            "Feature update needs a release-table entry.");
        Require(PcUpdateRecovery.Supported(pc,published)&&PcUpdateRecovery.Supported(pc with{Architecture="arm64"},published)
            &&!PcUpdateRecovery.Supported(pc with{Architecture="x86"},published)
            &&!PcUpdateRecovery.Supported(pc,published with{Type="2026-01 D"})
            &&!PcUpdateRecovery.Supported(pc,published with{Version=pc.Version})
            &&!PcUpdateRecovery.Supported(pc,published with{Version=new Version(10,0,26300,123)})
            &&!PcUpdateRecovery.Supported(pc,published with{Published=DateOnly.MaxValue}),"Unexpected recovery package eligibility.");
        var cmd=PcUpdateRecovery.Command(@"C:\Example folder\test.msu");
        Require(!cmd.UseShellExecute&&cmd.FileName==Path.Combine(Environment.SystemDirectory,"dism.exe")&&cmd.ArgumentList.SequenceEqual(
            new[]{"/Online","/English","/Add-Package",@"/PackagePath:C:\Example folder\test.msu","/PreventPending","/NoRestart"}),"Unexpected servicing options.");
        Require(PcUpdateRecovery.Outcome(0,false,false)==PcUpgrade.Result.Recheck&&
            PcUpdateRecovery.Outcome(0,true,false)==PcUpgrade.Result.Installed&&
            PcUpdateRecovery.Outcome(0,false,true)==PcUpgrade.Result.RestartToFinish&&
            PcUpdateRecovery.Outcome(3010,false,false)==PcUpgrade.Result.RestartToFinish,"Unexpected servicing outcome.");
        try{PcUpdateRecovery.Outcome(unchecked((int)0x800F081E),true,false);throw new InvalidOperationException("Ignoring servicing failure.");}
        catch(IOException e){Require(e.Message.Contains("800F081E"),"Missing servicing diagnostic.");}
        var driver=new FakeUpdateAgent{Type=2,Title="Example driver"};
        Require(Check(driver)==PcUpgrade.Result.NotOffered,"Driver became the main Windows offer.");
        var optional=new PcUpgrade(_=>driver,()=>pc,(_,_)=>Task.FromResult(report));
        var declined=optional.Run(_=>{},c=>Task.FromResult(false),default,x=>Task.FromResult(x.Offers.SingleOrDefault(o=>o.Kind=="Driver"))).GetAwaiter().GetResult();
        Require(declined==PcUpgrade.Result.Cancelled&&!driver.IsDownloaded&&driver.Installations==0,"Optional driver not separately reviewed.");
        Require(Check(new FakeUpdateAgent{IsBeta=true})==PcUpgrade.Result.NotOffered,"Beta offered by default.");
        Require(Check(pending)==PcUpgrade.Result.RestartFirst && pending.Searches==0,"Searched with pending restart.");
        using(var resume=new ManualResetEventSlim(false))
        {
            var slow=new FakeUpdateAgent{BeforeSearch=()=>resume.Wait(TimeSpan.FromSeconds(5))};
            var scan=new PcUpgrade(_=>slow,()=>pc,(_,_)=>Task.FromResult(report)){ReviewScanTimeout=TimeSpan.FromMilliseconds(300)};
            try
            {
                foreach(var message in new[]{"hasn’t responded","previous scan"})
                {
                    try
                    {
                        scan.Run(_=>{},_=>throw new InvalidOperationException("Unexpected approval."),default).GetAwaiter().GetResult();
                        throw new InvalidOperationException("Hung search had no deadline.");
                    }
                    catch(IOException ex){Require(ex.Message.Contains(message),"Wrong scan timeout status.");}
                }
                Require(slow.Searches==1&&slow.Installations==0&&!slow.IsDownloaded,"A second scan or an update followed a timeout.");
            }
            finally{resume.Set();}
        }
        var cancelled=new FakeUpdateAgent{EulaAccepted=false};
        Require(Check(cancelled,false)==PcUpgrade.Result.Cancelled && !cancelled.EulaAccepted &&
            cancelled.Installations==0 && !cancelled.IsDownloaded,"Decline changed the PC.");
        foreach(var agent in new[]{new FakeUpdateAgent{Title="Windows Preview"},new FakeUpdateAgent{IsHidden=true},
            new FakeUpdateAgent{CanRequestUserInput=true},new FakeUpdateAgent{Article="9876543"}})
            Require(Check(agent)==PcUpgrade.Result.NotOffered && agent.Installations==0 && !stages.Contains(PcUpgrade.Stage.Review),"Unrelated update offered.");
        var changed=new FakeUpdateAgent();
        try{Check(changed,true,()=>changed.RevisionNumber++);throw new InvalidOperationException("Accepted a changed update.");}
        catch(IOException){Require(!changed.IsDownloaded && changed.Installations==0,"Downloaded a changed update.");}
        var failed=new FakeUpdateAgent{DownloadResult=3};
        try{Check(failed);throw new InvalidOperationException("Accepted a partial download.");}
        catch(IOException){Require(failed.Installations==0 && stages.Contains(PcUpgrade.Stage.Download),"Unexpected download failure.");}
        var approved=new FakeUpdateAgent{EulaAccepted=false};
        Require(Check(approved)==PcUpgrade.Result.RestartToFinish && approved.EulaAccepted && approved.IsDownloaded &&
            approved.Installations==1 && stages.SequenceEqual(Enum.GetValues<PcUpgrade.Stage>()),"Approved update did not complete all stages once.");
        var reviewAgent=new FakeUpdateAgent();
        var mock=new PcUpgrade(_=>reviewAgent,()=>pc,(_,_)=>Task.FromResult(report));
        var owner=new System.Windows.Window{WindowStartupLocation=System.Windows.WindowStartupLocation.Manual,Left=-10000,Top=-10000,
            ShowActivated=false,ShowInTaskbar=false,Width=400,Height=400};
        owner.Show();
        var prompt=new PcUpgradeWindow(mock,reviewAgent.UpdateID,1){Owner=owner,ShowInTaskbar=false,ShowActivated=false,
            WindowStartupLocation=System.Windows.WindowStartupLocation.CenterOwner};
        try
        {
            prompt.Show();
            async Task WaitForReview()
            {
                var button=(System.Windows.Controls.Button)prompt.FindName("Proceed");
                while(!button.IsVisible||button.Content?.ToString()!="Install update")await Task.Delay(30);
            }
            WindowsImageUpdateUiChecks.Wait(WaitForReview());
            Require(prompt.Owner==owner&&!prompt.ShowInTaskbar&&!reviewAgent.IsDownloaded,"Unexpected review state.");
            prompt.Close();
            Require(reviewAgent.Installations==0,"Closing review installed an update.");
            foreach(var scenario in new[]{"cancel","cleanup failure","install"})
                CheckPackageWindow(owner,mock,scenario,evidence);
        }
        finally{owner.Close();}
        Console.WriteLine("PASS owned review, simulated approval, optional driver, superseding release, fallback, stale revision, partial download and restart. No servicing calls.");
        Console.WriteLine("PASS simulated cancel during transfer, held cleanup, failed cleanup and blocked close during installation.");
    }

    private static void CheckPackageWindow(Window owner,PcUpgrade mock,string scenario,string? evidence)
    {
        var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopped=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<PcUpgrade.Result> Simulate(string? kb,int revision,Action<PcUpgrade.Stage> stage,
            PcUpdateRecovery.Progress status,Func<PcUpgrade.Choice,Task<bool>> approve,CancellationToken ct)
        {
            stage(PcUpgrade.Stage.Review);
            if(!await approve(new("Windows cumulative update",null,kb!,revision)))return PcUpgrade.Result.Cancelled;
            stage(PcUpgrade.Stage.Download);
            status("Package 2 of 2 · 1,137.1 of 4,548.4 MB · checking SHA-256",25);
            if(scenario=="install")
            {
                stage(PcUpgrade.Stage.Install);
                status("Windows servicing · "+kb+" · 50%",50);
                await release.Task;
                ct.ThrowIfCancellationRequested();
                stage(PcUpgrade.Stage.Verify);
                return PcUpgrade.Result.RestartToFinish;
            }
            using var registration=ct.Register(()=>stopped.TrySetResult());
            await stopped.Task;
            status("Late progress");
            await release.Task;
            if(scenario=="cleanup failure")throw new IOException("Simulated cleanup error.");
            ct.ThrowIfCancellationRequested();
            throw new InvalidOperationException("Cancellation was lost.");
        }
        var window=new PcUpgradeWindow(mock,"KB1234567",150,Simulate){Owner=owner,ShowInTaskbar=false,
            ShowActivated=false,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var proceed=(Button)window.FindName("Proceed");
        var leave=(Button)window.FindName("Leave");
        var progress=(ProgressBar)window.FindName("Motion");
        string Text(string name)=>((TextBlock)window.FindName(name)).Text;
        void Capture(string name)
        {
            if(evidence==null)return;
            Directory.CreateDirectory(evidence);
            WindowsImageUpdateUiChecks.Wait(Task.Delay(270));
            window.UpdateLayout();
            var image=new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth),(int)Math.Ceiling(window.ActualHeight),96,96,PixelFormats.Pbgra32);
            image.Render(window);
            var png=new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(image));
            using var stream=File.Create(Path.Combine(evidence,name+".png"));
            png.Save(stream);
        }
        async Task Until(Func<bool> ready)
        {
            while(!ready())await Task.Delay(20);
        }
        try
        {
            window.Show();
            WindowsImageUpdateUiChecks.Wait(Until(()=>proceed.IsVisible&&proceed.Content?.ToString()=="Install update"));
            proceed.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(scenario=="install")
            {
                WindowsImageUpdateUiChecks.Wait(Until(()=>Text("Headline")=="Install"&&!progress.IsIndeterminate&&progress.Value==progress.Maximum/2));
                Capture("install");
                window.Close();
                if(!window.IsVisible||leave.IsEnabled||!Text("Notes").Contains("Do not force close"))
                    throw new IOException("Installation could be interrupted.");
                release.SetResult();
                WindowsImageUpdateUiChecks.Wait(Until(()=>leave.IsEnabled&&Text("Headline").Contains("Restart to finish")));
            }
            else
            {
                WindowsImageUpdateUiChecks.Wait(Until(()=>Text("Headline")=="Download"&&!progress.IsIndeterminate&&progress.Value==progress.Maximum/4));
                if(!leave.IsEnabled||leave.Content?.ToString()!="Cancel download")throw new IOException("Missing cancellation action.");
                if(scenario=="cancel")Capture("download");
                leave.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                WindowsImageUpdateUiChecks.Wait(stopped.Task);
                window.Close();
                if(!window.IsVisible||leave.IsEnabled||Text("Headline")!="Cancelling download"||!Text("Detail").Contains("removing"))
                    throw new IOException("Window left the download before cleanup finished.");
                if(scenario=="cancel")Capture("cancel");
                release.SetResult();
                if(scenario=="cancel")WindowsImageUpdateUiChecks.Wait(Until(()=>!window.IsVisible));
                else WindowsImageUpdateUiChecks.Wait(Until(()=>leave.IsEnabled&&Text("Detail").Contains("Simulated cleanup error")));
            }
        }
        finally
        {
            release.TrySetResult();
            if(window.IsVisible)window.Close();
        }
    }
}

// Public so the production dynamic COM call sites can bind to this inert fixture.
public sealed class FakeUpdateAgent
{
    public sealed record Articles(string Number)
    {
        public int Count=>1;
        public string Item(int index)=>index==0?Number:throw new ArgumentOutOfRangeException(nameof(index));
    }
    public int Searches {get;private set;}
    public Action? BeforeSearch {get;init;}
    public int Installations {get;private set;}
    public string Article {get;init;}="1234567";
    public Articles KBArticleIDs=>new(Article);
    public string Title {get;init;}="Windows 11 cumulative update";
    public string UpdateID=>"mock-update";
    public int RevisionNumber {get;set;}=1;
    public bool RebootRequired {get;set;}
    public bool IsInstalled=>false;
    public int Type {get;init;}=1;
    public bool IsBeta {get;init;}
    public bool IsHidden {get;init;}
    public bool IsBusy=>false;
    public bool RebootRequiredBeforeInstallation=>false;
    public bool CanRequestUserInput {get;init;}
    public bool Online {get;set;}
    public string? ClientApplicationID {get;set;}
    public bool AllowSourcePrompts {get;set;}
    public bool ForceQuiet {get;set;}
    public bool IsDownloaded {get;private set;}
    public bool EulaAccepted {get;set;}=true;
    public string EulaText=>"Example terms";
    public void AcceptEula()=>EulaAccepted=true;
    public int Count=>1;
    public int ResultCode {get;private set;}=2;
    public int DownloadResult {get;init;}=2;
    public int HResult=>ResultCode==2?0:unchecked((int)0x80240022);
    public FakeUpdateAgent Identity=>this;
    public FakeUpdateAgent InstallationBehavior=>this;
    public FakeUpdateAgent Updates {get;set;}
    public FakeUpdateAgent()=>Updates=this;
    public FakeUpdateAgent Item(int index)=>index==0?this:throw new ArgumentOutOfRangeException(nameof(index));
    public FakeUpdateAgent GetUpdateResult(int i)=>Item(i);
    public FakeUpdateAgent CreateUpdateSearcher()=>this;
    public FakeUpdateAgent CreateUpdateInstaller()=>this;
    public FakeUpdateAgent CreateUpdateDownloader()=>this;
    public FakeUpdateAgent Search(string criteria){Searches++;BeforeSearch?.Invoke();return this;}
    public void Add(object item){if(item!=this)throw new InvalidOperationException();}
    public FakeUpdateAgent Download(){ResultCode=DownloadResult;IsDownloaded=ResultCode==2;return this;}
    public FakeUpdateAgent Install(){Installations++;RebootRequired=true;return this;}
}
