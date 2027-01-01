using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using TechLoungeOS;

internal static class WindowsImageUpdateUiChecks
{
    internal static void Run()
    {
        var window=new MainWindow(false);
        try
        {
            var editions=(ComboBox)window.FindName("Editions");
            var status=(TextBlock)window.FindName("WindowsVersionStatus");
            var check=(Button)window.FindName("WindowsVersionCheck");
            var update=(Button)window.FindName("UpdateWindowsImage");
            var source=new Edition(1,"Windows 11 Pro","9","10.0.26200.9457");
            var release=new WindowsReleaseCatalog.Release("25H2",new Version(10,0,26200,9725),new DateOnly(2026,10,26),"2026-10 OOB","KB5134133");
            if(check.IsEnabled || window.IncludeWindowsUpdate || ((FrameworkElement)window.FindName("WindowsUpdatesSection")).Visibility!=Visibility.Collapsed)throw new Exception("Image updates must not run or enable themselves without an explicit choice.");
            editions.ItemsSource=new[]{source};editions.SelectedIndex=0;
            Wait(window.CheckWindowsVersion((version,ct)=>{
                if(version!=new Version(10,0,26200,9457))throw new Exception("Wrong source version queried.");
                return Task.FromResult(release);
            }));
            if(!status.Text.Contains("26200.9725") || !status.Text.Contains("KB5134133") || !check.IsEnabled || window.IncludeWindowsUpdate)
                throw new Exception("Metadata check did not present the exact update while preserving the user's build choice.");
            if(!((TextBlock)window.FindName("WindowsCurrentDetails")).Text.Contains("Release date unavailable") ||
                !((TextBlock)window.FindName("WindowsLatestDetails")).Text.Contains("26/10/2026"))
                throw new Exception("An unknown build date must stay unknown, independent of the offered date.");
            if(update.Visibility!=Visibility.Visible)throw new Exception("No update action after a compatible result.");
            update.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(!window.IncludeWindowsUpdate || !update.Content.ToString()!.Contains("Undo"))throw new Exception("Missing undo.");
            var path=(TextBlock)window.FindName("IsoPath");
            path.Text=@"C:\sample.iso";
            Wait(window.ImportIso(Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".iso")));
            if(!window.IncludeWindowsUpdate||!Equals(editions.SelectedItem,source)||path.Text!=@"C:\sample.iso"||!check.IsEnabled)
                throw new Exception("An unreadable replacement discarded the loaded ISO, update choice or edition.");
            update.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(window.IncludeWindowsUpdate)throw new Exception("Undo did not remove the update.");
            update.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Wait(window.CheckWindowsVersion((_,_)=>Task.FromException<WindowsReleaseCatalog.Release>(new IOException("inert network failure"))));
            if(!status.Text.Contains("inert network failure") || !check.IsEnabled || !window.IncludeWindowsUpdate)
                throw new Exception("A failed metadata check lost its error, controls or explicit update choice.");
            var pending=new TaskCompletionSource<WindowsReleaseCatalog.Release>();CancellationToken token=default;
            var operation=window.CheckWindowsVersion((_,ct)=>{token=ct;return pending.Task;});
            if(check.IsEnabled || ((Button)window.FindName("BuildButton")).IsEnabled)
                throw new Exception("A pending image-update check allowed a concurrent build.");
            ((Button)window.FindName("CancelButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(!token.IsCancellationRequested)throw new Exception("Cancel did not reach the metadata request.");
            pending.SetCanceled(token);Wait(operation);
            if(!status.Text.Contains("cancelled") || !check.IsEnabled)throw new Exception("Cancellation did not restore idle controls.");
            pending=new TaskCompletionSource<WindowsReleaseCatalog.Release>();
            operation=window.CheckWindowsVersion((_,_)=>pending.Task);
            ((Button)window.FindName("CancelButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            pending.SetResult(release);Wait(operation);
            if(!status.Text.Contains("cancelled"))throw new Exception("A late metadata result overwrote cancellation.");
            Wait(window.CheckWindowsVersion((_,_)=>Task.FromResult(release with{Version=new Version(10,0,28000,1)})));
            if(!status.Text.Contains("does not match"))throw new Exception("An unrelated Windows release was advertised as compatible.");
            editions.ItemsSource=new[]{source with{ImageIndex=2,Version="10.0.26200.9999"}};editions.SelectedIndex=0;
            if(!((TextBlock)window.FindName("WindowsCurrentDetails")).Text.Contains("26200.9999") || status.Text.Contains("KB5134133"))throw new Exception("Edition change retained stale update metadata.");
            Wait(window.CheckWindowsVersion((_,_)=>Task.FromResult(release)));
            if(update.Visibility==Visibility.Visible || window.IncludeWindowsUpdate || !status.Text.Contains("up to date") || ((TextBlock)window.FindName("WindowsLatestLabel")).Text=="Update available")throw new Exception("A newer source must not be offered a downgrade.");
            path.Text=@"D:\example.iso";
            var modes=(ComboBox)window.FindName("WallpaperMode");modes.SelectedIndex=1;
            void Press(string name)=>((Button)window.FindName(name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Press("ResetChoicesButton");Press("KeepEditing");
            if(modes.SelectedIndex!=1)throw new Exception("Keep editing lost the existing wallpaper choice.");
            Press("ResetChoicesButton");Press("ConfirmReset");
            if(path.Text!=@"D:\example.iso"||editions.SelectedIndex!=0||modes.SelectedIndex!=0||window.IncludeWindowsUpdate)
                throw new Exception("Reset must keep the imported ISO and clear build choices.");
            editions.ItemsSource=new[]{source with{Architecture="12"}};editions.SelectedIndex=0;
            bool called=false;Wait(window.CheckWindowsVersion((_,_)=>{called=true;return Task.FromResult(release);}));
            if(called || !status.Text.Contains("x64"))throw new Exception("Unsupported architecture reached update discovery.");
        }
        finally{window.Close();}
        Console.WriteLine("Compiled Windows-image update UI: exact metadata, explicit choice, cancellation, busy state, source changes, failures, architecture and no-downgrade checks passed. No network, packages or servicing.");
    }

    internal static void Wait(Task task)
    {
        var deadline=DateTime.UtcNow.AddSeconds(5);
        while(!task.IsCompleted && DateTime.UtcNow<deadline)
        {
            var frame=new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>frame.Continue=false));
            Dispatcher.PushFrame(frame);
        }
        if(!task.IsCompleted)throw new TimeoutException("UI metadata fixture did not settle.");
        task.GetAwaiter().GetResult();
    }
}
