using System.Windows;
using System.Windows.Controls;
using TechLoungeOS;

internal static class RecentIsoChecks
{
    private static void Require(bool result,string message)
    {
        if(!result)throw new IOException(message);
    }

    internal static void Run()
    {
        var root=Directory.CreateTempSubdirectory("Builder-Recent-");
        var name=Path.Combine(root.FullName,"image (copy).ISO");
        var moved=Path.Combine(root.FullName,"moved.iso");
        var config=Path.Combine(root.FullName,"local","recent-iso.json");
        var store=new RecentIsoStore(config);
        var window=new MainWindow(false,store);
        try
        {
            void Refresh()=>WindowsImageUpdateUiChecks.Wait(window.RefreshRecent());
            var card=(FrameworkElement)window.FindName("RecentCard");
            var hint=(TextBlock)window.FindName("RecentHint");
            var edition=(ComboBox)window.FindName("Editions");
            var title=(TextBlock)window.FindName("StepTitle");
            void Click(string id)=>((Button)window.FindName(id)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(store.Read()==null && !File.Exists(config),"Startup must not create a cache.");
            window.NavigateSide(true);
            Require(((FrameworkElement)window.FindName("SourcePage")).Visibility==Visibility.Visible,"Forward skipped an empty ISO step.");
            Require(((TextBox)window.FindName("OutputPath")).Text==IsoLocation.DefaultPath() &&
                IsoLocation.DefaultName=="WINDOWS 11.ISO","ISO default location or name is incorrect.");
            Require(IsoLocation.RevealCommand(name)==null,"Explorer would launch for a missing ISO.");
            File.WriteAllText(name,"1234");
            Require(IsoLocation.RevealCommand(name)?.Arguments=="/select,\""+name+"\"","Explorer selection lost its quoted path.");
            var original=IsoStamp.Capture(name)??throw new IOException("No source identity.");
            Require(store.Remember(name,original),"Last-open storage failed.");
            var entry=new RecentIsoStore(config).Read()??throw new IOException("Reopen failed.");
            Require(entry.State()=="ready"&&entry.Path==name,"File identity was lost across launches.");
            Refresh();
            Require(card.Visibility==Visibility.Visible&&((TextBlock)window.FindName("RecentName")).Text==Path.GetFileName(name),"No recent file card.");
            Require(hint.Text.StartsWith(root.FullName+" · ")&&Equals(hint.ToolTip,name),"Recent ISO lost the parent folder or full path.");
            // Same length, restored timestamp and same file. A normal overwrite must still be detected.
            var time=File.GetLastWriteTimeUtc(name);
            Thread.Sleep(30);
            File.WriteAllText(name,"4321");
            File.SetLastWriteTimeUtc(name,time);
            Require(entry.State()=="changed","Same-size modified file reused.");
            Refresh();
            Require(hint.Text.Contains("changed"),"Missing change guidance.");
            File.Move(name,moved);Refresh();
            Require(entry.State()=="missing"&&hint.Text.Contains("unavailable"),"Moved file was still offered.");
            File.WriteAllText(name,"1234");File.SetLastWriteTimeUtc(name,time);
            Require(entry.State()=="changed","Same-name replacement reused.");
            File.Delete(name);
            Require(entry.State()=="missing","Deleted file reused.");
            var replacement=IsoStamp.Capture(moved)!;
            Require(store.Remember(moved,replacement)&&!store.Forget(entry.Id),"An old shortcut deleted a newer one.");
            Refresh();Click("ForgetRecent");
            Require(((FrameworkElement)window.FindName("ForgetOverlay")).Visibility==Visibility.Visible&&
                ((TextBlock)window.FindName("ForgetLocation")).Text==moved&&File.Exists(config),"Forget requires confirmation of the specific file.");
            Click("CancelForget");
            Require(store.Read()?.Path==moved,"Cancel removed the shortcut.");
            Click("ForgetRecent");Click("ConfirmForget");
            Require(File.Exists(moved)&&!File.Exists(config),"Forget must only remove the shortcut.");
            File.WriteAllText(config,"not JSON");Refresh();Require(card.Visibility==Visibility.Collapsed,"Corrupt storage should be ignored.");
            Require(!store.Remember(@"\\example\share\not-local.iso",replacement),"A network path was remembered.");
            Require(!store.Remember(Path.ChangeExtension(moved,"txt"),replacement),"A non-ISO path was remembered.");
            edition.ItemsSource=new[]{new Edition(1,"Windows 11 Pro","9","10.0.26200.9457")};edition.SelectedIndex=0;
            window.NavigateSide(true);var first=title.Text;
            window.NavigateSide(true);var second=title.Text;
            Require(first!=second,"Forward did not change steps.");
            window.NavigateSide(false);Require(title.Text==first,"Back did not restore the visited step.");
            window.NavigateSide(true);Require(title.Text==second,"Forward did not restore history.");
            window.NavigateSide(true);window.NavigateSide(true);window.NavigateSide(true);
            Require(title.Text=="Finish","Forward must stop at Finish.");
            Click("ResetChoicesButton");Click("ConfirmReset");window.NavigateSide(false);
            Require(title.Text=="Windows image","Reset must clear navigation history.");
            var apps=RecommendedApps.All.Where(a=>!RecommendedApps.IncludedInIso(a.Id))
                .Append(new("VLC","VideoLAN.VLC","Latest")).Append(new("OBS","OBSProject.OBSStudio","Latest")).ToArray();
            foreach(var app in apps)
            {
                var icon=AppArtwork.Get(app);
                Require(icon.IsCompletedSuccessfully && icon.Result?.PixelWidth>=24,"Missing embedded artwork for "+app.Id);
                Require(ReferenceEquals(icon,AppArtwork.Get(app with{Version="2.0.0"})),"Duplicate artwork request for "+app.Id);
            }
            Console.WriteLine($"PASS {apps.Length} offline icons with version-independent lookup, ISO output location and Explorer selection.");
            PcUpgradeChecks.Run();
            Console.WriteLine("PASS desktop recent shortcut, identity checks, move, delete, replacement, forget, malformed storage and side navigation.");
        }
        finally
        {
            window.Close();
            foreach(var file in new[]{name,moved,config})if(File.Exists(file))File.Delete(file);
            if(Directory.Exists(Path.GetDirectoryName(config)))Directory.Delete(Path.GetDirectoryName(config)!);
            root.Delete();
        }
    }
}
