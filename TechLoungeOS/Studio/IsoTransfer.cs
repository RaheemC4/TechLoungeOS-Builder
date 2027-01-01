using Microsoft.Win32;
using TechLoungeOS;

internal sealed class IsoTransfer(Func<string,Task<string?>>? saveAs=null) : IDisposable
{
    readonly System.Net.Http.HttpClient client=MicrosoftIso.CreateClient();
    CancellationTokenSource? cancel;
    IsoCatalogue? catalogue;
    MicrosoftMedia[] packages=[];
    int request;
    public bool Active=>cancel!=null;
    internal record Status(long Bytes,long Total,string? Phase=null);
    volatile Status progress=new(0,0);
    public Status Progress=>progress;
    public object Cancel(){cancel?.Cancel();return new{cancelled=true};}
    public async Task<object> Languages()
    {
        using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(25));
        int current=++request;
        try{
            // The public media catalogue has stable file IDs and SHA-256 values.
            // Retain the direct ISO service when the catalogue is unavailable.
            MicrosoftMedia[] media;
            using(var lookup=CancellationTokenSource.CreateLinkedTokenSource(limit.Token)){
                lookup.CancelAfter(TimeSpan.FromSeconds(10));
                try{media=await MicrosoftMedia.Load(client,lookup.Token);}
                catch(Exception ex)when(ex is IOException or System.Net.Http.HttpRequestException or System.Xml.XmlException or OperationCanceledException){
                    media=[];
                }
            }
            if(current!=request)throw new IOException("Choose a language from the latest list.");
            if(media.Length!=0){
                packages=media;
                catalogue=null;
                return media.Select(m=>new{id=m.Code,name=m.Language,release="26H2",bytes=m.Size}).ToArray();
            }
            var result=await new MicrosoftIso(client).Catalogue(limit.Token);
            if(current!=request)throw new IOException("Choose a language from the latest list.");
            catalogue=result;
            packages=[];
        }
        catch(OperationCanceledException)when(limit.IsCancellationRequested){
            throw new IOException("Microsoft took too long to return the language list. Check your connection and try again.");
        }
        return catalogue.Languages.Select(lang=>new{id=lang.Id,name=lang.DisplayName}).ToArray();
    }
    static string? PickDestination(System.Windows.Window owner,string filename)
    {
        var folder=IsoLocation.DefaultFolder();
        var dialog=new SaveFileDialog{Title="Save a new Windows ISO",FileName=AvailableName(folder,filename),DefaultExt=".iso",
            Filter="Windows disc image|*.iso",InitialDirectory=folder,OverwritePrompt=false};
        while(dialog.ShowDialog(owner)==true){
            var path=dialog.FileName;
            if(!File.Exists(path)&&!Directory.Exists(path))return path;
            dialog.Title="That name is taken. Save a new copy instead";
            dialog.InitialDirectory=Path.GetDirectoryName(path)!;
            dialog.FileName=AvailableName(dialog.InitialDirectory,Path.GetFileName(path));
        }
        return null;
    }
    internal static string AvailableName(string folder,string filename)
    {
        var name=filename;
        for(int copy=2;Path.Exists(Path.Combine(folder,name));copy++){
            if(copy>1000)throw new IOException("Choose another download folder or filename.");
            name=$"{Path.GetFileNameWithoutExtension(filename)} ({copy}).iso";
        }
        return name;
    }
    public async Task<object> Save(string? id,LocalIso images,MicrosoftIsoLink? link=null)
    {
        Task<string?> Choose(string name)=>saveAs?.Invoke(name)??LocalIso.Pick(owner=>PickDestination(owner,name));
        using var operation=new CancellationTokenSource();
        cancel=operation;progress=new(0,0);
        try{
            if(link==null && packages.SingleOrDefault(x=>x.Code==id) is { } media){
                var destination=await Choose(media.FileName);
                if(destination==null)return new{cancelled=true};
                await Task.Run(()=>media.CreateIso(client,destination,(bytes,phase)=>progress=new(bytes,media.Size,phase),operation.Token));
                progress=new(media.Size,media.Size,"Opening your verified ISO");
                return new{image=await images.Select(false,download:destination),assembled=true};
            }
            var service=new MicrosoftIso(client);
            using var lookup=CancellationTokenSource.CreateLinkedTokenSource(operation.Token);
            lookup.CancelAfter(TimeSpan.FromSeconds(45));
            if(link==null){
                var source=catalogue??throw new IOException("Refresh the Microsoft download list.");
                var language=source.Languages.SingleOrDefault(l=>l.Id==id)??throw new IOException("Choose the Windows language again.");
                link=await service.Resolve(source,language,lookup.Token);
            }
            operation.Token.ThrowIfCancellationRequested();
            var path=await Choose(link.FileName);
            if(path==null)return new{cancelled=true};
            var result=await service.Download(link,path,new Progress<IsoDownloadProgress>(p=>{if(cancel==operation)progress=new(p.Bytes,p.Total);}),operation.Token);
            return new{image=await images.Select(false,download:result.Path),verified=result.PublishedHashMatched};
        }
        catch(OperationCanceledException)when(operation.IsCancellationRequested){return new{cancelled=true};}
        catch(OperationCanceledException){throw new IOException("The Microsoft download timed out. Check your connection and try again.");}
        finally{cancel=null;}
    }
    public void Dispose()=>client.Dispose();
}
