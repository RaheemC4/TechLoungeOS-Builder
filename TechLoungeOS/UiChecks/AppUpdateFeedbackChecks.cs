using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using TechLoungeOS;
using TechLoungeOS.Updates;

internal static class AppUpdateFeedbackChecks
{
    internal static void Run(string folder)
    {
        Directory.CreateDirectory(folder);
        var window=new MainWindow(false);
        var previousContext=SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(window.Dispatcher));
        var button=(Button)window.FindName("BuilderHelp");
        var overlay=(FrameworkElement)window.FindName("StartupOverlay");
        var shell=(FrameworkElement)window.FindName("Shell");
        var feedback=(TextBlock)window.FindName("UpdateFeedback");
        var status=(TextBlock)window.FindName("Status");
        try
        {
            var pending=new TaskCompletionSource<ReadyUpdate?>();
            var operation=window.CheckUpdates(_=>pending.Task);
            Require(!shell.IsEnabled && overlay.Visibility==Visibility.Visible && !button.IsEnabled,"Immediate startup lock before checking");
            Snapshot("opening");
            Wait(window.CheckUpdates(_=>throw new Exception("Duplicate request started")));
            pending.SetResult(null);Wait(operation);
            Require(shell.IsEnabled && overlay.Visibility==Visibility.Collapsed,"Current version restores the workspace");
            using var client=new HttpClient(new NoRelease());
            var updates=new AppUpdates(client);
            Wait(window.CheckUpdates(ct=>updates.Check(AppUpdates.CurrentVersion,ct)));
            Require(shell.IsEnabled && !status.Text.Contains("up to date"),"Unpublished release does not claim a successful update");
            Wait(window.CheckUpdates(_=>Task.FromException<ReadyUpdate?>(new IOException("inert offline fixture"))));
            Require(status.Text.Contains("couldn’t update") && shell.IsEnabled,"Failed check leaves the app usable");
            Wait(window.CheckUpdates(_=>Task.FromCanceled<ReadyUpdate?>(new CancellationToken(true))));
            Require(shell.IsEnabled && overlay.Visibility==Visibility.Collapsed,"Cancelled check releases controls");
            var release=new ReadyUpdate(new UpdateManifest("fixture","99.0.0.0","stable","x64",22000,DateTimeOffset.UtcNow,"",0,"",[]),"inert");
            bool restarted=false;
            Wait(window.CheckUpdates(_=>Task.FromResult<ReadyUpdate?>(release),(update,restart)=>{
                restarted=update==release && restart && !shell.IsEnabled && overlay.Visibility==Visibility.Visible;
            }));
            Require(restarted,"Verified newer version passes restart to the updater while the window stays locked");
            bool launched=false;
            Wait(window.CheckUpdates(_=>Task.FromResult<ReadyUpdate?>(release with{Manifest=release.Manifest with{Version="0.0.0.1"}}),(_,_)=>launched=true));
            Require(!launched && shell.IsEnabled,"Older versions cannot trigger a restart loop");
            typeof(MainWindow).GetMethod("SetBusy",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(window,[true]);
            status.Text="Building your ISO…";
            Wait(window.CheckUpdates(_=>{launched=true;return Task.FromResult<ReadyUpdate?>(null);}));
            Require(!launched && status.Text=="Building your ISO…","No app check while building");
            typeof(MainWindow).GetMethod("SetBusy",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(window,[false]);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(!shell.IsEnabled && ((FrameworkElement)window.FindName("HelpOverlay")).Visibility==Visibility.Visible,"Help opens above the workspace");
            ((Button)window.FindName("CloseHelp")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(shell.IsEnabled,"Closing help restores controls");
            const string raw="[{\"ImageIndex\":1,\"Architecture\":\"9\",\"ImageName\":\"Windows 11 Pro\"}]";
            typeof(MainWindow).GetMethod("Write",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(window,[raw]);
            status.Text="Found 1 Windows edition. Choose one to customise.";Pump();
            Require(window.ActivityEntries[0].Title=="Windows image ready" && window.DiagnosticText.Contains(raw),"Plain-English activity preserves exact technical output");
            Require(window.FindName("TechnicalLog")==null && window.FindName("Log")==null,"Normal activity has no nested technical disclosure or raw textbox");
            Require(button.ReadLocalValue(Control.BackgroundProperty)==DependencyProperty.UnsetValue && button.ReadLocalValue(Control.ForegroundProperty)==DependencyProperty.UnsetValue,"Native hover colours are not overridden locally");
            CheckRegionalSearch();
            CheckWorkspaceSelection();
            CheckMotion();
            CopyChecks.Run(window);
            Console.WriteLine("App-update checking/current/unpublished/failure/cancel/retry/duplicate/media-busy feedback passed; activity keeps raw details. Rendered at 720x500 and 1160x860. No network, servicing or VM execution.");
        }
        finally{window.Close();SynchronizationContext.SetSynchronizationContext(previousContext);}

        void CheckMotion()
        {
            // A real WPF presentation source without focus changes or an on-screen window.
            window.ShowActivated=false;window.ShowInTaskbar=false;window.WindowStartupLocation=WindowStartupLocation.Manual;
            window.Left=-20000;window.Top=-20000;window.Show();Pump();
            Wait(Task.Delay(220));
            var slot=(FrameworkElement)window.FindName("UpdateFeedbackSlot");
            var outgoing=(TextBlock)window.FindName("PreviousUpdateFeedback");
            var icon=(TextBlock)window.FindName("UpdateCheckIcon");
            var wait=new TaskCompletionSource<ReadyUpdate?>();
            var operation=window.CheckUpdates(_=>wait.Task);
            Wait(Task.Delay(240));
            Require(overlay.IsVisible && slot.ActualHeight>0 && !shell.IsEnabled,"Visible startup panel blocks the workspace");
            var animated=SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast;
            Require(((RotateTransform)icon.RenderTransform).HasAnimatedProperties==animated,"Update motion respects Windows preferences");
            window.Close();Require(window.IsVisible,"Closing is blocked while the startup operation owns the window");
            wait.SetResult(null);Wait(operation);Wait(Task.Delay(230));
            Require(!overlay.IsVisible && shell.IsEnabled && !((RotateTransform)icon.RenderTransform).HasAnimatedProperties,"Animation and lock stop together");
            window.Hide();
        }

        void CheckRegionalSearch()
        {
            foreach(var names in new[]{("SetupRegionChoice","en-GB","en-US"),("SetupKeyboardChoice","00000809","00000409")})
            {
                var picker=(ChoicePicker)window.FindName(names.Item1);
                Require(((SetupRegional.Choice)picker.Items[0]).Id==names.Item2 && ((SetupRegional.Choice)picker.Items[1]).Id==names.Item3 && picker.Choice?.Id==names.Item2,"UK default and UK/US first in native dropdown");
                var count=picker.Items.Count;picker.FilterChoices("united states");
                Require(picker.Items.Count<count && picker.Items.Cast<SetupRegional.Choice>().Any(c=>c.Id==names.Item3) && picker.Choice?.Id==names.Item2,"Inline filtering keeps the committed choice until a result is selected");
                picker.SelectedItem=picker.Items.Cast<SetupRegional.Choice>().Single(c=>c.Id==names.Item3);picker.RestoreChoice();
                Require(picker.Choice?.Id==names.Item3 && picker.Items.Count==count,"Choosing a filtered result commits it and restores the full list");
                picker.FilterChoices("no-match-1582");Require(picker.Items.Count==0 && picker.Choice?.Id==names.Item3,"No-match search does not discard the chosen setting");
                picker.RestoreChoice();picker.SelectedIndex=0;
            }
            Require(window.FindName("RegionSearch")==null && window.FindName("KeyboardSearch")==null,"No separate region/keyboard search boxes");
        }
        void CheckWorkspaceSelection()
        {
            var volumes=new[]{new WorkspaceStorage.Volume(@"C:\","NTFS",150,true),new WorkspaceStorage.Volume(@"D:\","NTFS",600,true),new WorkspaceStorage.Volume(@"E:\","exFAT",900,true),new WorkspaceStorage.Volume(@"F:\","NTFS",999,false)};
            Require(WorkspaceStorage.Select(volumes,100,[])==@"D:\","Automatic storage chooses the suitable local NTFS drive with most space");
            Require(WorkspaceStorage.Select(volumes,100,["D"])==@"C:\","Automatic USB storage excludes all target-drive volumes");
            try{WorkspaceStorage.Select(volumes,700,[]);throw new Exception("Insufficient space was accepted");}catch(IOException){ }
            Require(window.FindName("Workspace")==null && window.FindName("Target16Gb")==null,"Automatic storage and size defaults have no UI fields");
        }

        void Snapshot(string name)
        {
            foreach(var size in new[]{new Size(720,500),new Size(1160,860)})
            {
                window.Width=size.Width;window.Height=size.Height;
                var content=(FrameworkElement)window.Content;
                content.Measure(size);content.Arrange(new Rect(size));content.UpdateLayout();Pump();
                var point=feedback.TranslatePoint(new Point(),content);
                Require(point.X>=0 && point.Y>=0 && point.X+feedback.ActualWidth<=size.Width && point.Y+feedback.ActualHeight<=size.Height,"Startup status fits the window");
                var image=new RenderTargetBitmap((int)size.Width,(int)size.Height,96,96,PixelFormats.Pbgra32);image.Render(content);
                var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));
                using var stream=File.Create(Path.Combine(folder,$"{name}-{size.Width}x{size.Height}.png"));png.Save(stream);
            }
        }
    }
    private static void Require(bool passed,string message){if(!passed)throw new IOException(message);}
    private static void Pump(){var frame=new DispatcherFrame();Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>frame.Continue=false));Dispatcher.PushFrame(frame);}
    private static void Wait(Task task){while(!task.IsCompleted)Pump();task.GetAwaiter().GetResult();}
    private sealed class NoRelease:HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}
