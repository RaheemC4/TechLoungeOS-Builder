using Microsoft.Win32;
using System.Diagnostics;
using System.IO;
using TechLoungeOS;

// The page may only reopen a folder selected in the native dialog, or the default Downloads folder.

internal sealed class OutputFolders(bool testing)
{
    private sealed record Folder(string Id,string Path);
    private readonly Folder initial=new("default",IsoLocation.DefaultFolder());
    private volatile Folder? chosen;
    private sealed record Request(string? Id,CancellationTokenSource Stop);
    private Request? picking;
    public object Default=>initial;
    internal string Resolve(string? id)
    {
        var folder=id==initial.Id?initial:chosen;
        if (folder==null || folder.Id!=id || !Directory.Exists(folder.Path))
            throw new IOException("Choose a valid ISO destination folder.");
        return folder.Path;
    }
    public object Cancel(string? id)
    {
        var request=Volatile.Read(ref picking);
        if(request!=null&&id!=null&&request.Id==id)request.Stop.Cancel();
        return new{cancelled=true};
    }
    public async Task<object> Choose(string? id)
    {
        var request=new Request(id,new CancellationTokenSource());
        if(Interlocked.CompareExchange(ref picking,request,null)!=null)return new{busy=true};
        try
        {
            var path=await LocalIso.Pick(owner=>{
                var dialog=new OpenFolderDialog{Title="Choose the ISO save folder",InitialDirectory=(chosen??initial).Path,Multiselect=false};
                if(request.Stop.IsCancellationRequested)return null;
                return dialog.ShowDialog(owner)==true?dialog.FolderName:null;
            });
            if(path==null||request.Stop.IsCancellationRequested)return new{cancelled=true};
            var value=new Folder(Guid.NewGuid().ToString("N"),path);
            chosen=value;
            return value;
        }
        finally{Volatile.Write(ref picking,null);}
    }
    public object Show(string? id)
    {
        var item=id==initial.Id?initial:chosen;
        if(item==null||item.Id!=id||!Directory.Exists(item.Path))throw new FileNotFoundException();
        if(!testing)
        {
            var command=new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe")){UseShellExecute=false};
            command.ArgumentList.Add(item.Path);
            using var explorer=Process.Start(command);
        }
        return new{opened=!testing};
    }
}
