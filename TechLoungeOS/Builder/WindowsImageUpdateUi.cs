using System.Globalization;
using System.Windows;

namespace TechLoungeOS;

public partial class MainWindow
{
    private static readonly CultureInfo VersionDateCulture=CultureInfo.GetCultureInfo("en-GB");
    private static string BuildNumber(Version version)=>version.Build+"."+version.Revision;
    private static string PublishedDate(DateOnly? date)=>date?.ToString("dd/MM/yyyy",VersionDateCulture)??"Release date unavailable";
    internal bool IncludeWindowsUpdate {get;private set;}
    private string? availableTarget;
    private static void HighlightUpdate(FrameworkElement action)
    {
        if(!SystemParameters.ClientAreaAnimation||SystemParameters.HighContrast)return;
        action.BeginAnimation(OpacityProperty,new System.Windows.Media.Animation.DoubleAnimation(1,.72,TimeSpan.FromMilliseconds(460)){
            AutoReverse=true,RepeatBehavior=new System.Windows.Media.Animation.RepeatBehavior(2),FillBehavior=System.Windows.Media.Animation.FillBehavior.Stop});
    }
    private void ChooseIsoUpdate(object sender,RoutedEventArgs e)
    {
        if(running || (!IncludeWindowsUpdate&&availableTarget==null))return;
        IncludeWindowsUpdate=!IncludeWindowsUpdate;
        UpdateOfferButton();
        WindowsVersionStatus.Text=IncludeWindowsUpdate
            ?$"{availableTarget} added to your build. Builder checks the image before applying updates."
            :"No Windows update selected. Your original ISO is unchanged.";
    }
    private void UpdateOfferButton()
    {
        UpdateWindowsImage.Visibility=availableTarget!=null||IncludeWindowsUpdate?Visibility.Visible:Visibility.Collapsed;
        UpdateWindowsImage.Content=IncludeWindowsUpdate?"Added to build · Undo":$"Add {availableTarget} to build";
    }
    private void ResetWindowsVersionStatus()
    {
        if(WindowsVersionStatus is null)return;
        var valid=Editions.SelectedItem is Edition edition && Version.TryParse(edition.Version,out var _);
        var version=valid?Version.Parse(((Edition)Editions.SelectedItem).Version):null;
        WindowsUpdatesSection.Visibility=version==null?Visibility.Collapsed:Visibility.Visible;
        IsoCheckCaption.Text="Check this ISO for updates";
        availableTarget=null;UpdateOfferButton();
        WindowsCurrentName.Text=version is null?"Choose a Windows edition":WindowsReleaseCatalog.DisplayName(version);
        WindowsCurrentDetails.Text=version is null?"Import an ISO to begin.":"Build "+BuildNumber(version)+"\nRelease date not checked";
        WindowsLatestLabel.Text="Latest supported build";WindowsLatestName.Text="Not checked yet";WindowsLatestDetails.Text="Check for compatible Windows updates.";
        WindowsVersionChecked.Text="";WindowsNewRelease.Text="";WindowsNewRelease.Visibility=Visibility.Collapsed;
        WindowsVersionStatus.Text=version is null?"Import an ISO and choose an edition to check its Windows version.":"Check to look up compatible updates and Microsoft’s published release dates.";
        if(WindowsVersionCheck is not null)WindowsVersionCheck.IsEnabled=!running && !recoveryRequired && Editions.SelectedItem is Edition;
    }
    private async void WindowsVersionCheckClick(object sender,RoutedEventArgs e)=>await CheckWindowsVersionDetails(WindowsUpdateDownload.CheckDetails);
    internal Task CheckWindowsVersion(Func<Version,CancellationToken,Task<WindowsReleaseCatalog.Release>> check)=>
        CheckWindowsVersionDetails(async (version,ct)=>new(await check(version,ct),null,null,DateTimeOffset.UtcNow));
    // Metadata only. Looking up versions and dates never downloads servicing packages.
    internal async Task CheckWindowsVersionDetails(Func<Version,CancellationToken,Task<WindowsReleaseCatalog.VersionReport>> check)
    {
        if(running || recoveryRequired || !SourceCurrent())return;
        if(Editions.SelectedItem is not Edition edition || edition.Architecture!="9" || !Version.TryParse(edition.Version,out var version) || version.Major!=10 || version.Minor!=0 || version.Build<22000 || version.Revision<0)
        {WindowsVersionStatus.Text="Choose a Windows 11 x64 edition with a complete version before checking for Windows updates.";return;}
        ResetWindowsVersionStatus();cancellation=new CancellationTokenSource();SetBusy(true);
        IsoCheckCaption.Text="Checking this ISO…";
        Status.Text=WindowsVersionStatus.Text="Checking Windows update information…";
        try
        {
            var report=WindowsUpgradeRules.ForEdition(await check(version,cancellation.Token),edition.EditionId);cancellation.Token.ThrowIfCancellationRequested();
            if(edition!=Editions.SelectedItem as Edition)return;
            var release=report.LatestCompatible;
            if(release.Version.Major!=version.Major || release.Version.Minor!=version.Minor || release.Version.Build!=version.Build || (report.Current is not null && report.Current.Version!=version))
                throw new IOException("Microsoft’s result does not match the selected Windows release.");
            WindowsCurrentName.Text="Windows 11 "+release.Name;
            WindowsCurrentDetails.Text="Build "+BuildNumber(version)+"\n"+(report.Current is null?"Release date unavailable":"Released "+PublishedDate(report.Current.Published));
            var offered=report.Upgrade?.Target??release;
            var warning=WindowsUpdateMigrations.Warning(edition,offered.Version,report.Upgrade?.RuleId);
            availableTarget=warning is null && offered.Version>version?(offered.Name==release.Name?"build "+BuildNumber(offered.Version):offered.Name):null;
            if(availableTarget==null)IncludeWindowsUpdate=false;
            UpdateOfferButton();
            if(availableTarget!=null&&!IncludeWindowsUpdate)HighlightUpdate(UpdateWindowsImage);
            WindowsLatestLabel.Text=offered.Version>version?"Update available":"Latest supported build";
            WindowsLatestName.Text="Windows 11 "+offered.Name;
            WindowsLatestDetails.Text="Build "+BuildNumber(offered.Version)+" · "+offered.KnowledgeBase+"\nReleased "+PublishedDate(offered.Published);
            WindowsVersionChecked.Text="Checked "+report.CheckedAt.ToLocalTime().ToString("dd/MM/yyyy 'at' HH:mm",VersionDateCulture);
            WindowsVersionStatus.Text=warning??(report.Upgrade is { } upgrade
                ?$"Recommended upgrade via Microsoft’s enablement package. Builder checks that your changes are preserved."
                :release.Version>version
                ? $"Recommended update · {release.KnowledgeBase} (build {BuildNumber(release.Version)})."
                : "Your ISO is up to date for this Windows release.");
            if(report.NewestFeature is { } newer && string.CompareOrdinal(newer.Name,offered.Name)>0)
            {
                WindowsNewRelease.Text=$"Microsoft also lists {newer.Name}. Builder has no supported upgrade to that release for this image.";
                WindowsNewRelease.Visibility=Visibility.Visible;
            }
            Status.Text="Windows version checked. Your ISO is unchanged.";
        }
        catch(OperationCanceledException){Status.Text=WindowsVersionStatus.Text="Windows update check cancelled. Your ISO is unchanged.";}
        catch(Exception error){Status.Text=WindowsVersionStatus.Text="Windows update check failed: "+error.Message;}
        finally{IsoCheckCaption.Text="Check this ISO for updates";cancellation.Dispose();cancellation=null;SetBusy(false);}
    }
}
