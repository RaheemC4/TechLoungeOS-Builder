using System;
using System.IO;
using System.Windows;

namespace BuilderSetup;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        bool removing = e.Args.Length == 1 && e.Args[0] == "--uninstall";
        if (!removing && e.Args.Length > 0) { Shutdown(2); return; }
        var programs = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var target = Path.Combine(local, "Programs", InstallRecord.Product);
        var window = new SetupWindow(new Deployment(InstallRecord.Key, programs), target, removing);
        window.Show();
    }
}
