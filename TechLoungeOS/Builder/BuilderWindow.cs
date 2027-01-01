using System.Diagnostics;
using System.Runtime.InteropServices;

namespace TechLoungeOS;

// Serialize just the interval between launching and obtaining a window handle.
// An async launcher can finish on a different thread, so use a semaphore, not a thread-owned mutex.
public sealed class BuilderWindow : IDisposable
{
    private readonly string marker;
    private readonly Semaphore startup;
    private bool acquired;
    public BuilderWindow(string channel)
    {
        marker="TechLoungeOS.Builder."+channel;
        startup=new Semaphore(1,1,@"Local\"+marker);
    }

    public bool Start()
    {
        acquired=startup.WaitOne(TimeSpan.FromSeconds(15));
        if(!acquired)return false;
        nint window=0;
        while((window=FindWindowEx(0,window,null,null))!=0)
        {
            var pid=(int)GetProp(window,marker);
            if(pid<=0)continue;
            try{using var host=Process.GetProcessById(pid);if(host.HasExited)continue;}
            catch(ArgumentException){continue;}
            if(IsIconic(window))ShowWindowAsync(window,9);
            var popup=GetLastActivePopup(window);
            SetForegroundWindow(IsWindowVisible(popup)?popup:window);
            return false;
        }
        return true;
    }

    public void Attach(nint window)
    {
        if(!SetProp(window,marker,Environment.ProcessId))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        Release();
    }
    private void Release(){if(acquired){startup.Release();acquired=false;}}
    public void Dispose(){Release();startup.Dispose();}

    [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern nint FindWindowEx(nint parent,nint after,string? type,string? title);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern nint GetProp(nint window,string name);
    [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)] private static extern bool SetProp(nint window,string name,nint value);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint window);
    [DllImport("user32.dll")] private static extern bool ShowWindowAsync(nint window,int command);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] private static extern nint GetLastActivePopup(nint window);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint window);
}
