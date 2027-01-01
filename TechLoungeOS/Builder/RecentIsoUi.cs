using System.Windows;

namespace TechLoungeOS;

public partial class MainWindow
{
    private readonly RecentIsoStore? recentStore;
    private RecentIso? recent;
    private RecentIso? pendingForget;
    private IsoStamp? selectedStamp;
    private int recentRevision;

    internal async Task RefreshRecent()
    {
        if(recentStore==null||recoveryRequired||Editions.SelectedItem!=null)return;
        var revision=++recentRevision;
        var (entry,state)=await Task.Run(()=>{
            var item=recentStore.Read();
            return (item,item?.State());
        });
        if(revision!=recentRevision || Editions.SelectedItem!=null)return;
        recent=entry;
        RecentCard.Visibility=entry==null?Visibility.Collapsed:Visibility.Visible;
        if(entry==null)return;
        RecentName.Text=Path.GetFileName(entry.Path);
        RecentName.ToolTip=entry.Path;
        RecentHint.ToolTip=entry.Path;
        RecentHint.TextWrapping=state=="ready"?TextWrapping.NoWrap:TextWrapping.Wrap;
        RecentHint.Text=state switch {
            "ready"=>$"{Path.GetDirectoryName(entry.Path)} · {entry.Stamp.Bytes/1e9:0.##} GB",
            "changed"=>"This file has changed. Select it again to check the new version.",
            _=>"File unavailable. Reconnect the drive or find the ISO in its new location."
        };
        RecentCustomise.Content=state=="ready"?"Customise":"Choose again…";
        RecentUsb.Content=state=="ready"?"Use for USB":"Check again";
        System.Windows.Automation.AutomationProperties.SetName(RecentCustomise,state=="ready"?"Customise recent ISO":"Choose ISO again");
        System.Windows.Automation.AutomationProperties.SetName(RecentUsb,state=="ready"?"Use recent ISO for USB":"Check recent ISO again");
        recentAvailable=state=="ready";
    }
    private bool recentAvailable;
    private async void RecentClick(object sender,RoutedEventArgs e)
    {
        if(running||checkingUpdate||recoveryRequired||recentStore==null||recent is not { } entry)return;
        if(sender==ForgetRecent)
        {
            pendingForget=entry;
            ForgetLocation.Text=entry.Path;
            Shell.IsEnabled=false;
            ForgetOverlay.Visibility=Visibility.Visible;
            CancelForget.Focus();
            return;
        }
        if(!recentAvailable)
        {
            if(sender==RecentUsb)await RefreshRecent();
            else ImportClick(sender,e);
            return;
        }
        if(recentStore.Read()?.Id!=entry.Id || entry.State()!="ready")
        {
            Status.Text="The recent ISO has changed or moved. Choose it again.";
            await RefreshRecent();
            return;
        }
        if(sender==RecentUsb)OpenExistingIso(entry.Path,entry.Stamp);
        else await ImportIso(entry.Path,entry.Stamp);
    }

    private async void FinishForget(object sender,RoutedEventArgs e)
    {
        if(pendingForget is not { } entry || recentStore==null)return;
        pendingForget=null;
        ForgetOverlay.Visibility=Visibility.Collapsed;
        Shell.IsEnabled=true;
        if(sender!=ConfirmForget){ForgetRecent.Focus();return;}
        Status.Text=recentStore.Forget(entry.Id)?"Shortcut removed. Your ISO is unchanged.":"Couldn’t remove the shortcut. Check your recent ISO.";
        await RefreshRecent();
        if(RecentCard.IsVisible)ForgetRecent.Focus();else IsoBrowse.Focus();
    }

    // A single check before accepting a new source, and again before using its edition.
    private bool SourceCurrent()
    {
        if(selectedStamp==null || IsoStamp.Capture(IsoPath.Text)==selectedStamp)return true;
        ShowStep(0);
        Status.Text="The selected ISO changed or moved. Use Change ISO to read it again.";
        IsoBrowse.Focus();
        return false;
    }

    private void OpenExistingIso(string path,IsoStamp? expected=null)
    {
        try
        {
            SetBusy(true);
            var stamp=expected??IsoStamp.Capture(path);
            stamp?.Confirm(path);
            // Preserve direct USB support for media without an editable Windows image.
            var dialog=new BootDriveWindow(path){Owner=this,ExpectedSource=stamp};
            if(expected==null && stamp!=null && recentStore!=null && LooksLikeDisc(path))
                recentStore.Remember(path,stamp);
            dialog.ShowDialog();
        }
        catch(Exception ex){Status.Text="Could not open USB creation: "+ex.Message;}
        finally{SetBusy(false);_ = RefreshRecent();}
    }

    private static bool LooksLikeDisc(string path)
    {
        try
        {
            using var file=File.OpenRead(path);
            Span<byte> type=stackalloc byte[5];
            file.Position=32769;
            return file.Read(type)==type.Length && (type.SequenceEqual("CD001"u8)||type.SequenceEqual("BEA01"u8));
        }
        catch(Exception e)when(IsoStamp.StorageError(e)){return false;}
    }
}
