using Microsoft.Win32.SafeHandles;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using TechLoungeOS;

internal static class MediaWorker
{
    [DllImport("kernel32.dll")] internal static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe,out int pid);
    [DllImport("kernel32.dll")] static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe,out int pid);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int MessageBoxW(nint owner,string text,string title,uint flags);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint window,out int process);
    internal static string Pipe(string key)=>"TechLoungeOS.Media."+key;
    internal static async Task<int> Connect(string key,int parent)
    {
        try{
            using var identity=WindowsIdentity.GetCurrent();
            if(!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))return 1;
            using var ui=Process.GetProcessById(parent);
            if(ui.SessionId!=Process.GetCurrentProcess().SessionId ||
                !string.Equals(ui.MainModule?.FileName,Environment.ProcessPath,StringComparison.OrdinalIgnoreCase))return 2;
            using var pipe=new NamedPipeClientStream(".",Pipe(key),PipeDirection.InOut,PipeOptions.Asynchronous,TokenImpersonationLevel.Identification);
            await pipe.ConnectAsync(15000);
            bool Confirm(string? text)
            {
                if(text==null)return true;
                ui.Refresh();
                var owner=ui.MainWindowHandle;
                if(owner==0 || GetWindowThreadProcessId(owner,out var process)==0 || process!=parent)return false;
                // Native, parented, default Cancel. The web document cannot approve this dialog.
                return MessageBoxW(owner,text,"TechLoungeOS Builder · Confirm media",0x00000131)==1;
            }
            return await Serve(pipe,parent,Confirm);
        }catch(Exception){return 5;}
    }
    internal static async Task<int> Serve(NamedPipeClientStream pipe,int parent,Func<string?,bool> confirm)
    {
        try{
            if(!GetNamedPipeServerProcessId(pipe.SafePipeHandle,out int owner) || owner!=parent)return 3;
            using var read=new StreamReader(pipe,Encoding.UTF8,false,4096,true);
            using var write=new StreamWriter(pipe,new UTF8Encoding(false),4096,true){AutoFlush=true};
            var line=await read.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(12));
            if(line is not {Length:>0 and <=131072})return 4;
            var plan=JsonSerializer.Deserialize<MediaPlan>(line)??throw new InvalidDataException();
            using var cancel=new CancellationTokenSource();
            async Task Listen()
            {
                try{await read.ReadLineAsync(cancel.Token);}
                catch(Exception ex)when(ex is IOException or OperationCanceledException or ObjectDisposedException){}
                if(!cancel.IsCancellationRequested)await cancel.CancelAsync();
            }
            var listener=Listen();
            var timer=Stopwatch.StartNew();
            Report? last=null;
            void Send(Report report)
            {
                if(report.State=="running" && last?.Stage==report.Stage && last.Protected==report.Protected &&
                    (int?)last.Percent==(int?)report.Percent && timer.ElapsedMilliseconds<150)return;
                last=report;timer.Restart();
                try{write.WriteLine(JsonSerializer.Serialize(report));}
                catch(IOException){cancel.Cancel();}
            }
            await new MediaExecution(Send).Execute(plan,confirm,cancel.Token);
            await cancel.CancelAsync();
            await listener;
            return 0;
        }catch(Exception){return 5;}
    }
}

internal sealed class MediaJob(Func<ProcessStartInfo,Process?>? startWorker=null)
{
    readonly List<string> events=[];
    readonly Stopwatch elapsed=new();
    Report report=new("Ready");
    MediaProgress? progress;
    long last;
    StreamWriter? channel;
    bool stopping;
    string? savedId;
    internal bool Active {get;private set;}

    internal object Snapshot()=>new{report,savedId,active=Active,stopping,elapsed=elapsed.ElapsedMilliseconds,
        quiet=elapsed.ElapsedMilliseconds-last,events=events.ToArray(),stages=progress?.Titles};
    void Update(Report next)
    {
        if(next.Stage!=report.Stage){
            events.Insert(0,elapsed.Elapsed.ToString(@"hh\:mm\:ss")+"   "+next.Stage);
            if(events.Count>50)events.RemoveAt(50);
        }
        last=elapsed.ElapsedMilliseconds;
        report=progress?.Track(next)??next;
    }
    internal object Start(MediaPlan plan,LocalIso images)
    {
        if(Active)throw new IOException("A build is already running.");
        progress=new MediaProgress(plan.Choice);
        Active=true;stopping=false;savedId=null;events.Clear();elapsed.Restart();
        Update(new("Waiting for Windows administrator approval"));
        _=Run(plan,images);
        return Snapshot();
    }
    internal object Stop()
    {
        if(Active && !report.Protected && !stopping){
            stopping=true;
            try{channel?.WriteLine("stop");}catch(IOException){}
        }
        return Snapshot();
    }
    async Task Run(MediaPlan plan,LocalIso images)
    {
        try{
            string key=Guid.NewGuid().ToString("N");
            using var pipe=new NamedPipeServerStream(MediaWorker.Pipe(key),PipeDirection.InOut,1,
                PipeTransmissionMode.Byte,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
            var launch=new ProcessStartInfo(Environment.ProcessPath!){
                UseShellExecute=true,Verb="runas",WorkingDirectory=AppContext.BaseDirectory,
                ArgumentList={"--media",key,Environment.ProcessId.ToString()}
            };
            using var worker=await Task.Run(()=>(startWorker??Process.Start)(launch))??throw new IOException("The build helper did not start.");
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var connect=pipe.WaitForConnectionAsync(timeout.Token);
            var exit=worker.WaitForExitAsync();
            if(await Task.WhenAny(connect,exit)==exit && !connect.IsCompletedSuccessfully)
                throw new IOException($"Windows could not open the build helper ({worker.ExitCode}). Open Builder with your administrator account.");
            await connect;
            if(!MediaWorker.GetNamedPipeClientProcessId(pipe.SafePipeHandle,out int pid)||worker.Id!=pid)
                throw new IOException("Windows could not verify the build helper.");
            using var read=new StreamReader(pipe,Encoding.UTF8,false,4096,true);
            using var write=new StreamWriter(pipe,new UTF8Encoding(false),4096,true){AutoFlush=true};
            channel=write;
            await write.WriteLineAsync(JsonSerializer.Serialize(plan));
            if(stopping)write.WriteLine("stop");
            while(await read.ReadLineAsync() is { } line){
                var next=JsonSerializer.Deserialize<Report>(line)??throw new IOException("Invalid build status.");
                // Remember the verified file even if the subsequent USB step fails.
                if(report.Saved==null && next.Saved is { } path && path==plan.Output && next.SavedStamp is { } stamp)
                    savedId=images.RememberOutput(path,stamp);
                Update(next);
                if(next.State!="running")break;
            }
            await exit;
            if(report.State=="running")throw new IOException("The build helper exited without a result. Check the workspace logs and verify the media before using it.");
        }
        catch(System.ComponentModel.Win32Exception ex)when(ex.NativeErrorCode==1223)
        {Update(new("Administrator approval cancelled",State:"cancelled"));}
        catch(Exception ex)
        {Update(report with{Stage="Could not finish the build",State="failed",Detail=ex.Message});}
        finally{elapsed.Stop();channel=null;Active=false;}
    }
}
