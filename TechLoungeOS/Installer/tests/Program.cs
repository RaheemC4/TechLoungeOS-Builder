using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using BuilderSetup;

static class Program
{
    static void Expect(bool pass, string label)
    {
        if (!pass) throw new Exception(label);
        Console.WriteLine("PASS " + label);
    }
    static void Blocked(Action attempt, string label)
    {
        try { attempt(); }
        catch (IOException) { Expect(true, label); return; }
        throw new Exception("Expected refusal: " + label);
    }

    static void ClickAndWait(SetupWindow window, string completedHeading)
    {
        var frame = new DispatcherFrame();
        var timeout = DateTime.UtcNow.AddMinutes(2);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
        timer.Tick += (_, _) =>
        {
            if (window.Actions.Visibility == Visibility.Visible || DateTime.UtcNow > timeout)
                frame.Continue = false;
        };
        // Let WPF dispatch the click and its progress callbacks on the UI thread.
        window.Dispatcher.BeginInvoke(new Action(() =>
            window.Primary.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent))));
        timer.Start();
        try { Dispatcher.PushFrame(frame); }
        finally { timer.Stop(); }
        Expect(window.Heading.Text == completedHeading && window.Percent.Text == "100%",
            completedHeading + " via the window action " + window.Notice.Text);
    }

    [STAThread]
    public static int Main(string[] args)
    {
        try { Run(args); return 0; }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }

    static void Run(string[] args)
    {
        var host = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var exe = Assembly.ReflectionOnlyLoadFrom(Path.GetFullPath(args[0]));
        Stream Payload() => exe.GetManifestResourceStream("Builder.zip");
        var evidence = Deployment.LocalFolder(Path.GetFullPath(args[1]));
        if (Directory.Exists(evidence)) throw new IOException("Test folder already used.");
        Directory.CreateDirectory(evidence);
        var root = Path.Combine(evidence, "Édition & tests", "My Builder");
        var key = @"Software\TechLoungeOS\SetupTests-" + Guid.NewGuid().ToString("N");
        var menu = Path.Combine(evidence, "Menu");
        var deploy = new Deployment(key, menu);
        var link = Path.Combine(menu, InstallRecord.Product + ".lnk");
        void Capture(SetupWindow window, string name, int width = 674, double scale = 1, int height = 1024)
        {
            window.FitScreen(width, height);
            var visual = (FrameworkElement)window.Content;
            visual.Width = width;
            // Detached windows have no message pump to flush child layout changes.
            visual.UpdateLayout();
            window.Surface.InvalidateMeasure();
            visual.InvalidateMeasure();
            visual.Measure(new Size(width, height));
            var size = new Size(width, Math.Ceiling(visual.DesiredSize.Height));
            if (size.Height > height) throw new Exception("Window exceeds work area");
            visual.Arrange(new Rect(size));
            visual.UpdateLayout();
            if (window.Actions.Visibility == Visibility.Visible)
            {
                foreach (var button in new[] { window.Primary, window.Secondary })
                {
                    if (button.Visibility == Visibility.Collapsed) continue;
                    var bounds = button.TransformToAncestor(visual).TransformBounds(new Rect(button.RenderSize));
                    if (bounds.Width < 40 || bounds.Height < 20 || bounds.Left < 0 || bounds.Right > size.Width ||
                        bounds.Top < 0 || bounds.Bottom > size.Height)
                        throw new Exception("Clipped button on " + name + " " + bounds + " in " + size);
                }
            }
            var result = new RenderTargetBitmap((int)Math.Ceiling(width * scale), (int)Math.Ceiling(size.Height * scale),
                scale * 96, scale * 96, PixelFormats.Pbgra32);
            result.Render(visual);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(result));
            using var output = File.Create(Path.Combine(evidence, name + ".png"));
            png.Save(output);
        }

        var size = new Space(new long[]{1,4096,4097},4096,16384);
        Expect(size.Bytes == 8194 && size.Required == 16384 && size.Shortfall == 0, "allocation rounds per file, exact fit accepted");
        Blocked(()=>Deployment.LocalFolder(@"C:\"), "drive root");
        Blocked(()=>Deployment.LocalFolder(@"C:\one\..\two"), "parent traversal");
        Blocked(()=>Deployment.LocalFolder(@"\\server\folder"), "network destination");
        Blocked(()=>InstallRecord.Child(root, @"..\surprise"), "outside file in receipt");
        Blocked(()=>InstallRecord.Child(root, @"bin\app.exe:secret"), "stream in receipt");

        using var package = new Package(Payload());
        var install = new SetupWindow(deploy, root, false, Payload());
        var actual = Space.Read(root, package.Lengths);
        Expect(install.Primary.IsEnabled && install.Bytes.Text == Space.Exact(actual.Required) && install.Notice.Text.Length == 0,
            "live free space, exact allocation, no success warning");
        Console.WriteLine("Package " + actual.Bytes + " / allocation " + actual.Required + " / free " + actual.Free);
        var sample = Path.Combine(Path.GetPathRoot(evidence), "Apps", InstallRecord.Product);
        if (!Directory.Exists(sample)) install.Folder.Text = sample;
        Capture(install, "install");
        var defaultFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs", "Builder-test-" + Guid.NewGuid().ToString("N"));
        install.Folder.Text = defaultFolder;
        var other = Space.Read(defaultFolder, package.Lengths);
        Expect(install.FreeLabel.Text=="Free on " + defaultFolder.Substring(0,2) && install.Bytes.Text==Space.Exact(other.Required)
            && install.FreeBytes.Text.Length > 0, "changing drives recalculates allocation and refreshes free space");
        install.Folder.Text = Path.Combine(evidence, new string('x', 66), "My Builder");
        Capture(install, "long-path", 530, 1.5);
        install.Folder.Text = Directory.Exists(sample) ? root : sample;
        var shortage = new Space(package.Lengths,4096,0);
        install.ShowSpace(new Space(package.Lengths,4096,128L * 1024 * 1024), "D:");
        Capture(install, "insufficient");
        var low = new Space(package.Lengths,4096,shortage.Required - 1);
        install.ShowSpace(low, "D:");
        Expect(!install.Primary.IsEnabled && install.Notice.Text.Contains("1 byte") && install.Available.Foreground == install.Resources["Alert"],
            "one byte short blocks install and changes free-space colour");
        Capture(install, "one-byte");
        Capture(install, "compact", 460, 1.5, 410);
        var contrast = new SetupWindow(deploy, root, false, Payload());
        contrast.ApplyContrast();
        contrast.ShowSpace(low, "D:");
        Capture(contrast, "contrast");
        contrast.Close();
        install.ShowSpace(new Space(package.Lengths,4096,shortage.Required), "D:");
        Expect(install.Primary.IsEnabled && install.Available.Foreground == install.Resources["Ink"] &&
            install.Notice.Visibility == Visibility.Collapsed, "recheck clears alert on exact fit");
        install.Folder.Text = evidence;
        Expect(!install.Primary.IsEnabled, "nonempty folder refused");
        install.Folder.Text = root;
        Expect(install.Primary.IsEnabled, "new folder selectable");
        install.Begin();
        install.SetProgress(64);
        install.FitScreen(674,1024);
        install.DrawMotion(.6);
        var upper = install.UpperPlate.Y;
        install.DrawMotion(1.2);
        Expect((!SystemParameters.ClientAreaAnimation || SystemParameters.HighContrast ||
                Math.Abs(upper-install.UpperPlate.Y) > 1) && install.Percent.Text == "64%",
                "setup animation leaves the real progress untouched");
        Capture(install, "progress");
        var percent = -1;
        Directory.CreateDirectory(menu);
        File.WriteAllText(link, "original shortcut");
        var extra = Path.Combine(menu, InstallRecord.Product + " (Desktop).lnk");
        deploy.Install(root,package,p => { if (p < percent || p >= 100) throw new Exception("Premature progress"); percent=p; });
        Expect(deploy.Installed == root && percent == 99 && File.Exists(extra), "custom location, Start menu and registration");
        Expect(File.ReadAllText(link) == "original shortcut", "existing Start shortcut kept");
        using (var record = Registry.CurrentUser.OpenSubKey(key))
        {
            var files = InstallRecord.Files(record);
            Expect(files.Count == package.Files.Count && files.All(x => InstallRecord.FileHash(Path.Combine(root,x.Key)) == x.Value),
                "read back every installed file and compare to the uninstall index");
            Expect((string)record.GetValue("UninstallString") == "\"" + Path.Combine(root, "Uninstall.exe") + "\"", "quoted uninstall path");
        }
        install.Finish(false);
        install.DrawMotion(2);
        Expect(install.Success.Visibility==Visibility.Visible && install.TickScale.ScaleX==1 &&
               install.Highlight.Opacity==0 && install.Percent.Text=="100%","installation settles with a check mark");
        Expect(install.Description.Text.Contains("Builder (Desktop)"), "finish identifies the separate Start shortcut");
        Capture(install, "installed");
        install.Close();
        var removal = new SetupWindow(deploy, "", true);
        Expect(removal.Location.Text == root && removal.Kept.Visibility == Visibility.Visible, "custom uninstall screen");
        Capture(removal, "uninstall");
        Capture(removal, "small150", 515, 1.5);
        var personal = Path.Combine(root,"My ISO.iso");
        File.WriteAllText(personal,"unrelated test file");
        var changed = Path.Combine(root,"Notices","Manrope.txt");
        File.WriteAllText(changed,"edited copy");
        var main = Path.Combine(root, InstallRecord.Main);
        using (File.Open(main, FileMode.Open, FileAccess.Read, FileShare.None))
            Blocked(()=>deploy.Uninstall(root,_=>{}), "locked file stops removal");
        Expect(deploy.Installed == root && package.Files.Keys.All(name=>File.Exists(Path.Combine(root,name))), "lock preflight keeps all files");
        Expect(deploy.Uninstall(root,_=>{}) && File.ReadAllText(personal) == "unrelated test file" && File.ReadAllText(changed) == "edited copy",
            "uninstall kept unrelated and modified files");
        Expect(!File.Exists(main) && !File.Exists(extra) && File.ReadAllText(link) == "original shortcut" && deploy.Installed == null && Directory.GetFiles(root,"*",SearchOption.AllDirectories).Length == 2,
            "managed files, shortcut and isolated registration removed");
        removal.Begin();
        removal.Finish(true);
        removal.DrawMotion(2);
        Expect(removal.Success.Visibility==Visibility.Visible && removal.Highlight.Opacity==0,"uninstall animation settles");
        Capture(removal, "removed");
        removal.Close();
        var rollback = Path.Combine(evidence, "Interrupted");
        Blocked(()=>deploy.Install(rollback, package, _=>throw new IOException("simulated interrupted copy")), "interrupted copy");
        Expect(!Directory.Exists(rollback) && deploy.Installed == null, "partial install rolled back");
        var clean = Path.Combine(evidence, "Clean install");
        var ui = new SetupWindow(deploy, clean, false, Payload());
        ClickAndWait(ui, "Builder is ready");
        ui.Close();
        var cancel = new SetupWindow(deploy, "", true);
        cancel.Secondary.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        Expect(File.Exists(Path.Combine(clean, InstallRecord.Main)) && deploy.Installed == clean, "cancel keeps installation");
        var uninstall = new SetupWindow(deploy, "", true);
        ClickAndWait(uninstall, "Builder removed");
        uninstall.Close();
        Expect(!Directory.Exists(clean) && !File.Exists(extra) && deploy.Installed == null, "clean removal deletes only the app folder and own shortcut");
        host.Shutdown();
    }
}
