using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace TechLoungeOS;

public partial class MainWindow : Window
{
    private CancellationTokenSource? cancellation;
    private bool running;
    private string? exportedIso;
    private string? exportedChoices;
    private string? exportedWorkspace,exportedHash;
    private string? UsbSource(bool exportedOnly) => exportedOnly
        ? File.Exists(exportedIso) && exportedChoices==BuildChoiceStamp()?exportedIso:null
        : File.Exists(IsoPath.Text)?IsoPath.Text:null;
    private void ExistingIsoUsbClick(object sender,RoutedEventArgs e)
    {
        if(running || recoveryRequired)return;
        var path=WindowsIsoPicker.Choose(forUsb:true,owner:this);
        if(path!=null)OpenExistingIso(path);
    }
    private void OpenUsbPlan()
    {
        if(running || recoveryRequired)return;
        try
        {
            var completed=UsbSource(true);
            var source=completed??UsbSource(false);
            if(source is null || (completed is null && Editions.SelectedItem is not Edition)){ShowStep(0);Status.Text="Choose your Windows ISO and edition first.";return;}
            SetBusy(true);
            var saveTo=OutputModeIndex==2?OutputPath.Text:null;
            if(saveTo is not null && string.IsNullOrWhiteSpace(saveTo)){Status.Text="Choose a filename and location for your saved ISO.";return;}
            if(completed is not null && saveTo is not null && !Path.GetFullPath(saveTo).Equals(Path.GetFullPath(completed),StringComparison.OrdinalIgnoreCase))
            {
                completed=null;source=UsbSource(false);
                if(source is null || Editions.SelectedItem is not Edition){ShowStep(0);Status.Text="Choose the source ISO before building a new ISO copy.";return;}
            }
            var usb=completed is not null&&exportedWorkspace is not null&&exportedHash is not null&&Directory.Exists(Path.Combine(exportedWorkspace,"media"))
                ? BootDriveWindow.FromBuiltMedia(source,exportedWorkspace,exportedHash)
                : new BootDriveWindow(source,completed is null?BuildForUsb:null,completed is null?saveTo:null);
            usb.Owner=this;usb.ShowDialog();
        }
        catch(Exception ex){Status.Text="Could not open USB creation: "+ex.Message;}
        finally {SetBusy(false);}
    }
    private void ShowExportReady(string path,string? workspace=null,string? hash=null)
    {
        exportedIso=path;
        exportedWorkspace=workspace;exportedHash=hash;
        exportedChoices=BuildChoiceStamp();
        UsbOutputLabel.Text=Path.GetFileName(path);
        UsbOutputLabel.ToolTip=path;
        SavedIsoLocation.Text=path;
        UsbNextStep.Visibility=Visibility.Visible;
        ShowStep(4);
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,new Action(SettingsScroll.ScrollToBottom));
    }
    public MainWindow():this(true){}
    public MainWindow(bool automaticUpdates):this(automaticUpdates,automaticUpdates?RecentIsoStore.ForUser():null){}
    internal MainWindow(bool automaticUpdates,RecentIsoStore? recentStore)
    {
        this.recentStore=recentStore;
        InitializeComponent();
        ConfigureSideButtons();
        OutputPath.Text=IsoLocation.DefaultPath();
        InitialiseWallpaperPresets();
        SetupRegionChoice.ItemsSource=SetupRegional.Preferred(SetupRegional.Regions(),"en-GB","en-US");SetupRegionChoice.SelectedIndex=0;
        try { SetupKeyboardChoice.ItemsSource=SetupRegional.Preferred(SetupRegional.Keyboards(),"00000809","00000409"); }
        catch(Exception ex) when(ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            SetupKeyboardChoice.ItemsSource=new[]{new SetupRegional.Choice(null,"Keyboard names unavailable; keep the ISO’s layouts")};
        }
        SetupKeyboardChoice.SelectedIndex=0;
        Closing+=(_,e)=>{if(checkingUpdate&&!restartAfterUpdate)e.Cancel=true;};
        Closed+=(_,_)=>{updateLifetime.Cancel();updateLifetime.Dispose();};
        PreviewKeyDown+=(_,e)=>{
            if(ForgetOverlay.IsVisible && e.Key==System.Windows.Input.Key.Escape){FinishForget(CancelForget,e);e.Handled=true;return;}
            if(ResetOverlay.IsVisible && e.Key==System.Windows.Input.Key.Escape){ResetChoicesClick(KeepEditing,e);e.Handled=true;}
            if(HelpOverlay.IsVisible && e.Key==System.Windows.Input.Key.Escape){HelpClick(CloseHelp,e);e.Handled=true;}
        };
        Loaded+=async (_,_)=>{
            CheckRecoveryState();
            if(!recoveryRequired)_ = RefreshRecent();
            if(!automaticUpdates||recoveryRequired)return;
            await CheckUpdates();
            if(IsLoaded&&!restartAfterUpdate)await PrepareBuildComponent();
        };
        ShowRecommendations();
        var area = SystemParameters.WorkArea;
        if (area.Width > 0 && area.Height > 0)
        {
            Width = Math.Min(Width, area.Width); Height = Math.Min(Height, area.Height);
            MinWidth = Math.Min(MinWidth, Width); MinHeight = Math.Min(MinHeight, Height);
        }
        foreach (var c in Policy.RemovableApps.Select(n => new Component("Appx", n)).Concat(Policy.RemovableFeatures.Select(n => new Component("Feature", n))))
        {
            var content=new StackPanel();
            content.Children.Add(new TextBlock{Text=ComponentLabel(c.Name),TextWrapping=TextWrapping.Wrap});
            var help=new TextBlock{Text=ComponentDescription(c.Name),FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,0)};
            help.SetResourceReference(TextBlock.ForegroundProperty,"Muted");content.Children.Add(help);
            var choice=new CheckBox{Content=content,ToolTip=c.Name,Tag=c,Width=285,Margin=new Thickness(0,8,18,8),VerticalContentAlignment=VerticalAlignment.Top};
            System.Windows.Automation.AutomationProperties.SetName(choice,ComponentLabel(c.Name));
            System.Windows.Automation.AutomationProperties.SetHelpText(choice,ComponentDescription(c.Name));
            Components.Children.Add(choice);
        }
        InitialiseActivity();
        RefreshOutputChoice();
        Shell.SizeChanged += (_, e) =>
        {
            NavigationColumn.Width = new GridLength(e.NewSize.Width < 900 ? 174 : 218);
            ImageSummary.Visibility = e.NewSize.Height < 620 ? Visibility.Collapsed : Visibility.Visible;
        };
        SourceInitialized += (_, _) => WindowsChrome.Apply(this);
        Loaded += (_, _) => RefreshMotion();
        Activated += (_, _) => RefreshMotion(); Deactivated += (_, _) => RefreshMotion();
        IsVisibleChanged += (_, _) => RefreshMotion(); StateChanged += (_, _) => RefreshMotion();
        Closed += (_, _) => SetAtmosphereMotion(false);
        Closed += (_, _) => SetActivityPower(false);
        Closing += (_, e) => { if (running) { e.Cancel = true; Status.Text = "Wait for the current operation and cleanup before closing."; } };
    }
    private static string ComponentLabel(string name) => name switch
    {
        "Microsoft.BingNews" => "News", "Microsoft.BingWeather" => "Weather",
        "Microsoft.GetHelp" => "Get Help", "Microsoft.Getstarted" => "Windows Tips",
        "Microsoft.MicrosoftSolitaireCollection" => "Solitaire", "Microsoft.People" => "People",
        "Microsoft.WindowsFeedbackHub" => "Feedback Hub", "Microsoft.YourPhone" => "Phone Link",
        "Clipchamp.Clipchamp" => "Clipchamp video editor", "Printing-XPSServices-Features" => "Save documents as XPS",
        "WorkFolders-Client" => "Company file sync (Work Folders)", _ => name
    };
    private static string ComponentDescription(string name)=>name switch
    {
        "Printing-XPSServices-Features"=>"A virtual printer that saves XPS document files. Keep it if you use XPS documents.",
        "WorkFolders-Client"=>"Syncs files with a company’s Work Folders server. Usually unnecessary on a home PC.",
        "Microsoft.BingNews"=>"Microsoft’s news-reading app.","Microsoft.BingWeather"=>"Microsoft’s weather forecast app.",
        "Microsoft.GetHelp"=>"The Windows help and troubleshooting app.","Microsoft.Getstarted"=>"Windows tips and introductory guides.",
        "Microsoft.MicrosoftSolitaireCollection"=>"Microsoft’s collection of card games.","Microsoft.People"=>"Microsoft’s contact-management app.",
        "Microsoft.WindowsFeedbackHub"=>"Sends Windows feedback and problem reports to Microsoft.","Microsoft.YourPhone"=>"Connects a phone to Windows for messages, calls and other features.",
        "Clipchamp.Clipchamp"=>"Microsoft’s video-editing app.",_=>"Optional Windows component. Leave it installed if you are unsure."
    };
    private readonly object pendingLogGate = new();
    private readonly System.Text.StringBuilder pendingLog = new();
    private bool logFlushQueued;
    private void Write(string text)
    {
        // File logging remains synchronous in BuildEngine. The optional view must never hold up DISM output.
        lock (pendingLogGate)
        {
            pendingLog.AppendLine(text.Length > 100_000 ? text[^100_000..] : text);
            if (pendingLog.Length > 200_000) pendingLog.Remove(0, pendingLog.Length - 100_000);
            if (logFlushQueued || Dispatcher.HasShutdownStarted) return;
            logFlushQueued = true;
        }
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(FlushLog));
    }
    private void FlushLog()
    {
        string batch;
        lock (pendingLogGate) { batch = pendingLog.ToString(); pendingLog.Clear(); logFlushQueued = false; }
        diagnosticBuffer.Append(batch);
        if(diagnosticBuffer.Length>100_000)diagnosticBuffer.Remove(0,diagnosticBuffer.Length-100_000);
        if(diagnosticView is not null)
        {
            var atEnd=diagnosticView.VerticalOffset>=diagnosticView.ExtentHeight-diagnosticView.ViewportHeight-2;
            diagnosticView.Text=DiagnosticText;
            if(atEnd)diagnosticView.ScrollToEnd();
        }
    }
    private void SetBusy(bool value)
    {
        SetActivityPower(value);
        running = value;
        if(value){AppPickerPopup.IsOpen=false;appSearchRevision++;appSearch?.Cancel();}
        var available=!value && !recoveryRequired;
        ResetChoicesButton.IsEnabled=available;
        UpgradePcButton.IsEnabled=available;
        Inputs.IsEnabled=available; Navigation.IsEnabled=available;
        PreviousStepButton.IsEnabled=available;
        NextStepButton.IsEnabled=available && (currentStep!=0 || Editions.SelectedItem is Edition);
        BuildButton.IsEnabled=available && Editions.SelectedItem is Edition;
        WindowsVersionCheck.IsEnabled=available && Editions.SelectedItem is Edition;
        CancelButton.IsEnabled = value && cancellation != null;
        CancelButton.Visibility=value?Visibility.Visible:Visibility.Collapsed;
        Busy.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
    }
    private void UpgradePcClick(object sender,RoutedEventArgs e)
    {
        if(running||checkingUpdate||recoveryRequired)return;
        new PcUpgradeWindow{Owner=this,ShowInTaskbar=false,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterOwner}.ShowDialog();
    }
    private void ResetChoicesClick(object sender,RoutedEventArgs e)
    {
        if(running||checkingUpdate||recoveryRequired||Editions.SelectedItem is not Edition)return;
        if(sender==ResetChoicesButton)
        {
            AppPickerPopup.IsOpen=false;
            Shell.IsEnabled=false;ResetOverlay.Visibility=Visibility.Visible;KeepEditing.Focus();
            return;
        }
        if(ResetOverlay.Visibility!=Visibility.Visible)return;
        Shell.IsEnabled=true;ResetOverlay.Visibility=Visibility.Collapsed;
        if(sender!=ConfirmReset){ResetChoicesButton.Focus();return;}
        selectedApps.Clear();AppQuery.Text="";RefreshApps();
        KeepClick(sender,e);
        WallpaperPath.Text="";WallpaperDesign.SelectedIndex=WallpaperColour.SelectedIndex=0;WallpaperMode.SelectedIndex=0;
        SetupRegionChoice.SelectedIndex=SetupKeyboardChoice.SelectedIndex=0;
        UsbOutput.IsChecked=true;OutputPath.Text=IsoLocation.DefaultPath();
        UsbNextStep.Visibility=Visibility.Collapsed;
        exportedIso=exportedChoices=exportedWorkspace=exportedHash=null;
        Editions.SelectedIndex=0;
        IncludeWindowsUpdate=false;ResetWindowsVersionStatus();
        ShowStep(0);ClearStepHistory();Editions.Focus();
        Status.Text="Build choices reset. Your ISO is still selected.";
    }
    private async void ImportClick(object sender, RoutedEventArgs e)
    {
        if(running || recoveryRequired)return;
        var path=WindowsIsoPicker.Choose(forUsb:false,owner:this);
        if(path!=null)await ImportIso(path);
    }
    private async void DownloadWindowsIsoClick(object sender,RoutedEventArgs e)
    {
        if(running||recoveryRequired)return;
        IsoDownloadResult? result=null;
        try
        {
            SetBusy(true);var dialog=new MicrosoftIsoWindow{Owner=this};
            if(dialog.ShowDialog()==true)result=dialog.Downloaded;
        }
        catch(Exception ex){Status.Text="Could not open Windows download: "+ex.Message;}
        finally{SetBusy(false);}
        if(result is not null)
        {
            Write("Microsoft ISO downloaded: "+Path.GetFileName(result.Path)+" · SHA-256 "+result.Sha256+(result.PublishedHashMatched?" · matched Microsoft's published hash":" · calculated; Microsoft did not supply a comparison hash"));
            await ImportIso(result.Path);
        }
    }
    internal async Task ImportIso(string path,IsoStamp? expected=null)
    {
        SetBusy(true);Status.Text="Reading Windows editions from your ISO…";
        var previousHint=EditionHint.Text;
        EditionHint.Text="Reading available editions…";
        try
        {
            var stamp=expected??await Task.Run(()=>IsoStamp.Capture(path));
            expected?.Confirm(path);
            var editions = await new BuildEngine(Write).Import(path);
            if(editions.Length==0)throw new IOException("No Windows editions found.");
            stamp?.Confirm(path);
            var origin=SourcePreservation.Classify(path,editions.Select(e=>e.ImageName)).Classification;
            selectedStamp=stamp;
            ++recentRevision;
            RecentCard.Visibility=Visibility.Collapsed;
            ClearStepHistory();
            exportedIso=exportedChoices=exportedWorkspace=exportedHash=null;
            UsbNextStep.Visibility=Visibility.Collapsed;
            IsoPath.Text = path; IsoFileName.Text = Path.GetFileName(path); IsoBrowse.Content="Change ISO…"; Editions.ItemsSource = editions; Editions.IsEnabled = editions.Length > 0; EditionHint.Text = "Choose the edition you have a licence for."; Editions.SelectedIndex = 0;
            if(stamp!=null && expected==null)recentStore?.Remember(path,stamp);
            SourceProfileStatus.Text = origin + ". Preservation mode: retain existing components and service configuration.";
            Status.Text = $"Found {editions.Length} Windows edition{(editions.Length==1?"":"s")}. Choose one to customise.";
        }
        catch (Exception ex)
        {
            EditionHint.Text=previousHint;
            Status.Text=Editions.SelectedItem==null?"Choose a Windows ISO that contains install.wim or install.esd.":"Couldn’t read the new ISO. Your previous selection is still here.";
            Write("ISO import failed: "+ex.Message);
            if(expected!=null)_ = RefreshRecent();
        }
        finally { SetBusy(false); }
    }
    private async Task PrepareBuildComponent()
    {
        try{await Task.Run(()=>IsoTool.Ensure(null,updateLifetime.Token));}
        catch(OperationCanceledException) when(updateLifetime.IsCancellationRequested){}
        catch(Exception error){Write("Required Microsoft build component will be retried at build time: "+error);}
    }
    private void PresetClick(object sender, RoutedEventArgs e)
    {
        foreach (CheckBox c in Components.Children) c.IsChecked = ((Component)c.Tag).Kind == "Appx";
    }
    private void KeepClick(object sender, RoutedEventArgs e) { foreach (CheckBox c in Components.Children) c.IsChecked = false; }
    private static string BundledTweaksFolder=>Path.Combine(AppContext.BaseDirectory,"integration");
    private void RevealExport(object sender,RoutedEventArgs e)=>IsoLocation.ShowInFolder(this,exportedIso);
    private void OutputClick(object sender, RoutedEventArgs e)
    {
        var current=OutputPath.Text.Trim();
        var folder=Path.GetDirectoryName(current);
        var dialog=new SaveFileDialog{
            Title="Choose where to save your ISO",Filter="Windows ISO|*.iso",DefaultExt=".ISO",
            FileName=Path.GetExtension(current).Equals(".iso",StringComparison.OrdinalIgnoreCase)?Path.GetFileName(current):IsoLocation.DefaultName,
            InitialDirectory=Directory.Exists(folder)?folder:IsoLocation.DefaultFolder(),OverwritePrompt=false
        };
        if(dialog.ShowDialog(this)==true)OutputPath.Text=dialog.FileName;
    }
    private async void BuildClick(object sender,RoutedEventArgs e)
    {
        if(running || recoveryRequired)return;
        if(currentStep!=4){ShowStep(4);Status.Text="Review your build settings, then choose Build ISO.";return;}
        if(!SourceCurrent())return;
        if(OutputModeIndex!=1){OpenUsbPlan();return;}
        try
        {
            var destination=OutputPath.Text;
            var options=ReadBuildOptions(IsoOutput.StagingPath(destination));Policy.Validate(options,requireIsoTool:false);
            var replace=File.Exists(destination)?"\n\nThis will replace the existing ISO after the new image passes verification.":"";
            if(MessageBox.Show(this,$"Build a customised ISO?\n\nOptional components to remove: {options.Remove.Length}\nOptional apps selected: {options.Apps.Length}\n\nSave to: {destination}{replace}","Review build",MessageBoxButton.OKCancel,MessageBoxImage.Information)!=MessageBoxResult.OK)return;
            // Only the final readback of a standalone export supplies samples to this clock.
            var timing=new WorkProgress(WorkProgress.Now);
            var clock=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
            BuildElapsed.Text="Elapsed 00:00";
            BuildElapsed.Visibility=Visibility.Visible;
            clock.Tick+=(_,_)=>BuildElapsed.Text=WorkProgress.Caption(timing,WorkProgress.Now,TimeSpan.Zero);
            clock.Start();
            try
            {
                await BuildOutput(options,destination,CancellationToken.None,finalProgress:p=>timing.Observe(p,WorkProgress.Now));
                Status.Text="Your customised ISO is ready. Finished in "+WorkProgress.Duration(timing.Elapsed(WorkProgress.Now))+".";
            }
            finally{clock.Stop();BuildElapsed.Visibility=Visibility.Collapsed;}
        }
        catch(Exception ex){ShowBuildError(ex);}
    }
    private async Task RunBuildCore(BuildOptions options,CancellationToken external,IProgress<string>? secondary=null)
    {
        cancellation = CancellationTokenSource.CreateLinkedTokenSource(external); SetBusy(true); Status.Text = "Checking the selected files and build requirements…";
        var progress = new Progress<string>(phase=>{ShowBuildPhase(phase);secondary?.Report(Status.Text);});
        try
        {
            void Observe(string line){Write(line);if(secondary is MeasuredBuildProgress measured)measured.ObserveOutput(line);}
            selectedStamp?.Confirm(options.Iso);
            await Task.Run(() => new BuildEngine(Observe, progress: progress).Build(options, cancellation.Token));
            Status.Text = options.ExportIso?"ISO exported. VM installation validation is still required.":"Your customised Windows files are ready for USB preparation.";
        }
        catch (OperationCanceledException) { Status.Text = "Cancelled. Check the diagnostic log for cleanup results."; throw; }
        catch (Exception ex) { Status.Text = "Build failed: " + ex.Message; Write(ex.ToString()); throw; }
        finally {
            var office=Path.Combine(options.Workspace,"office-pack");
            if(options.IncludeOffice&&File.Exists(Path.Combine(office,"TechLoungeOS-Office.sha256.json")))completedOfficeCache=office;
            cancellation.Dispose(); cancellation = null; SetBusy(false);
        }
    }
    private void ShowBuildError(Exception error)
    {
        BuildActivity.Visibility=Visibility.Visible;
        Status.Text="Build failed: "+error.Message;Write(error.ToString());
        MessageBox.Show(this,"Your ISO was not created.\n\n"+error.Message+"\n\nCheck the diagnostic log for details and any recovery copy.","Build could not finish",MessageBoxButton.OK,MessageBoxImage.Error);
    }
    private void ShowBuildPhase(string phase)
    {
        // Queued notifications must not overwrite cancellation or the final result.
        if (!running || cancellation?.IsCancellationRequested == true) return;
        Status.Text = phase switch
        {
            "Committing" => "Saving Windows changes. This can take several minutes; keep the app open.",
            "Creating ISO" => "Creating your bootable ISO…",
            "Verifying ISO contents" => "Checking every file in your exported ISO. Keep the app open…",
            "Finalising output filename" => "All files verified. Waiting for Windows to finish saving the ISO. Keep the app open…",
            "Servicing" => "Customising Windows and checking image health…",
            _ => phase + ". Full logs are saved in the workspace."
        };
    }
    private void CancelClick(object sender, RoutedEventArgs e)
    {
        cancellation?.Cancel(); CancelButton.IsEnabled = false; Status.Text = "Cancellation requested. Waiting for the current operation and cleanup.";
    }
}
