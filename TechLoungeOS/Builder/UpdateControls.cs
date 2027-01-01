using System.Windows;
using TechLoungeOS.Updates;

namespace TechLoungeOS;
public partial class MainWindow
{
    private readonly AppUpdates updates=new();
    private readonly CancellationTokenSource updateLifetime=new();
    private bool checkingUpdate;
    private bool restartAfterUpdate;
    private bool recoveryRequired;
    private void CheckRecoveryState()
    {
        recoveryRequired=File.Exists(Path.Combine(AppContext.BaseDirectory,".techloungeos-update-journal.json"));
        if(!recoveryRequired)return;
        SetBusy(running);
        RecoveryButton.Visibility=Visibility.Visible;
        Status.Text="An interrupted app update needs recovery. Restore the previous version before creating media.";
    }
    private void RecoverUpdateClick(object sender,RoutedEventArgs e)
    {
        if(running)return;
        try
        {
            var self=System.Diagnostics.Process.GetCurrentProcess();var start=new System.Diagnostics.ProcessStartInfo(Path.Combine(AppContext.BaseDirectory,"updater","TechLoungeOS.Updater.exe")){UseShellExecute=false,CreateNoWindow=true};
            foreach(var arg in new[]{"--recover",AppContext.BaseDirectory,self.Id.ToString(),self.StartTime.ToUniversalTime().Ticks.ToString()})start.ArgumentList.Add(arg);
            System.Diagnostics.Process.Start(start);Close();
        }
        catch(Exception ex){Status.Text="Recovery did not start: "+ex.Message;}
    }
    private void HelpClick(object sender,RoutedEventArgs e)
    {
        if(checkingUpdate)return;
        var open=HelpOverlay.Visibility!=Visibility.Visible;
        HelpOverlay.Visibility=open?Visibility.Visible:Visibility.Collapsed;
        Shell.IsEnabled=!open;
        if(open)CloseHelp.Focus();else BuilderHelp.Focus();
    }

    internal async Task CheckUpdates(Func<CancellationToken,Task<ReadyUpdate?>>? check=null,Action<ReadyUpdate,bool>? launch=null)
    {
        if(checkingUpdate || running || recoveryRequired || Editions.SelectedItem!=null || restartAfterUpdate)return;
        checkingUpdate=true;
        Shell.IsEnabled=false;
        StartupOverlay.Visibility=Visibility.Visible;
        StartupOverlay.Focus();
        UpdateHeading.Text="Opening Builder";
        UpdateMessage.Text="Checking for a newer version before you start.";
        SetUpdateFeedback("Checking for updates…");
        SetUpdateCheckingMotion(true);
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(updateLifetime.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            void Stage(string message)
            {
                timeout.CancelAfter(TimeSpan.FromMinutes(5));
                Dispatcher.Invoke(()=>{
                    UpdateHeading.Text="Updating Builder";
                    UpdateMessage.Text="Builder will restart automatically. Keep this window open.";
                    SetUpdateFeedback(message);
                });
            }
            var ready=check==null
                ?await Task.Run(()=>updates.Check(AppUpdates.CurrentVersion,timeout.Token,Stage))
                :await check(timeout.Token);
            timeout.Token.ThrowIfCancellationRequested();
            if(ready==null)return;
            if(Version.Parse(ready.Manifest.Version)<=AppUpdates.CurrentVersion)throw new IOException("A newer signed version is required.");
            Stage("Installing and restarting Builder…");
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
            if(launch!=null){launch(ready,true);return;}
            UpdateCoordinator.EnsureAppClosed(AppContext.BaseDirectory,Environment.ProcessId);
            AppUpdates.Launch(ready,true);
            restartAfterUpdate=true;
            Close();
        }
        catch(AppUpdateFeedUnavailableException){ /* A first release may not yet have an update feed. */ }
        catch(Exception error)
        {
            BuildActivity.Visibility=Visibility.Visible;
            Status.Text="Builder couldn’t update. You can keep working. It will try again next time.";
            Write("Builder startup update: "+error.Message);
        }
        finally
        {
            checkingUpdate=false;
            SetUpdateCheckingMotion(false);
            if(!restartAfterUpdate){StartupOverlay.Visibility=Visibility.Collapsed;Shell.IsEnabled=true;}
        }
    }

}
