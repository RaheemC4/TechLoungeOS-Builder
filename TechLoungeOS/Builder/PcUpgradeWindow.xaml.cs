using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace TechLoungeOS;

internal partial class PcUpgradeWindow : Window
{
    internal delegate Task<PcUpgrade.Result> PackageOperation(string? kb,int revision,Action<PcUpgrade.Stage> stage,
        PcUpdateRecovery.Progress status,Func<PcUpgrade.Choice,Task<bool>> approve,CancellationToken ct);
    private readonly PackageOperation runPackage;
    private readonly CancellationTokenSource lifetime=new();
    private readonly Stopwatch elapsed=new();
    private readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromSeconds(1)};
    private readonly PcUpgrade service;
    private readonly string? requested;
    private readonly int revision;
    private bool useCatalog;
    private bool standalone=>useCatalog||requested?.StartsWith("KB",StringComparison.Ordinal)==true;
    private readonly Stopwatch lastReport=new();
    private PcUpgrade.Stage active;
    private TaskCompletionSource<PcUpgrade.Offer?>? selection;
    private TaskCompletionSource<bool>? review;
    private bool installing;
    private bool closed;
    private static readonly string[] Steps=["Read Windows version","Check compatibility","Review the update","Download","Install","Confirm the result"];

    internal PcUpgradeWindow():this(new PcUpgrade()){}
    internal PcUpgradeWindow(PcUpgrade service,string? requested=null,int revision=0,PackageOperation? package=null)
    {
        this.service=service;
        runPackage=package??PcUpdateRecovery.Run;
        this.requested=requested;this.revision=revision;
        InitializeComponent();
        if(SystemParameters.HighContrast)
        {
            Motion.SetResourceReference(Control.BackgroundProperty,"Canvas");
            Motion.SetResourceReference(Control.ForegroundProperty,"Accent");
        }
        MaxHeight=SystemParameters.WorkArea.Height-6;MaxWidth=SystemParameters.WorkArea.Width-6;
        timer.Tick+=(_,_)=>{
            Elapsed.Text="Elapsed  "+elapsed.Elapsed.ToString(@"hh\:mm\:ss");
            if(!lifetime.IsCancellationRequested&&active!=PcUpgrade.Stage.Review && lastReport.Elapsed.TotalSeconds>=10)
                Waiting.Text=$@"Last progress report {lastReport.Elapsed:hh\:mm\:ss} ago. "+(active switch{
                    PcUpgrade.Stage.Install=>"Windows can pause here while applying packages.",
                    PcUpgrade.Stage.Search when !standalone=>"Builder waits up to 90 seconds for Windows Update. You can close this check safely.",
                    _=>"The request is still open. Waiting for a response."
                });
        };
        Closing+=(_,e)=>{
            if(installing){e.Cancel=true;return;}
            if(!standalone||active!=PcUpgrade.Stage.Download||!timer.IsEnabled)return;
            // This can be the last window in the process. Let the worker dispose its
            // streams and discard the private package folder before allowing shutdown.
            e.Cancel=true;
            if(lifetime.IsCancellationRequested)return;
            Leave.IsEnabled=false;
            Headline.Text="Cancelling download";
            Motion.IsIndeterminate=SystemParameters.ClientAreaAnimation;
            Detail.Text="Stopping the transfer and removing temporary files.";
            Notes.Text="Keep Builder open until cleanup finishes. Installation hasn’t started.";
            Waiting.Text="";
            lifetime.Cancel();
        };
        Closed+=(_,_)=>{closed=true;timer.Stop();selection?.TrySetResult(null);review?.TrySetResult(false);lifetime.Cancel();};
        Choices.SelectionChanged+=(_,_)=>{
            if(Choices.SelectedItem is not PcUpgrade.Offer selected)return;
            Detail.Text=selected.Reason??selected.Title;
            Proceed.IsEnabled=selected.Reason==null;
        };
        Accept.Checked+=(_,_)=>Proceed.IsEnabled=true;
        Accept.Unchecked+=(_,_)=>Proceed.IsEnabled=false;
        ContentRendered+=Start;
    }

    private async void Start(object? sender,EventArgs e)
    {
        ContentRendered-=Start;
        await Check();
    }
    private async Task Check()
    {
        Proceed.Visibility=Recovery.Visibility=Visibility.Collapsed;
        active=PcUpgrade.Stage.Version;
        var animate=SystemParameters.ClientAreaAnimation;
        async Task FinishCheckMotion()
        {
            var remaining=TimeSpan.FromMilliseconds(1100)-elapsed.Elapsed;
            if(animate&&!closed&&remaining>TimeSpan.Zero)await Task.Delay(remaining);
        }
        Notes.Text="You can close this check safely. Nothing installs until you confirm.";
        Elapsed.Text="Elapsed  00:00:00";Waiting.Text="";
        elapsed.Restart();lastReport.Restart();timer.Start();
        try
        {
            var token=lifetime.Token;
            void Stage(PcUpgrade.Stage stage)=>Dispatcher.Invoke(()=>{
                token.ThrowIfCancellationRequested();
                ShowStage(stage);
            });
            async Task<bool> Approve(PcUpgrade.Choice choice)
            {
                await FinishCheckMotion();
                token.ThrowIfCancellationRequested();
                return await Dispatcher.Invoke(()=>Review(choice));
            }
            void Status(string detail,double? percent)=>Dispatcher.Invoke(()=>{
                if(token.IsCancellationRequested)return;
                Detail.Text=detail;
                Motion.IsIndeterminate=percent==null&&animate;
                Motion.Value=percent??100.0*(int)active/Steps.Length;
                lastReport.Restart();
                Waiting.Text="";
            });
            var result=await Task.Run(async ()=>{
                if(!standalone)
                {
                    var response=await service.Run(Stage,Approve,token,async scan=>{
                        await FinishCheckMotion();
                        token.ThrowIfCancellationRequested();
                        return await Dispatcher.Invoke(()=>SelectOffer(scan));
                    });
                    if(!useCatalog)return response;
                }
                token.ThrowIfCancellationRequested();
                return await runPackage(requested,revision,Stage,Status,Approve,token);
            },token);
            await FinishCheckMotion();
            if(closed)return;
            (Headline.Text,Detail.Text)=result switch
            {
                PcUpgrade.Result.Current=>("You’re up to date","No newer supported build is available."),
                PcUpgrade.Result.RestartFirst=>("Ready to continue after a restart","Windows needs to finish an earlier update. Save your work, restart and check again."),
                PcUpgrade.Result.RestartToFinish=>("Update installed · Restart to finish","Save your work and restart when you’re ready. Windows will finish applying the update during restart."),
                PcUpgrade.Result.Installed=>("Update installed","Check again for any further updates."),
                PcUpgrade.Result.Recheck=>("Check the update status","Windows hasn’t confirmed the result. Check again before trying another installation."),
                PcUpgrade.Result.Cancelled=>("No changes made","You can close this window."),
                _=>("No update offered",requested==null?"Windows Update didn’t offer an applicable update. You can check Microsoft Update Catalog for a standalone package.":"This offer has changed. Close this review and check again in Builder.")
            };
            Finish(requested==null&&result is PcUpgrade.Result.NotOffered or PcUpgrade.Result.Installed);
            if(requested==null&&result==PcUpgrade.Result.NotOffered)Recovery.Visibility=Visibility.Visible;
        }
        catch(OperationCanceledException)when(!closed&&lifetime.IsCancellationRequested)
        {
            timer.Stop();
            Close();
        }
        catch(Exception ex)when(!closed)
        {
            if(lifetime.IsCancellationRequested)
            {
                Headline.Text="Download stopped";
                Detail.Text="Installation didn’t start. Builder couldn’t confirm cleanup of temporary files. "+ex.Message;
                Finish(false);
                return;
            }
            await FinishCheckMotion();
            if(closed)return;
            Headline.Text=active switch{
                PcUpgrade.Stage.Download=>"Download interrupted",
                PcUpgrade.Stage.Install or PcUpgrade.Stage.Verify=>"Installation not confirmed",
                _=>"Couldn’t complete the check"
            };
            Detail.Text=ex switch
            {
                COMException com when (uint)com.HResult is 0x80070070=>"Free space on the Windows drive, then check again.",
                COMException com when (uint)com.HResult is 0x8024002E or 0x80070422=>"Windows Update is turned off. Check with the person who manages this PC.",
                OperationCanceledException or System.Net.Http.HttpRequestException=>"Microsoft stopped responding during "+Steps[(int)active].ToLowerInvariant()+". Check your connection, then try again.",
                IOException io=>io.Message,
                _=>$"Windows returned 0x{ex.HResult:X8} during {Steps[(int)active].ToLowerInvariant()}. Check the update history before trying again."
            };
            Finish(requested==null||!installing);
            if(requested==null&&!standalone&&active is PcUpgrade.Stage.Version or PcUpgrade.Stage.Search or PcUpgrade.Stage.Download)
                Recovery.Visibility=Visibility.Visible;
        }
        catch(Exception)when(closed){ /* The user closed the read-only check. */ }
        finally{timer.Stop();elapsed.Stop();installing=false;}
    }

    private void ShowStage(PcUpgrade.Stage stage)
    {
        if(closed)return;
        active=stage;lastReport.Restart();Waiting.Text="";
        if(stage==PcUpgrade.Stage.Install||stage==PcUpgrade.Stage.Verify){
            installing=true;Leave.Content="Close";Leave.IsEnabled=false;
            Notes.Text="Do not force close Builder, shut down or restart while Windows applies this update. Builder won’t restart your PC.";
        }
        var index=(int)stage;
        Headline.Text=Steps[index];
        Detail.Text=stage switch
        {
            PcUpgrade.Stage.Version=>"Checking Microsoft’s latest release information.",
            PcUpgrade.Stage.Search=>"Asking Windows which updates this PC can install. This can take a few minutes.",
            PcUpgrade.Stage.Download=>"Windows is downloading the approved update.",
            PcUpgrade.Stage.Install=>"Keep your PC connected to power while Windows installs the update.",
            PcUpgrade.Stage.Verify=>"Checking whether Windows needs a restart.",
            _=>""
        };
        Motion.Visibility=Visibility.Visible;
        Motion.Value=100.0*index/Steps.Length;Motion.IsIndeterminate=SystemParameters.ClientAreaAnimation&&stage!=PcUpgrade.Stage.Review;
        Checklist.Children.Clear();
        for(int i=0;i<Steps.Length;i++)
        {
            var item=new TextBlock{Text=(i<index?"✓   ":i==index?"●   ":"○   ")+Steps[i],
                Margin=new Thickness(0,3,0,3),Opacity=i>index?.7:1,FontWeight=i==index?FontWeights.SemiBold:FontWeights.Normal};
            if(i==index&&SystemParameters.ClientAreaAnimation)item.BeginAnimation(OpacityProperty,new DoubleAnimation(.45,1,TimeSpan.FromMilliseconds(220)));
            Checklist.Children.Add(item);
        }
    }

    private Task<PcUpgrade.Offer?> SelectOffer(PcUpgrade.Inspection scan)
    {
        if(closed||scan.Offers.Length==0)return Task.FromResult<PcUpgrade.Offer?>(null);
        if(requested!=null)return Task.FromResult(scan.Offers.SingleOrDefault(o=>o.UpdateId==requested&&o.Revision==revision&&o.Reason==null));
        selection=new(TaskCreationOptions.RunContinuationsAsynchronously);
        active=PcUpgrade.Stage.Review;Waiting.Text="";Motion.Visibility=Visibility.Collapsed;
        Headline.Text="Choose an update to review";
        if(scan.Releases?.LatestCompatible is { } latest&&PcUpdateRecovery.Supported(scan.Current,latest))
            Recovery.Visibility=Visibility.Visible;
        Choices.ItemsSource=scan.Offers;Choices.Visibility=Visibility.Visible;Choices.SelectedIndex=0;
        Proceed.Content="Review update";Proceed.Visibility=Visibility.Visible;
        return selection.Task;
    }

    private Task<bool> Review(PcUpgrade.Choice choice)
    {
        if(closed)return Task.FromResult(false);
        review=new(TaskCreationOptions.RunContinuationsAsynchronously);
        Detail.Text=choice.Title;
        Notes.Text="Save your work and back up important files. Windows may restore removed apps or change settings on modified installations. Builder won’t restart your PC.";
        if(choice.Terms!=null)
        {
            Licence.Text=choice.Terms;Accept.IsChecked=false;
            Licence.Visibility=Accept.Visibility=Visibility.Visible;
        }
        Proceed.IsEnabled=choice.Terms==null;
        Proceed.Content="Install update";Proceed.Visibility=Visibility.Visible;
        Leave.Focus();
        return review.Task;
    }
    private void Finish(bool retry)
    {
        Waiting.Text="";Choices.Visibility=Visibility.Collapsed;
        Checklist.Children.Clear();Notes.Text="";
        Motion.IsIndeterminate=false;Motion.Visibility=Visibility.Collapsed;
        Leave.Content="Close";Leave.IsEnabled=true;
        Proceed.Content="Check again";Proceed.IsEnabled=true;Proceed.Visibility=retry?Visibility.Visible:Visibility.Collapsed;
    }
    private void LeaveClick(object sender,RoutedEventArgs e)=>Close();
    private async void RecoveryClick(object sender,RoutedEventArgs e)
    {
        if(requested!=null)return;
        useCatalog=true;
        Recovery.Visibility=Proceed.Visibility=Choices.Visibility=Visibility.Collapsed;
        if(selection is { } choosing)
        {
            selection=null;
            choosing.TrySetResult(null);
        }
        else await Check();
    }
    private async void ProceedClick(object sender,RoutedEventArgs e)
    {
        if(selection!=null){
            var item=Choices.SelectedItem as PcUpgrade.Offer;
            if(item==null||item.Reason!=null)return;
            Choices.Visibility=Proceed.Visibility=Recovery.Visibility=Visibility.Collapsed;
            selection.TrySetResult(item);selection=null;
            return;
        }
        if(review is null){useCatalog=false;await Check();return;}
        installing=!standalone;
        Leave.IsEnabled=standalone;Proceed.Visibility=Licence.Visibility=Accept.Visibility=Visibility.Collapsed;
        active=PcUpgrade.Stage.Download;
        if(standalone)Leave.Content="Cancel download";
        Notes.Text=standalone?"You can cancel during the download. Installation starts once every file is verified.":
            "Do not force close Builder. Windows will install the update when the download finishes. Builder won’t restart your PC.";
        review.TrySetResult(true);
        review=null;
    }
}
