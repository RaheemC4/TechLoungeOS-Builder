using System;
using System.Diagnostics;
using System.IO;

namespace TechLoungeOS.FirstLogin
{
    internal static class Checks
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hwnd,int message,IntPtr w,IntPtr l);
        [STAThread]
        private static int Main(string[] args)
        {
            try{return Run(args);}
            catch(Exception error){Directory.CreateDirectory(args[0]);File.WriteAllText(Path.Combine(args[0],"failure.txt"),error.ToString());return 1;}
        }
        private static int Run(string[] args)
        {
            if(args.Length<3 || args[2]!="--logical")SetupProgress.SetProcessDPIAware();
            System.Windows.Forms.Application.EnableVisualStyles();
            System.Windows.Forms.Application.SetCompatibleTextRenderingDefault(false);
            string root=args[0];Directory.CreateDirectory(root);
            var powerCalls=new System.Collections.Generic.List<uint>();
            var power=new InstallerActivity(flags=>{powerCalls.Add(flags);return 0x80000002;});
            if(!power.Active)throw new Exception("A successful installer power request was lost.");
            power.Dispose();power.Dispose();
            if(powerCalls.Count!=3 || powerCalls[0]!=0x80000001 || powerCalls[1]!=0x80000003 || powerCalls[2]!=0x80000002)
                throw new Exception("Setup must prevent only idle sleep and restore the previous thread request exactly once.");
            powerCalls.Clear();
            using(var failed=new InstallerActivity(flags=>{powerCalls.Add(flags);return 0;}))
                if(failed.Active)throw new Exception("A rejected power request was reported as active.");
            if(powerCalls.Count!=1)throw new Exception("A rejected request must not clear an unrelated power request.");
            powerCalls.Clear();
            try {
                using(var activity=new InstallerActivity(flags=>{powerCalls.Add(flags);return 0x80000000;}))
                    throw new IOException("Inert child-start failure fixture");
            }catch(IOException){}
            if(powerCalls.Count!=3 || powerCalls[2]!=0x80000000)
                throw new Exception("A failed installer launch must release the idle-sleep request.");
            File.WriteAllText(Path.Combine(root,"installer-power-checks.txt"),"Idle sleep only, previous state restored, rejection and exceptional exit passed with an inert API delegate.");
            int probes=0,waited=0;
            if(!DesktopReady.Wait(()=>++probes>=3,ms=>waited+=ms,3000) || probes!=6 || waited!=1250)
                throw new Exception("Installers must wait for four consecutive desktop-ready observations.");
            probes=0;waited=0;
            if(DesktopReady.Wait(()=>++probes%4!=0,ms=>waited+=ms,2000) || probes!=8 || waited!=2000)
                throw new Exception("An unstable desktop must not start installers or wait indefinitely.");
            probes=0;waited=0;
            if(DesktopReady.Wait(()=>{probes++;return false;},ms=>waited+=ms,1000) || probes!=4 || waited!=1000)
                throw new Exception("A missing desktop must remain a bounded, retryable state.");
            File.WriteAllText(Path.Combine(root,"desktop-gate-checks.txt"),"stable, unstable and missing shell checks passed without probing or changing the host desktop");
            string log=Path.Combine(root,"bootstrap.log");
            string token=@"O'Brien 测试 \ ""quoted"" end\";
            int code=Launcher.RunHidden(args[1],Launcher.Quote(token),root,log);
            if(code!=17)throw new Exception("Child exit code was not retained.");
            string content=File.ReadAllText(log);
            if(!content.Contains("console=0")||!content.Contains("stderr-drained")||!content.Contains(token))throw new Exception("A console was attached, output was lost or Unicode/quoting changed.");
            using(var active=new FileStream(log+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None))
            {
                // A nonexistent child proves a duplicate exits before launching.
                if(Launcher.RunHidden(Path.Combine(root,"must-not-run.exe"),"",root,log)!=0)throw new Exception("Concurrent launch did not leave the active invocation alone.");
                if(File.ReadAllText(log)!=content)throw new Exception("Concurrent launch altered the active log.");
            }
            string common=Path.Combine(root,"common");string local=Path.Combine(root,"local");
            string modules=Environment.GetEnvironmentVariable("PSModulePath");
            try {
                Environment.SetEnvironmentVariable("PSModulePath",Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"PowerShell","7","Modules"));
                string moduleLog=Path.Combine(root,"module-path.log");
                string shell=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),"WindowsPowerShell","v1.0","powershell.exe");
                if(Launcher.RunHidden(shell,"-NoProfile -NonInteractive -Command \"(Get-Command Get-FileHash).Module.Path\"",root,moduleLog)!=0 ||
                    File.ReadAllText(moduleLog).IndexOf(@"WindowsPowerShell\v1.0\Modules\Microsoft.PowerShell.Utility",StringComparison.OrdinalIgnoreCase)<0)
                    throw new Exception("Inherited PowerShell 7 modules prevented the native Windows helper loading its checksum command.");
            }finally{Environment.SetEnvironmentVariable("PSModulePath",modules);}
            using(var identity=System.Security.Principal.WindowsIdentity.GetCurrent())
            {
                if(identity.User.Value!="S-1-5-18")
                    foreach(var mode in new[]{new[]{"--machine-setup"},new[]{"--machine-installer","Office"}})
                    {
                        try{Launcher.Machine(common,mode);throw new Exception("An ordinary user reached the machine installer.");}
                        catch(UnauthorizedAccessException){}
                    }
                if(!new System.Security.Principal.WindowsPrincipal(identity).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator))
                {
                    try{Launcher.RegisterSetup(common);throw new Exception("An ordinary user reached elevated setup registration.");}catch(UnauthorizedAccessException){}
                }
            }
            string selected=Path.Combine(local,"Wallpapers","selected.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(selected));File.WriteAllText(selected,"waterfall.ice");
            string wallpaper=Path.Combine(common,"TechLoungeOS","Wallpapers");Directory.CreateDirectory(wallpaper);
            if(Launcher.RefreshWallpaper(common,local)!=0)throw new Exception("Missing optional wallpaper helper must leave completed setup alone.");
            File.Copy(args[1],Path.Combine(wallpaper,"Personalise.exe"));
            if(Launcher.RefreshWallpaper(common,local)!=17)throw new Exception("Wallpaper refresh result was lost.");
            string refreshLog=File.ReadAllText(Path.Combine(local,"wallpaper-refresh.log"));
            if(!refreshLog.Contains("--refresh") || !refreshLog.Contains("console=0"))throw new Exception("Wallpaper repair must request only a hidden managed-frame refresh.");
            var timer=Stopwatch.StartNew();
            if(Launcher.RunHidden(args[1],"--wait",root,Path.Combine(root,"bounded.log"),200)!=124 || timer.ElapsedMilliseconds>5000)throw new Exception("Only the bounded helper must stop when its deadline expires.");
            string folder=Path.Combine(common,"TechLoungeOS","TechLoungeTweaks");Directory.CreateDirectory(folder);File.WriteAllText(Path.Combine(folder,"TechLoungeTweaks.exe"),"inert; never launched");
            string runtime=Path.Combine(folder,"WebView2Runtime");Directory.CreateDirectory(runtime);
            try{Launcher.Tweaks(common,local);throw new Exception("Missing runtime should fail before launch.");}catch(FileNotFoundException){}
            File.WriteAllText(Path.Combine(runtime,"msedgewebview2.exe"),"inert; never launched");
            ProcessStartInfo info=Launcher.Tweaks(common,local);
            var elevation=Launcher.TweaksElevation(Path.Combine(root,"FirstLogin.exe"));
            if(!elevation.UseShellExecute || elevation.Verb!="runas" || elevation.Arguments!="--open-tweaks" || elevation.FileName!=Path.Combine(root,"FirstLogin.exe"))throw new Exception("Explicit Tweaks click must elevate its integration launcher before selecting the private runtime.");
            if(!info.UseShellExecute||info.FileName!=Path.Combine(folder,"TechLoungeTweaks.exe")||Environment.GetEnvironmentVariable("WEBVIEW2_BROWSER_EXECUTABLE_FOLDER")!=runtime||Environment.GetEnvironmentVariable("WEBVIEW2_USER_DATA_FOLDER")!=Path.Combine(local,"TechLoungeOS","WebView2"))throw new Exception("Private runtime or normal explicit-click elevation was not retained.");
            string stableRuntime=Path.Combine(common,"TechLoungeOS","WebView2Runtime");Directory.Move(runtime,stableRuntime);
            Directory.Move(folder,folder+".previous");Directory.CreateDirectory(folder);File.WriteAllText(Path.Combine(folder,"TechLoungeTweaks.exe"),"updated inert fixture");
            Launcher.Tweaks(common,local);
            if(Environment.GetEnvironmentVariable("WEBVIEW2_BROWSER_EXECUTABLE_FOLDER")!=stableRuntime || !File.Exists(Path.Combine(stableRuntime,"msedgewebview2.exe")))throw new Exception("Replacing the Tweaks app directory must retain its Builder-owned runtime.");
            using(var progress=new SetupProgress(root,delegate{return 0;},false))
            {
                if(progress.Font.FontFamily.Name!="Manrope")throw new Exception("Packaged Manrope body font did not load.");
                var title=FindControl(progress,"Finishing your setup");
                var task=FindControl(progress,"Preparing your selected apps");
                var hide=FindControl(progress,"Hide");
                if(title==null||task==null||hide==null||title.Font.FontFamily.Name!="Sora SemiBold"||task.Font.FontFamily.Name!="Sora SemiBold"||hide.Font.FontFamily.Name!="Sora")
                    throw new Exception("Setup headings, status and buttons must use the packaged real Sora weights.");
                progress.StartPosition=System.Windows.Forms.FormStartPosition.Manual;progress.Location=new System.Drawing.Point(-20000,-20000);progress.Opacity=0;progress.ShowInTaskbar=false;
                progress.Show();progress.PerformLayout();System.Windows.Forms.Application.DoEvents();
                CheckDescenders(title);
                var originalFont=title.Font;
                foreach(float scale in new[]{1.25f,1.5f,2f})
                using(var scaled=new System.Drawing.Font(originalFont.FontFamily,originalFont.Size*scale,originalFont.Style))
                {
                    try{title.Font=scaled;progress.PerformLayout();System.Windows.Forms.Application.DoEvents();CheckDescenders(title);}
                    finally{title.Font=originalFont;}
                }
                progress.PerformLayout();System.Windows.Forms.Application.DoEvents();
                if(!System.Windows.Forms.SystemInformation.HighContrast)using(var buttonFrame=new System.Drawing.Bitmap(hide.Width,hide.Height)){
                    hide.DrawToBitmap(buttonFrame,hide.ClientRectangle);
                    if(buttonFrame.GetPixel(0,0).ToArgb()!=hide.Parent.BackColor.ToArgb())throw new Exception("Rounded action corners leaked a transparent or black rectangular background.");
                }
                File.WriteAllText(Path.Combine(root,"descender-checks.txt"),"Unrestricted native glyph comparison passed at 21, 26.25, 31.5 and 42 point Sora heading sizes. No clipped lower strokes; these are font-layout fixtures, not physical DPI monitor tests.");
                using(var frame=new System.Drawing.Bitmap(progress.Width,progress.Height)){
                    progress.DrawToBitmap(frame,new System.Drawing.Rectangle(System.Drawing.Point.Empty,progress.Size));
                    int textPixels=0;for(int y=50;y<frame.Height-50;y++)for(int x=20;x<frame.Width-20;x++){var pixel=frame.GetPixel(x,y);if(pixel.R>170&&pixel.G>170&&pixel.B>170)textPixels++;}
                    if(textPixels<300)throw new Exception("Setup progress did not render readable content.");
                    frame.Save(Path.Combine(root,"setup-progress.png"),System.Drawing.Imaging.ImageFormat.Png);
                }
                progress.Close();
            }
            var status=Path.Combine(root,"progress-fixture.json");File.WriteAllText(status,"{\"step\":\"Office\",\"phase\":\"installing\"}");
            using(var reader=new FileStream(status,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
            {
                string next=status+".tmp";File.WriteAllText(next,"{\"step\":\"Discord\",\"phase\":\"installing\"}");File.Replace(next,status,null);
                if((string)SetupProgress.ReadProgress(status)["step"]!="Discord")throw new Exception("Progress reader did not follow an atomic update.");
            }
            File.WriteAllText(Path.Combine(root,"progress-checks.txt"),"Packaged Sora faces (Regular and SemiBold), off-screen layout/render and atomic progress updates passed. No installer or live progress window started.");
            CheckProgressInteraction(root);
            CheckRestartCompletion(root);
            CheckLiveSurface(root);
            File.WriteAllText(Path.Combine(root,"checks.txt"),"Hidden console, stdout/stderr, exit code, Unicode/quoting, duplicate launch, bounded wallpaper refresh, missing runtime and app-scoped environment passed.");return 0;
        }

        private static System.Windows.Forms.Control FindControl(System.Windows.Forms.Control root,string text)
        {
            if(root.Text==text)return root;
            foreach(System.Windows.Forms.Control control in root.Controls)
            {
                var found=FindControl(control,text);if(found!=null)return found;
            }
            return null;
        }

        private static void CheckDescenders(System.Windows.Forms.Control title)
        {
            // Compare with unrestricted native text rendering, including ink below the baseline.
            using(var reference=new System.Drawing.Bitmap(title.Width,Math.Max(120,title.Height*3)))
            using(var graphics=System.Drawing.Graphics.FromImage(reference))
            {
                graphics.Clear(title.BackColor);
                System.Windows.Forms.TextRenderer.DrawText(graphics,title.Text,title.Font,
                    new System.Drawing.Rectangle(0,0,reference.Width,reference.Height),title.ForeColor,
                    System.Windows.Forms.TextFormatFlags.Top|System.Windows.Forms.TextFormatFlags.Left|
                    System.Windows.Forms.TextFormatFlags.NoPrefix|System.Windows.Forms.TextFormatFlags.NoPadding|System.Windows.Forms.TextFormatFlags.WordBreak);
                int lastInk=-1;
                for(int y=0;y<reference.Height;y++)for(int x=0;x<reference.Width;x++)
                    if(reference.GetPixel(x,y).ToArgb()!=title.BackColor.ToArgb())lastInk=y;
                if(lastInk<0||lastInk+1>=title.Height)
                    throw new Exception("Setup heading clips its descenders: ink ends at "+lastInk+", available height "+title.Height);
            }
        }

        private static void PumpUntil(Func<bool> ready)
        {
            var timer=Stopwatch.StartNew();
            while(!ready())
            {
                if(timer.Elapsed.TotalSeconds>5)throw new TimeoutException("The inert setup-progress interaction did not settle.");
                System.Windows.Forms.Application.DoEvents();System.Threading.Thread.Sleep(10);
            }
            System.Windows.Forms.Application.DoEvents();
        }

        private static void Capture(SetupProgress form,string path)
        {
            var wait=Stopwatch.StartNew();
            while(wait.ElapsedMilliseconds<380){System.Windows.Forms.Application.DoEvents();System.Threading.Thread.Sleep(10);}
            using(var frame=new System.Drawing.Bitmap(form.Width,form.Height)){
                form.DrawToBitmap(frame,form.ClientRectangle);
                frame.Save(path+".png",System.Drawing.Imaging.ImageFormat.Png);
            }
        }

        // Only inert work runs here. Drive the same per-user receipts and JSON
        // as the installer, including delayed status, final checks and retry.
        private static void CheckLiveSurface(string root)
        {
            var folder=Path.Combine(root,"progress-session");
            Directory.CreateDirectory(folder);
            var plan=Path.Combine(folder,"plan.json");
            var path=Path.Combine(folder,"progress.json");
            File.WriteAllText(plan,"{\"steps\":[\"input-defaults\",\"desktop-background\",\"edge-browser\",\"office-install\",\"desktop-shortcuts\"]}");
            foreach(var id in new[]{"input-defaults","desktop-background","edge-browser"})File.WriteAllText(Path.Combine(folder,id+".done"),"ok");
            File.WriteAllText(path,"{\"phase\":\"failed\",\"message\":\"Earlier attempt\"}");
            File.SetLastWriteTimeUtc(path,DateTime.UtcNow.AddHours(-1));
            File.WriteAllText(Path.Combine(folder,"first-login.log"),"Desktop settings applied.\r\nMicrosoft Edge installed.\r\nInstalling Microsoft 365.");
            int attempts=0;
            using(var release=new System.Threading.ManualResetEvent(false))
            using(var progress=new SetupProgress(folder,delegate {
                if(System.Threading.Interlocked.Increment(ref attempts)==1){
                    if(!release.WaitOne(15000))return 1;
                    File.WriteAllText(path,"{\"phase\":\"failed\",\"message\":\"Office: The installation files couldn’t be read. Connect the drive and try again.\"}");
                    return 1;
                }
                return 0;
            },true,plan)){
                try{
                    progress.StartPosition=System.Windows.Forms.FormStartPosition.Manual;
                    progress.Location=new System.Drawing.Point(-20000,-20000);progress.Opacity=0;progress.ShowInTaskbar=false;
                    progress.Show();PumpUntil(delegate{return attempts==1 && FindControl(progress,"60%")!=null;});
                    if(FindControl(progress,"Earlier attempt")!=null)throw new Exception("A retry displayed a previous error.");
                    string time=DateTime.UtcNow.ToString("o");
                    File.WriteAllText(path,"{\"step\":\"Office\",\"phase\":\"installing\",\"message\":\"Installing Microsoft 365 from its verified offline files.\",\"stepStartedUtc\":\""+time+"\"}");
                    PumpUntil(delegate{return FindControl(progress,"Microsoft 365")!=null;});
                    ProgressTrack bar=null;
                    foreach(System.Windows.Forms.Control child in FindControl(progress,"Overall progress").Parent.Controls)
                        if(child is ProgressTrack)bar=(ProgressTrack)child;
                    if(bar==null || bar.Progress!=60 || bar.Animating || bar.AccessibleDescription!="3 of 5 steps complete, 60%")
                        throw new Exception("Determinate progress did not settle or announce the number of completed steps.");
                    Capture(progress,Path.Combine(root,"working"));
                    SetupArt artwork=null;
                    foreach(System.Windows.Forms.Control child in progress.Controls)
                        if(child is SetupArt)artwork=(SetupArt)child;
                    if(artwork==null || artwork.Animating!=(artwork.Visible && SetupProgress.Motion))
                        throw new Exception("Artwork motion did not follow the display and animation settings.");
                    progress.Hide();
                    if(artwork.Animating)throw new Exception("Hidden setup artwork kept animating.");
                    progress.Show();
                    if(artwork.Animating!=(artwork.Visible && SetupProgress.Motion))
                        throw new Exception("Returning to setup failed to resume the artwork.");
                    var original=progress.Size;
                    progress.Size=progress.MinimumSize;
                    progress.PerformLayout();
                    Capture(progress,Path.Combine(root,"working-small"));
                    var task=FindControl(progress,"Microsoft 365");
                    var heading=FindControl(progress,"Finishing your setup");
                    if(heading.Bottom>bar.Parent.Top ||
                        System.Windows.Forms.TextRenderer.MeasureText(task.Text,task.Font).Height>task.Height)
                        throw new Exception("The setup heading or active task is clipped on a smaller screen.");
                    foreach(System.Windows.Forms.Control sibling in task.Parent.Controls){
                        if(!sibling.Text.StartsWith("This step "))continue;
                        var size=System.Windows.Forms.TextRenderer.MeasureText(sibling.Text,sibling.Font);
                        if(sibling.Left<task.Right || sibling.Height<size.Height || sibling.Width<size.Width)
                            throw new Exception("The current step and timer overlap. Timer needs "+size+", given "+sibling.Bounds+" beside "+task.Bounds);
                    }
                    progress.Size=original;
                    var activity=(System.Windows.Forms.Button)FindControl(progress,"View activity");
                    activity.PerformClick();
                    if(FindControl(progress,"Back to setup")==null || !progress.Visible || bar.Visible)throw new Exception("Activity replaced the running work.");
                    Capture(progress,Path.Combine(root,"activity"));
                    SetupActivity view=null;
                    foreach(System.Windows.Forms.Control child in bar.Parent.Controls)
                        if(child is SetupActivity)view=(SetupActivity)child;
                    if(view==null || view.Maximum!=0 || view.Controls[0].Font.Name!="Sora" ||
                        ((System.Windows.Forms.TextBox)view.Controls[0]).ScrollBars!=System.Windows.Forms.ScrollBars.None)
                        throw new Exception("The short activity view has a scrollbar or the wrong font.");
                    var history=new System.Text.StringBuilder();
                    for(int i=1;i<=36;i++)history.AppendLine("Checked installation file "+i+".");
                    history.AppendLine("A long file name wraps onto the next line and stays readable while the installer continues.");
                    history.AppendLine("Verified all files for Microsoft 365.");
                    File.WriteAllText(Path.Combine(folder,"first-login.log"),history.ToString());
                    PumpUntil(delegate{return view.Maximum>0;});
                    if(view.TopLine!=view.Maximum)throw new Exception("Activity did not follow the last wrapped line: "+view.TopLine+" of "+view.Maximum);
                    var editor=(System.Windows.Forms.TextBox)view.Controls[0];
                    if(editor.ForeColor!=progress.ForeColor ||
                        editor.GetPositionFromCharIndex(editor.TextLength-1).Y+editor.Font.Height>editor.Height)
                        throw new Exception("Low contrast or clipped activity text. "+editor.ForeColor+" / "+editor.Height);
                    Capture(progress,Path.Combine(root,"activity-long"));
                    view.ScrollTo(2);
                    File.AppendAllText(Path.Combine(folder,"first-login.log"),"Windows settings applied.");
                    PumpUntil(delegate{return view.Controls[0].Text.Contains("Windows settings applied.");});
                    if(view.TopLine!=2)throw new Exception("Incoming activity moved the reader away from an earlier entry.");
                    view.ScrollTo(0);
                    if(view.TopLine!=0)throw new Exception("Activity could not return to the first entry.");
                    // Send messages only to the invisible fixture, never the desktop.
                    int rail=view.Width-(int)(8*SetupDrawing.Scale);
                    SendMessage(view.Handle,0x201,(IntPtr)1,(IntPtr)((4<<16)|rail));
                    SendMessage(view.Handle,0x200,(IntPtr)1,(IntPtr)((view.Height<<16)|rail));
                    SendMessage(view.Handle,0x202,IntPtr.Zero,(IntPtr)((view.Height<<16)|rail));
                    if(view.TopLine!=view.Maximum)throw new Exception("Scrollbar drag did not reach the end.");
                    SendMessage(editor.Handle,0x20a,(IntPtr)(120<<16),IntPtr.Zero);
                    if(System.Windows.Forms.SystemInformation.MouseWheelScrollLines!=0 && view.TopLine>=view.Maximum)
                        throw new Exception("The mouse wheel did not scroll the activity text.");
                    activity.PerformClick();
                    File.WriteAllText(path,"{");
                    File.WriteAllText(Path.Combine(folder,"office-install.done"),"ok");
                    File.WriteAllText(Path.Combine(folder,"desktop-shortcuts.done"),"ok");
                    PumpUntil(delegate{return bar.Progress==99;});
                    Capture(progress,Path.Combine(root,"finishing"));
                    release.Set();
                    PumpUntil(delegate{return FindControl(progress,"Setup needs attention")!=null;});
                    if(bar.Progress==100 || FindControl(progress,"Earlier attempt")!=null)throw new Exception("Failure exposed completion or stale status.");
                    Capture(progress,Path.Combine(root,"attention"));
                    ((System.Windows.Forms.Button)FindControl(progress,"Retry setup")).PerformClick();
                    PumpUntil(delegate{return FindControl(progress,"Done")!=null;});
                    if(bar.Progress!=100 || attempts!=2 || FindControl(progress,"You’re ready")==null)throw new Exception("Successful retry did not update completion.");
                    Capture(progress,Path.Combine(root,"complete"));
                    ((System.Windows.Forms.Button)FindControl(progress,"Done")).PerformClick();
                }finally{release.Set();}
            }
            File.WriteAllText(Path.Combine(root,"live-surface.txt"),"Step count, 60% to 99% to success only, delayed/corrupt progress, idle suspension, activity and retry passed.");
        }

        private static void CheckRestartCompletion(string root)
        {
            var folder=Path.Combine(root,"restart-completion");Directory.CreateDirectory(folder);
            using(var progress=new SetupProgress(folder,delegate{
                File.WriteAllText(Path.Combine(folder,"progress.json"),"{\"phase\":\"restart-needed\",\"message\":\"A normal Windows restart is required.\"}");
                return 0;
            }))
            {
                progress.StartPosition=System.Windows.Forms.FormStartPosition.Manual;
                progress.Location=new System.Drawing.Point(-20000,-20000);progress.Opacity=0;progress.ShowInTaskbar=false;
                progress.Show();
                PumpUntil(delegate{return FindControl(progress,"Later")!=null;});
                var restart=FindControl(progress,"Restart now") as System.Windows.Forms.Button;
                var later=FindControl(progress,"Later") as System.Windows.Forms.Button;
                if(restart==null||!restart.Visible||!restart.Enabled||later==null)throw new Exception("Completed setup did not expose Restart now and Later.");
                progress.Size=progress.MinimumSize;progress.PerformLayout();System.Windows.Forms.Application.DoEvents();
                Capture(progress,Path.Combine(root,"restart-small"));
                foreach(var action in new[]{restart,later,FindControl(progress,"View activity") as System.Windows.Forms.Button}){
                    if(action==null)throw new Exception("A completion action is missing.");
                    var bounds=progress.RectangleToClient(action.RectangleToScreen(action.ClientRectangle));
                    var measured=System.Windows.Forms.TextRenderer.MeasureText(action.Text,action.Font);
                    if(!progress.ClientRectangle.Contains(bounds)||!action.Parent.ClientRectangle.Contains(action.Bounds) ||
                       measured.Width>action.Width || measured.Height>action.Height)
                        throw new Exception("A completion action is clipped at the minimum window size. "+action.Text);
                }
                if(later.Right>restart.Left || FindControl(progress,"View activity").Right>later.Left ||
                   FindControl(progress,"Restart to finish").Bottom>FindControl(progress,"Overall progress").Parent.Top)
                    throw new Exception("Content overlaps at the minimum window size.");
                // The former completion timer dismissed this window after eight seconds.
                var waiting=System.Diagnostics.Stopwatch.StartNew();
                while(waiting.Elapsed.TotalSeconds<9){System.Windows.Forms.Application.DoEvents();System.Threading.Thread.Sleep(20);}
                if(progress.IsDisposed||!progress.Visible)throw new Exception("Restart completion dismissed itself without user input.");
                later.PerformClick();
                if(!progress.IsDisposed)throw new Exception("Later did not dismiss completed setup.");
            }
            File.WriteAllText(Path.Combine(root,"restart-completion-checks.txt"),"Restart now and Later remained available past the former eight-second timeout and all three actions fit at 460x410; Later closed the window. No restart command was executed.");
        }

        private static void CheckProgressInteraction(string root)
        {
            int attempts=0;
            using(var started=new System.Threading.ManualResetEvent(false))
            using(var release=new System.Threading.ManualResetEvent(false))
            using(var progress=new SetupProgress(root,delegate {
                int attempt=System.Threading.Interlocked.Increment(ref attempts);
                if(attempt==1){started.Set();if(!release.WaitOne(5000))throw new TimeoutException("Fixture release not received");return 1;}
                return 0;
            }))
            {
                try
                {
                    progress.StartPosition=System.Windows.Forms.FormStartPosition.Manual;
                    progress.Location=new System.Drawing.Point(-20000,-20000);progress.Opacity=0;progress.ShowInTaskbar=false;
                    progress.Show();PumpUntil(delegate{return started.WaitOne(0);});
                    var retry=FindControl(progress,"Retry setup") as System.Windows.Forms.Button;
                    var hide=FindControl(progress,"Hide") as System.Windows.Forms.Button;
                    if(retry==null || hide==null || retry.Enabled)throw new Exception("Running setup exposed an enabled retry action.");
                    hide.PerformClick();
                    if(progress.Visible || attempts!=1)throw new Exception("Hide did not retain the running setup.");
                    progress.Close();
                    if(progress.IsDisposed)throw new Exception("Closing progress aborted its running observer.");
                    release.Set();PumpUntil(delegate{return retry.Enabled;});
                    if(!progress.Visible || attempts!=1)throw new Exception("A failed step did not restore retry/progress without another attempt.");
                    retry.PerformClick();retry.PerformClick();
                    PumpUntil(delegate{return attempts==2 && !retry.Enabled;});
                    // Drain the worker's completion callback before disposal.
                    PumpUntil(delegate{return FindControl(progress,"You’re ready")!=null;});
                    if(attempts!=2)throw new Exception("Repeated retry clicks started duplicate work.");
                    progress.Close();
                    if(!progress.IsDisposed)throw new Exception("Completed progress did not close cleanly.");
                }
                finally{release.Set();}
            }
            File.WriteAllText(Path.Combine(root,"progress-interaction-checks.txt"),"Real Framework message loop: responsive hidden work, hide/close retention, failure visibility, successful retry and duplicate-click protection passed with inert work only.");
        }
    }
}
