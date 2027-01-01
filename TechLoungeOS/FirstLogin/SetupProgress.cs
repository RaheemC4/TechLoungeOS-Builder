using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace TechLoungeOS.FirstLogin
{
    // A finite first-start surface. Closing it never terminates an installer.
    internal sealed class SetupProgress : Form
    {
        private readonly string state;
        private readonly Func<int> work;
        private readonly Label heading, step, detail, brand, subtitle, elapsed, notice, percent, count, completed, duration;
        private readonly SmoothButton retry, restart, finish, activity, dismiss;
        private readonly RoundedStatusPanel status;
        private readonly SetupArt art;
        private readonly ProgressTrack track;
        private readonly SetupActivity report;
        private readonly System.Windows.Forms.Timer timer;
        private readonly NotifyIcon tray;
        private readonly PrivateFontCollection fonts = new PrivateFontCollection();
        private readonly List<IntPtr> fontMemory = new List<IntPtr>();
        private readonly List<IntPtr> fontHandles = new List<IntPtr>();
        private readonly List<Font> ownedFonts = new List<Font>();
        private readonly Stopwatch elapsedClock = new Stopwatch();
        private readonly string[] plannedSteps;
        private bool running, resourcesReleased, viewingActivity, restartNeeded;
        private int result = 1;
        private DateTime attemptUtc;
        private string issue = "";

        [DllImport("gdi32.dll")] private static extern IntPtr AddFontMemResourceEx(IntPtr data,uint length,IntPtr reserved,ref uint count);
        [DllImport("gdi32.dll")] private static extern bool RemoveFontMemResourceEx(IntPtr handle);
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr window,int attribute,ref int value,int size);
        [DllImport("user32.dll")] private static extern bool SystemParametersInfo(uint action,uint parameter,out bool value,uint flags);
        [DllImport("user32.dll")] private static extern bool ReleaseCapture();
        [DllImport("user32.dll")] internal static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hwnd,uint message,IntPtr wparam,IntPtr lparam);

        internal static bool Motion { get { bool allowed; return !SystemInformation.HighContrast && SystemParametersInfo(0x1042,0,out allowed,0) && allowed; } }
        internal SetupProgress(string state, Func<int> work, bool startOnShown=true, string planPath=null)
        {
            this.state=state;
            this.work=work;
            plannedSteps=ReadPlan(planPath ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),"TechLoungeOS","progress-plan.json"));
            SuspendLayout();
            Text="TechLoungeOS setup";
            StartPosition=FormStartPosition.CenterScreen;
            AutoScaleMode=AutoScaleMode.None;
            DoubleBuffered=true;
            MaximizeBox=false;
            Icon=Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
            LoadFont("TechLoungeOS.SoraRegular.ttf");
            LoadFont("TechLoungeOS.SoraSemibold.ttf");
            LoadFont("TechLoungeOS.Manrope.ttf");
            Font=Face("Manrope",11);
            var small=Face("Manrope",10);
            var actionFont=Face("Sora",10);
            var strong=Face("Sora SemiBold",11);
            brand=new Label {Text="TechLoungeOS Setup",Font=strong,TextAlign=ContentAlignment.MiddleLeft};
            brand.MouseDown+=DragTitle;
            MouseDown+=DragTitle;
            dismiss=new SmoothButton {Text="×",Font=Face("Sora",14),AccessibleName="Hide setup",Quiet=true};
            dismiss.Click+=delegate {Close();};
            heading=new AnimatedLabel {Text="Finishing your setup",Font=Face("Sora SemiBold",21)};
            subtitle=new Label {Text="You can use your desktop while setup runs.",UseMnemonic=false};
            art=new SetupArt();
            status=new RoundedStatusPanel();
            count=new Label {Text="Overall progress",Font=strong,TextAlign=ContentAlignment.MiddleLeft};
            percent=new Label {Text="Starting",Font=Face("Sora SemiBold",17),TextAlign=ContentAlignment.MiddleRight};
            track=new ProgressTrack();
            completed=new Label {Text="Preparing setup",Font=small,TextAlign=ContentAlignment.MiddleLeft};
            elapsed=new Label {Text="Elapsed 00:00",Font=small,TextAlign=ContentAlignment.MiddleRight};
            step=new AnimatedLabel {Text="Preparing your selected apps",Font=strong,SingleLine=true,AutoEllipsis=true,UseMnemonic=false};
            duration=new Label {TextAlign=ContentAlignment.MiddleRight,Font=small};
            detail=new AnimatedLabel {Text="Checking which steps are already complete.",AutoEllipsis=true,UseMnemonic=false};
            status.Controls.AddRange(new Control[]{count,percent,track,completed,elapsed,step,duration,detail});
            notice=new Label {Font=small,Text=WorkingHint,TextAlign=ContentAlignment.MiddleLeft,UseMnemonic=false};
            finish=new SmoothButton {Text="Hide",Primary=true,Font=actionFont};
            finish.Click+=delegate {Close();};
            restart=new SmoothButton {Text="Restart now",Visible=false,Primary=true,Font=actionFont};
            restart.Click+=delegate {
                if(running || result!=0 || !restartNeeded)return;
                try { Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),"shutdown.exe"),"/r /t 0"){UseShellExecute=false,CreateNoWindow=true}); }
                catch(Exception error){detail.Text="Could not request a restart. "+error.Message;}
            };
            retry=new SmoothButton {Text="Retry setup",Enabled=false,Visible=false,Primary=true,Font=actionFont};
            retry.Click+=delegate {StartWork();};
            activity=new SmoothButton {Text="View activity",Font=actionFont};
            activity.Click+=delegate {ToggleActivity();};
            report=new SetupActivity(Face("Sora",11)){Visible=false};
            status.Controls.Add(report);
            Controls.AddRange(new Control[]{brand,dismiss,heading,subtitle,art,status,notice,activity,finish,restart,retry});
            ApplyTheme();
            SizeToDesktop();
            tray=new NotifyIcon {Icon=Icon??SystemIcons.Application,Text=Text,Visible=false};
            tray.MouseClick+=delegate(object sender,MouseEventArgs e){if(e.Button==MouseButtons.Left)RestoreSetup();};
            var menu=new ContextMenuStrip {Font=small};
            menu.Items.Add("Show setup progress",null,delegate {RestoreSetup();});
            tray.ContextMenuStrip=menu;
            timer=new System.Windows.Forms.Timer {Interval=1000};
            timer.Tick+=delegate {RefreshProgress();};
            Shown+=delegate {
                if(!startOnShown)return;
                tray.Visible=ShowInTaskbar;
                StartWork();
            };
            FormClosing+=delegate(object sender,FormClosingEventArgs e){
                if(running && e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();}
            };
            ResumeLayout(true);
        }

        private const string WorkingHint="Keep your PC on. Reopen setup from the system tray.";
        private void RestoreSetup(){Show();WindowState=FormWindowState.Normal;Activate();}
        private void DragTitle(object sender,MouseEventArgs e)
        {
            if(e.Button!=MouseButtons.Left)return;
            ReleaseCapture();
            SendMessage(Handle,0xA1,(IntPtr)2,IntPtr.Zero);
        }
        private int Px(int value){return (int)Math.Round(value*SetupDrawing.Scale);}
        private void SizeToDesktop()
        {
            var area=Screen.FromPoint(Cursor.Position).WorkingArea;
            var frame=SizeFromClientSize(Size.Empty);
            MinimumSize=new Size(Math.Min(Px(460)+frame.Width,area.Width),Math.Min(Px(410)+frame.Height,area.Height));
            Size=new Size(Math.Min(Px(656)+frame.Width,area.Width),Math.Min(Px(474)+frame.Height,area.Height));
        }

        // Reserve the footer first. A short display gives up the illustration before
        // reducing the room for the current step, recovery guidance or actions.
        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if(report==null || report.Parent==null || WindowState==FormWindowState.Minimized)return;
            int w=ClientSize.Width,h=ClientSize.Height;
            bool compact=w<Px(590) || h<Px(450);
            int x=Px(compact?17:26),width=w-2*x,footer=h-Px(compact?56:64);
            int top=Px(compact?12:16),button=Px(36);
            brand.SetBounds(x+Px(41),top,width-Px(85),button);
            dismiss.SetBounds(w-x-button,top,button,button);
            int left=Px(compact?14:20);
            int hero=top+button;
            int intro=footer-Px(compact?48:53)-Px(compact?166:186);
            int fullTitle=TextRenderer.MeasureText(heading.Text,heading.Font,Size.Empty,
                TextFormatFlags.SingleLine|TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix).Width;
            bool showArt=!compact && !SystemInformation.HighContrast && fullTitle+Px(199)<=width;
            int blockWidth=width-(showArt?Px(195):0);
            var titleSize=TextRenderer.MeasureText(heading.Text,heading.Font,new Size(blockWidth,int.MaxValue),
                TextFormatFlags.NoPadding|TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix);
            bool roomForSubtitle=intro-hero>=titleSize.Height+Px(30);
            int y=hero+Math.Max(0,(intro-hero-titleSize.Height-(roomForSubtitle?Px(32):0))/2);
            heading.SetBounds(x,y,blockWidth,titleSize.Height+Px(4));
            subtitle.Visible=roomForSubtitle;
            subtitle.SetBounds(x-Px(2),heading.Bottom+Px(2),blockWidth,Math.Max(0,intro-heading.Bottom-Px(2)));
            art.SetBounds(w-x-Px(196),hero,Px(196),intro-hero);
            art.Visible=showArt;
            status.SetBounds(x,intro,width,footer-Px(compact?48:53)-intro);
            int inner=width-2*left,barY=Px(compact?49:58);
            count.SetBounds(left,Px(compact?8:14),inner-Px(115),Px(34));
            percent.SetBounds(width-left-Px(115),Px(compact?6:11),Px(115),Px(39));
            track.SetBounds(left,barY,inner,Px(10));
            elapsed.SetBounds(width-left-Px(172),track.Bottom+Px(3),Px(172),Px(25));
            completed.SetBounds(left,elapsed.Top,inner-Px(172),elapsed.Height);
            status.Divider=elapsed.Bottom+Px(compact?4:9);
            int taskY=status.Divider+Px(compact?9:13);
            int timerWidth=duration.Text.Length==0?0:Math.Max(Px(130),TextRenderer.MeasureText(
                duration.Text.Length>15?"This step 00:00:00":"This step 00:00",duration.Font).Width+Px(8));
            int rowHeight=Math.Max(Px(24),TextRenderer.MeasureText("Ag",step.Font).Height);
            step.SetBounds(left+Px(29),taskY,inner-Px(29)-timerWidth-Px(5),rowHeight);
            duration.SetBounds(width-left-timerWidth,taskY,timerWidth,rowHeight);
            detail.SetBounds(left+Px(29),step.Bottom+Px(1),inner-Px(29),status.Height-step.Bottom-Px(7));
            status.Symbol=new Rectangle(left,taskY+Px(2),Px(18),Px(18));
            if(viewingActivity){
                count.SetBounds(left,Px(7),inner-Px(163),Px(31));
                elapsed.SetBounds(width-left-Px(160),count.Top,Px(160),count.Height);
                status.Divider=count.Bottom+Px(6);
                int logY=status.Divider+Px(9);
                report.SetBounds(left,logY,width-left-Px(8),status.Height-logY-Px(9));
            }
            notice.SetBounds(x-Px(2),status.Bottom,width,footer-status.Bottom);
            int height=Px(40),primaryWidth=Px(compact?128:140);
            activity.SetBounds(x,footer,Px(compact?138:152),height);
            retry.SetBounds(w-x-primaryWidth,footer,primaryWidth,height);
            restart.Bounds=retry.Bounds;
            bool second=restartNeeded || retry.Enabled;
            int end=second?retry.Left-Px(8):w-x;
            int action=Px(second?86:100);
            finish.SetBounds(end-action,footer,action,height);
        }

        private void ApplyTheme()
        {
            bool contrast=SystemInformation.HighContrast;
            FormBorderStyle=contrast?FormBorderStyle.FixedSingle:FormBorderStyle.None;
            BackColor=contrast?SystemColors.Window:SetupDrawing.Background;
            ForeColor=contrast?SystemColors.WindowText:SetupDrawing.Text;
            foreach(var label in new[]{subtitle,detail,notice,duration,elapsed,completed})
                label.ForeColor=contrast?SystemColors.WindowText:SetupDrawing.Secondary;
            percent.ForeColor=contrast?SystemColors.WindowText:SetupDrawing.Accent;
            report.BackColor=contrast?SystemColors.Window:SetupDrawing.Surface;
            report.ForeColor=ForeColor;
            if(contrast){var previous=Region;Region=null;if(previous!=null)previous.Dispose();}
            else OnSizeChanged(EventArgs.Empty);
            PerformLayout();
            Invalidate(true);
        }
        private Font Face(string name,float size){foreach(var family in fonts.Families)if(family.Name==name){var face=new Font(family,size,FontStyle.Regular);ownedFonts.Add(face);return face;}throw new IOException("The packaged Sora font did not load: "+name);}
        protected override void OnSizeChanged(EventArgs e){base.OnSizeChanged(e);if(!SystemInformation.HighContrast&&Width>0&&Height>0){var old=Region;using(var path=SetupDrawing.Rounded(new RectangleF(0,0,Width,Height),Px(18)))Region=new Region(path);if(old!=null)old.Dispose();}Invalidate();}
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            if(!SystemInformation.HighContrast && Width>1 && Height>1)
                using(var path=SetupDrawing.Rounded(new RectangleF(.5f,.5f,Width-1,Height-1),Px(18)))
                using(var pen=new Pen(SetupDrawing.Border))g.DrawPath(pen,path);
            if(brand!=null && Icon!=null)g.DrawIcon(Icon,new Rectangle(brand.Left-Px(41),brand.Top+Px(2),Px(32),Px(32)));
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            int dark=SystemInformation.HighContrast?0:1;
            try{DwmSetWindowAttribute(Handle,20,ref dark,4);}catch(DllNotFoundException){}
        }
        protected override bool ShowWithoutActivation {get{return true;}}
        protected override void OnSystemColorsChanged(EventArgs e)
        {
            base.OnSystemColorsChanged(e);
            if(report!=null)ApplyTheme();
        }
        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if(timer==null)return;
            UpdateVisibility();
            if(running && Visible)RefreshProgress();
        }
        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if(timer!=null)UpdateVisibility();
        }
        private void UpdateVisibility()
        {
            bool active=Visible && WindowState!=FormWindowState.Minimized;
            timer.Enabled=running && active;
            art.SetActive(active);
        }

        private void StartWork()
        {
            if(running)return;
            running=true;
            attemptUtc=DateTime.UtcNow;
            elapsedClock.Restart();
            issue="";
            restartNeeded=false;
            SetView(SetupProgressState.Working);
            RefreshProgress();
            timer.Enabled=Visible;
            var worker=new Thread(new ThreadStart(delegate {
                int code;
                try {code=work();}
                catch(Exception error) {
                    code=1;
                    try {File.WriteAllText(Path.Combine(state,"bootstrap-status.txt"),error.Message);}
                    catch(IOException){}catch(UnauthorizedAccessException){}
                }
                try {BeginInvoke(new Action(delegate {FinishWork(code);}));}
                catch(InvalidOperationException){}
            }));
            worker.IsBackground=false;
            worker.Name="TechLoungeOS first-start installer observer";
            worker.Start();
        }

        private void FinishWork(int code)
        {
            timer.Stop();
            elapsedClock.Stop();
            running=false;
            result=code;
            var current=CurrentProgress();
            restartNeeded=code==0 && Field(current,"phase")=="restart-needed";
            if(code!=0 && Field(current,"phase")=="failed")issue=Field(current,"message");
            SetView(code==0?SetupProgressState.Complete:SetupProgressState.Attention);
            UpdateCounts();
            if(viewingActivity)RefreshReport();
            if(code!=0){Show();WindowState=FormWindowState.Normal;}
        }

        private void SetView(SetupProgressState mode)
        {
            SuspendLayout();
            art.State=mode;
            status.State=mode;
            track.State=mode;
            bool failed=mode==SetupProgressState.Attention;
            restart.Visible=restartNeeded;
            retry.Enabled=retry.Visible=failed;
            finish.Primary=!(failed||restartNeeded);
            finish.Text=running?"Hide":failed?"Close":restartNeeded?"Later":"Done";
            dismiss.AccessibleName=running?"Hide setup":"Close setup";
            duration.Text="";
            if(running){
                heading.Text="Finishing your setup";
                subtitle.Text="You can use your desktop while setup runs.";
                step.Text="Preparing your selected apps";
                detail.Text="Checking which steps are already complete.";
                notice.Text=WorkingHint;
            }else if(failed){
                heading.Text="Setup needs attention";
                subtitle.Text="Your completed steps are saved.";
                var first=issue.Split('\r','\n')[0];
                int separator=first.IndexOf(": ",StringComparison.Ordinal);
                string name=separator>0 && separator<65?first.Substring(0,separator):"";
                step.Text=name.Length==0?"Setup couldn’t finish":Friendly(name);
                detail.Text=name.Length==0?first:first.Substring(separator+2);
                if(string.IsNullOrWhiteSpace(detail.Text))detail.Text="View activity for details about the unfinished steps.";
                notice.Text="Retry now or sign in again later. Finished steps will be skipped.";
            }else{
                heading.Text=restartNeeded?"Restart to finish":"You’re ready";
                subtitle.Text=restartNeeded?"Windows needs a restart to finish setup.":"Your apps and settings are ready to use.";
                step.Text=restartNeeded?"Save your work first":"Setup complete";
                detail.Text=restartNeeded?"Choose Later to restart in your own time.":"You can close this window.";
                notice.Text=restartNeeded?"Your PC will only restart if you choose Restart now.":"";
            }
            ResumeLayout(true);
        }

        private static string Clock(TimeSpan time)
        {
            return time.ToString(time.TotalHours>=1?@"hh\:mm\:ss":@"mm\:ss");
        }

        private void UpdateCounts()
        {
            elapsed.Text="Elapsed "+Clock(elapsedClock.Elapsed);
            bool success=!running && result==0;
            int total=plannedSteps.Length, done=0;
            if(!success)foreach(var id in plannedSteps)
                if(File.Exists(Path.Combine(state,id+".done")))done++;
            // Receipts describe completed steps, not time or bytes. Optional work
            // and final checks may still be running after the last receipt.
            int value=success?100:total==0?-1:Math.Min(99,100*done/total);
            percent.Text=value<0?(running?"Working":"Paused"):value+"%";
            completed.Text=success?"All steps complete":total==0?(running?"In progress":"Setup incomplete"):
                done==total?(running?"Finishing up":"Checks incomplete"):done+" of "+total+" steps complete";
            track.Progress=value;
            track.AccessibleDescription=completed.Text+(value>=0?", "+percent.Text:"");
            if(!SystemInformation.HighContrast)
                percent.ForeColor=!running && !success?SetupDrawing.Warning:SetupDrawing.Accent;
        }

        private static string Field(Dictionary<string,object> status,string key)
        {
            object value;
            return status!=null && status.TryGetValue(key,out value)?Convert.ToString(value):"";
        }

        private Dictionary<string,object> CurrentProgress()
        {
            try {
                string path=Path.Combine(state,"progress.json");
                if(File.GetLastWriteTimeUtc(path)<attemptUtc)return null;
                return ReadProgress(path);
            }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}catch(InvalidOperationException){}
            return null;
        }

        private void RefreshProgress()
        {
            UpdateCounts();
            var current=CurrentProgress();
            if(current!=null && Field(current,"phase")=="installing"){
                var id=Field(current,"step");
                var message=Field(current,"message");
                DateTime since;
                var age=DateTime.TryParse(Field(current,"stepStartedUtc"),System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.RoundtripKind,out since)?DateTime.UtcNow-since.ToUniversalTime():TimeSpan.Zero;
                string taskTime=age.TotalSeconds>0?"This step "+Clock(age):"";
                if(taskTime.Length!=duration.Text.Length){duration.Text=taskTime;PerformLayout();}
                else duration.Text=taskTime;
                var title=Friendly(id);
                if(step.Text!=title){step.Text=title;art.StartStep();}
                if(message.StartsWith("Installing quietly.",StringComparison.Ordinal))
                    message="Installing in the background. This can take a few minutes.";
                else if(message.StartsWith("Installing Microsoft 365 from",StringComparison.Ordinal))
                    message="Installing from the files on your PC.";
                else if(message=="You can keep using Windows while setup finishes." || message.Length==0)
                    message="Setup will continue automatically.";
                detail.Text=message;
            }
            if(viewingActivity)RefreshReport();
        }

        private void ToggleActivity()
        {
            viewingActivity=!viewingActivity;
            SuspendLayout();
            foreach(Control control in status.Controls)
                control.Visible=viewingActivity?(control==report || control==count || control==elapsed):control!=report;
            status.ShowReport=viewingActivity;
            count.Text=viewingActivity?"Setup activity":"Overall progress";
            status.Invalidate();
            activity.Text=viewingActivity?"Back to setup":"View activity";
            ResumeLayout(true);
            PerformLayout();
            if(viewingActivity){RefreshReport();report.FocusLog();}
            else activity.Focus();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if(viewingActivity && keyData==Keys.Escape){ToggleActivity();return true;}
            return base.ProcessCmdKey(ref msg,keyData);
        }

        private void RefreshReport()
        {
            string text;
            try {text=ReadActivityTail(state);}
            catch(IOException error){text="Activity is temporarily unavailable. "+error.Message;}
            catch(UnauthorizedAccessException error){text=error.Message;}
            if(issue.Length>0)text=issue+Environment.NewLine+Environment.NewLine+text;
            report.UpdateLog(text);
        }

        private void LoadFont(string name)
        {
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if(stream==null)throw new IOException("The setup font was not packaged.");
                var bytes=new byte[checked((int)stream.Length)];int read=0;
                while(read<bytes.Length){int count=stream.Read(bytes,read,bytes.Length-read);if(count==0)throw new EndOfStreamException();read+=count;}
                var memory=Marshal.AllocHGlobal(bytes.Length);fontMemory.Add(memory);Marshal.Copy(bytes,0,memory,bytes.Length);
                fonts.AddMemoryFont(memory,bytes.Length);uint faces=0;var handle=AddFontMemResourceEx(memory,(uint)bytes.Length,IntPtr.Zero,ref faces);
                if(handle==IntPtr.Zero || faces==0)throw new IOException("The setup font could not be loaded.");fontHandles.Add(handle);
            }
        }

        internal static Dictionary<string,object> ReadProgress(string path)
        {
            using(var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
            {
                if(input.Length>65536)throw new IOException("Unexpected setup status size.");
                using(var reader=new StreamReader(input)){var result=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(reader.ReadToEnd());if(result==null)throw new IOException("Empty setup progress.");return result;}
            }
        }

        internal static string Friendly(string id)
        {
            switch(id){
                case "desktop-machine":return "Windows desktop settings";
                case "desktop-defaults":return "Desktop preferences";
                case "desktop-background":return "Desktop background";
                case "desktop-shortcuts":return "Desktop shortcuts";
                case "source-presentation":return "Your original Windows settings";
                case "store-taskbar-unpin":return "Taskbar preferences";
                case "wallpaper-library":return "Wallpaper collection";
                case "input-defaults":return "Keyboard and mouse settings";
                case "boot-optimizer":return "Boot Optimizer";
                case "power-defaults":return "Power settings";
                case "game-mode":return "Windows Game Mode";
                case "suggestions":return "Windows suggestions";
                case "defender-definitions":return "Microsoft Defender updates";
                case "hello-options":return "Windows Hello";
                case "amd-intel-graphics":return "Graphics drivers";
                case "tweaks-install":return "TechLoungeTweaks";
                case "tweaks-shortcut":return "TechLoungeTweaks shortcut";
                case "lock-screen":return "Your lock-screen background";
                case "recommended-user":return "Your Recommended settings";
                case "recommended-machine":return "Recommended Windows settings";
                case "nvidia-setup":return "NVIDIA driver, App and profile";
                case "office-install":case "Office":case "office":return "Microsoft 365";
                case "runtime-pack":case "Runtimes":return "App and gaming runtimes";
                case "store-xbox":case "StoreXbox":return "Microsoft Store and Xbox";
                case "gaming-services":return "Checking Xbox Gaming Services";
                case "edge-browser":case "Edge":return "Microsoft Edge";
                case "windows-recovery":case "Recovery":return "Windows recovery";
                case "legacy-network":case "LegacyNetwork":return "Network compatibility";
                case "TechLounge.DiscordOpenAsar":return "Discord";
                case "Brave.Brave":return "Brave";
                case "Google.Chrome":return "Google Chrome";
                case "Valve.Steam":return "Steam";
                case "Guru3D.Afterburner":return "MSI Afterburner";
                case "Stremio.Stremio":return "Stremio";
                case "Proton.ProtonVPN":return "Proton VPN";
                case "TechLounge.ChatGPT":return "ChatGPT";
                case "TechLounge.HatchZip":return "HatchZip";
                case "REALiX.HWiNFO":case "HWiNFO":return "HWiNFO64";
                case "machine-setup":return "Preparing required installers";
                default:return string.IsNullOrEmpty(id)?"Finishing your setup":id.Replace('-',' ');
            }
        }

        internal static string ReadActivityTail(string folder)
        {
            var parts=new List<string>();
            foreach(var name in new[]{"first-login.log","bootstrap.log","bootstrap-status.txt","status.txt","lock-screen-error.txt"}){
                string path=Path.Combine(folder,name);if(!File.Exists(path))continue;
                using(var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                    bool tail=input.Length>24576;if(tail)input.Seek(-24576,SeekOrigin.End);
                    using(var reader=new StreamReader(input)){
                        if(tail)reader.ReadLine();
                        string line;
                        while((line=reader.ReadLine())!=null)if(!string.IsNullOrWhiteSpace(line))parts.Add(line);
                    }
                }
            }
            return parts.Count==0?"Waiting for the first installer message.":string.Join(Environment.NewLine+Environment.NewLine,parts.ToArray());
        }

        internal static string[] ReadPlan(string path)
        {
            if(!File.Exists(path))return new string[0];
            try{
                var plan=ReadProgress(path);object raw;if(!plan.TryGetValue("steps",out raw))return new string[0];
                var array=raw as System.Collections.IEnumerable;if(array==null)return new string[0];
                var ids=new List<string>();foreach(var item in array){string id=item as string;if(id==null||!System.Text.RegularExpressions.Regex.IsMatch(id,@"\A[A-Za-z0-9][A-Za-z0-9._-]{0,199}\z")||ids.Contains(id)||ids.Count>=500)return new string[0];ids.Add(id);}
                return ids.ToArray();
            }catch(IOException){return new string[0];}catch(UnauthorizedAccessException){return new string[0];}catch(ArgumentException){return new string[0];}catch(InvalidOperationException){return new string[0];}
        }

        internal static int Run(string state,Func<int> work)
        {
            SetProcessDPIAware();
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            using(var window=new SetupProgress(state,work)){Application.Run(window);return window.result;}
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing&&!resourcesReleased){
                resourcesReleased=true;
                if(timer!=null)timer.Dispose();if(tray!=null){tray.Visible=false;if(tray.ContextMenuStrip!=null)tray.ContextMenuStrip.Dispose();tray.Dispose();}
                base.Dispose(true);
                foreach(var face in ownedFonts)face.Dispose();ownedFonts.Clear();
                fonts.Dispose();foreach(var handle in fontHandles)RemoveFontMemResourceEx(handle);fontHandles.Clear();
                foreach(var memory in fontMemory)Marshal.FreeHGlobal(memory);fontMemory.Clear();
            }
            else base.Dispose(disposing);
        }
    }

}
