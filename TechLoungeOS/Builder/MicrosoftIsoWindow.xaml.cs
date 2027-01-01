using System.ComponentModel;
using System.Diagnostics;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace TechLoungeOS;

public partial class MicrosoftIsoWindow:Window
{
    private readonly HttpClient client=MicrosoftIso.CreateClient();
    private readonly MicrosoftIso service;
    private IsoCatalogue? catalogue;
    private CancellationTokenSource? operation;
    private bool closeRequested;
    public IsoDownloadResult? Downloaded {get;private set;}
    public MicrosoftIsoWindow():this(true){}
    internal MicrosoftIsoWindow(bool automaticCatalogue)
    {
        InitializeComponent();service=new(client);
        var area=SystemParameters.WorkArea;Width=Math.Min(Width,area.Width);Height=Math.Min(Height,area.Height);MinWidth=Math.Min(MinWidth,Width);MinHeight=Math.Min(MinHeight,Height);
        if(automaticCatalogue)Loaded+=async (_,_)=>await LoadCatalogue();
        SourceInitialized+=(_,_)=>WindowsChrome.Apply(this);
        StateChanged+=(_,_)=>Disc.RefreshMotion();
        Closing+=OnClosing;Closed+=(_,_)=>client.Dispose();
    }
    internal void ShowCatalogue(IsoCatalogue value)
    {
        catalogue=value;LanguagesChoice.ItemsSource=value.Languages;LanguagesChoice.SelectedIndex=0;
        ManualLinkPanel.Visibility=RecoveryActions.Visibility=Visibility.Collapsed;DownloadHint.Visibility=Visibility.Visible;
        LanguageSelection.Visibility=Visibility.Visible;
        Height=Math.Min(480,SystemParameters.WorkArea.Height);DownloadStatus.Text="Choose a language. You’ll pick a save location next.";
        if(operation is null){LanguagesChoice.IsEnabled=true;DownloadProgress.Visibility=Visibility.Collapsed;RefreshStart();}
    }
    private async Task Work(Func<CancellationToken,Task> action,bool loading=false)
    {
        if(operation is not null)return;
        operation=new();if(loading)operation.CancelAfter(TimeSpan.FromSeconds(75));
        DownloadStart.IsEnabled=RetryCatalogue.IsEnabled=LanguagesChoice.IsEnabled=DirectLinkBox.IsEnabled=false;
        DownloadProgress.IsIndeterminate=true;DownloadProgress.Visibility=Visibility.Visible;
        try{await action(operation.Token);}
        catch(OperationCanceledException)
        {
            DownloadStatus.Text=closeRequested?"Download cancelled.":"Microsoft did not respond in time. Retry or use its official website.";
            if(!closeRequested)ShowRecovery(loading);
        }
        catch(Exception ex)
        {
            DownloadStatus.Text=ex.Message;
            ShowRecovery(loading);
        }
        finally
        {
            Disc.Visibility=Visibility.Collapsed;
            operation.Dispose();operation=null;DownloadProgress.Visibility=Visibility.Collapsed;
            LanguagesChoice.IsEnabled=catalogue is not null;RetryCatalogue.IsEnabled=DirectLinkBox.IsEnabled=true;
            RefreshStart();
            if(Downloaded is not null)DialogResult=true;else if(closeRequested)Close();
        }
    }
    private void ShowRecovery(bool showLink)
    {
        RecoveryActions.Visibility=Visibility.Visible;DownloadHint.Visibility=Visibility.Collapsed;
        if(showLink){catalogue=null;LanguageSelection.Visibility=Visibility.Collapsed;ManualLinkPanel.Visibility=Visibility.Visible;}
        Height=Math.Min(560,SystemParameters.WorkArea.Height);
    }
    private async Task LoadCatalogue()=>await Work(async ct=>
    {
        DownloadStatus.Text="Getting Microsoft's available languages…";
        ShowCatalogue(await service.Catalogue(ct));
    },true);
    private void RefreshStart()=>DownloadStart.IsEnabled=operation is null&&(catalogue is not null||!string.IsNullOrWhiteSpace(DirectLinkBox.Text));
    private void DirectLinkChanged(object sender,TextChangedEventArgs e){if(DownloadStart is not null)RefreshStart();}
    private async void RetryClick(object sender,RoutedEventArgs e)=>await LoadCatalogue();
    private async void DownloadClick(object sender,RoutedEventArgs e)=>await Work(async ct=>
    {
        DownloadStatus.Text="Getting your download link from Microsoft…";
        var link=catalogue is not null&&LanguagesChoice.SelectedItem is IsoLanguage language
            ?await service.Resolve(catalogue,language,ct):MicrosoftIso.DirectLink(DirectLinkBox.Text);
        var save=new SaveFileDialog{Filter="Windows ISO|*.iso",FileName=link.FileName,Title="Save your Microsoft Windows ISO",OverwritePrompt=false};
        while(true)
        {
            if(save.ShowDialog(this)!=true){DownloadStatus.Text="Download not started. Choose Download ISO when you’re ready.";return;}
            if(!File.Exists(save.FileName))break;
            MessageBox.Show(this,"That ISO already exists. Choose another filename to keep it unchanged.","Keep existing ISO",MessageBoxButton.OK,MessageBoxImage.Information);
        }
        var manual=ManualLinkPanel.Visibility;
        var languagePanel=LanguageSelection.Visibility;
        BeginTransfer();
        try
        {
            var result=await service.Download(link,save.FileName,new Progress<IsoDownloadProgress>(p=>
            {
                if(operation?.Token!=ct || ct.IsCancellationRequested || Downloaded!=null)return;
                ShowDownloadProgress(p);
            }),ct);
            await FinishTransfer(result,ct);
        }
        finally{ManualLinkPanel.Visibility=manual;LanguageSelection.Visibility=languagePanel;}
    });
    internal async Task FinishTransfer(IsoDownloadResult result,CancellationToken ct)
    {
        Downloaded=result;
        DownloadProgress.Value=100;Disc.Update(100);
        DownloadStatus.Text="100% · ISO saved";
        DownloadClose.Content="Close";
        // Closing during the reflection skips only the visual feedback.
        try{await Task.Delay(Disc.Shine(),ct);}
        catch(OperationCanceledException) when(ct.IsCancellationRequested){}
    }
    internal void BeginTransfer()
    {
        DownloadProgress.Visibility=Visibility.Visible;
        ManualLinkPanel.Visibility=LanguageSelection.Visibility=RecoveryActions.Visibility=Visibility.Collapsed;
        DownloadProgress.IsIndeterminate=false;DownloadProgress.Value=0;
        DownloadStatus.Text="Starting the Windows 11 download…";
        Disc.Height=Math.Clamp(ActualHeight-262,88,220);
        Disc.Width=Disc.Height*284/256;
        Disc.Update(0);Disc.Visibility=Visibility.Visible;
    }
    internal void ShowDownloadProgress(IsoDownloadProgress progress)
    {
        if(progress.Total<=0 || progress.Bytes<0 || progress.Bytes>progress.Total)return;
        var percent=(int)Math.Floor(100d*progress.Bytes/progress.Total);
        DownloadProgress.Value=percent;Disc.Update(percent);
        DownloadStatus.Text=percent==100?"100% · Checking the ISO…":
            $"Downloading Windows 11 · {percent}% · {progress.Bytes/1073741824d:0.00} of {progress.Total/1073741824d:0.00} GB";
    }

    private void OnClosing(object? sender,CancelEventArgs e)
    {
        if(operation is null)return;
        e.Cancel=true;closeRequested=true;operation.Cancel();
        if(Downloaded is null)DownloadStatus.Text="Stopping and removing the incomplete download…";
    }
    private void CloseClick(object sender,RoutedEventArgs e)=>Close();
    private void WebsiteClick(object sender,RoutedEventArgs e)
    {
        try{Process.Start(new ProcessStartInfo(MicrosoftIso.DownloadPage){UseShellExecute=true});}
        catch(Exception ex){DownloadStatus.Text="Could not open your browser: "+ex.Message;}
    }
}
