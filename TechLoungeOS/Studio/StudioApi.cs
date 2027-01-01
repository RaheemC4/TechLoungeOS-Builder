using System.Diagnostics;
using System.Text.Json;
using Microsoft.Win32;
using TechLoungeOS;

internal sealed class StudioApi : IDisposable
{
    readonly LocalIso images;
    readonly OutputFolders folders;
    readonly PackageSearch apps=new();
    readonly PcUpdates updates;
    readonly SemaphoreSlim readingWallpaper=new(1,1);
    readonly SemaphoreSlim checkingReleases=new(2,2);
    readonly bool testing;
    readonly Dictionary<string,UsbDisk> disks=new();
    readonly IsoTransfer download;
    readonly MediaJob job;
    PictureFile? picture;
    bool scanning,reviewing;
    internal bool Busy=>job.Active || download.Active || reviewing;

    public StudioApi(bool test=false,RecentIsoStore? store=null,MediaJob? media=null,IsoTransfer? transfer=null)
    {
        download=transfer??new();
        testing=test;
        job=media??new MediaJob();
        images=new(test?store:RecentIsoStore.ForUser());
        folders=new(test);
        updates=new(test);
    }

    internal async Task<object> Handle(string route,string method,Func<string,string?> header,string? body)
    {
        var isRead=route is "app-icon" or "save-folder" or "recent" or "local" or "latest" or "progress" or "transfer" ||
            route.StartsWith("iso/",StringComparison.Ordinal);
        if(method!=(isRead?"GET":"POST"))throw new IOException("Invalid request.");
        if(route=="progress")return job.Snapshot();
        if(route=="stop")return job.Stop();
        if(route=="transfer")return download.Progress;
        if(route=="cancel-download")return download.Cancel();
        if(Busy)throw new IOException("Wait for the current operation to finish.");
        var recent=header("X-Recent-ISO");
        switch(route)
        {
            case "recent":
                bool showLocation=header("X-Builder-Location")=="1";
                return await Task.Run(()=>images.Recent(showLocation));
            case "forget":return images.Forget(recent);
            case "reuse":case "reuse-usb":
                if(!Guid.TryParseExact(recent,"N",out _))throw new FileNotFoundException();
                return await images.Select(route=="reuse-usb",recent);
            case "choose":case "copy":return await images.Select(route=="copy");
            case "save-folder":return folders.Default;
            case "choose-folder":return await folders.Choose(header("X-Builder-Picker"));
            case "cancel-folder":return folders.Cancel(header("X-Builder-Picker"));
            case "show-folder":return folders.Show(header("X-Builder-Folder"));
            case "app-icon":return await apps.Icon(header("X-Builder-App"));
            case "search-apps":
                var query=Uri.UnescapeDataString(header("X-Builder-Query")??"").Trim();
                if(query.Length is <2 or >100 || query.Any(char.IsControl) || query.StartsWith('-'))throw new IOException("Invalid query.");
                return await apps.Search(query);
            case "local":case "latest":case "offers":case "upgrade":
                if(route=="upgrade")reviewing=true;
                try{return await updates.Handle(route,header("X-Builder-Update"));}
                finally{if(route=="upgrade")reviewing=false;}
            case "drives":return await Drives();
            case "picture":return await Picture();
            case "languages":return await download.Languages();
            case "download":return await download.Save(header("X-Language"),images);
            case "download-link":
                var address=JsonSerializer.Deserialize<string>(body??"")??"";
                return await download.Save(null,images,MicrosoftIso.DirectLink(address));
            case "website":
                if(!testing)Process.Start(new ProcessStartInfo(MicrosoftIso.DownloadPage){UseShellExecute=true});
                return new{opened=!testing};
            case "build":
                var choices=JsonSerializer.Deserialize<Choices>(body??"")??throw new IOException("Missing build options.");
                var plan=Resolve(choices);
                return job.Start(plan,images);
        }
        if(route.Split('/') is ["iso",var id,var entry,var action] && action is "updates" or "wallpaper" or "available" &&
            id.Length==24 && int.TryParse(entry,out int index)){
            // Only reading the picture mounts media. A slow catalogue request
            // must not block the quick check that a chosen ISO still exists.
            if(action=="available")return await images.Read(id,index,action);
            var queue=action=="wallpaper"?readingWallpaper:checkingReleases;
            if(!await queue.WaitAsync(TimeSpan.FromSeconds(3)))throw new IOException("ISO reader is busy.");
            try{return await Task.Run(()=>images.Read(id,index,action));}
            finally{queue.Release();}
        }
        throw new FileNotFoundException();
    }

    async Task<object> Drives()
    {
        if(scanning)throw new IOException("Already checking drives.");
        scanning=true;
        try{
            using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(45));
            var list=await Task.Run(()=>new BootableDrive(new ProcessRunner(_=>{}),_=>{}).List(limit.Token));
            disks.Clear();
            foreach(var disk in list.Where(d=>d.BusType==7))disks.Add(Guid.NewGuid().ToString("N"),disk);
            return disks.Select(pair=>new{id=pair.Key,label=pair.Value.Label,number=pair.Value.Number,
                issue=BootableDrive.Rejection(pair.Value)}).ToArray();
        }finally{scanning=false;}
    }

    async Task<object> Picture()
    {
        string? path=await LocalIso.Pick(owner=>{
            var picker=new OpenFileDialog{Title="Choose a wallpaper",Filter="Pictures|*.png;*.jpg;*.jpeg;*.bmp",RestoreDirectory=true};
            return picker.ShowDialog(owner)==true?picker.FileName:null;
        });
        if(path==null)return new{cancelled=true};
        var bytes=await Task.Run(()=>{
            Wallpaper.Validate(path);
            using var stream=File.OpenRead(path);
            if(stream.Length>33554432)throw new IOException("Choose an image up to 32 MB.");
            var decoder=System.Windows.Media.Imaging.BitmapDecoder.Create(stream,System.Windows.Media.Imaging.BitmapCreateOptions.DelayCreation,
                System.Windows.Media.Imaging.BitmapCacheOption.None);
            var frame=decoder.Frames[0];
            if((long)frame.PixelHeight*frame.PixelWidth>60000000)throw new IOException("Choose a picture under 60 megapixels.");
            stream.Position=0;
            var data=new byte[(int)stream.Length];stream.ReadExactly(data);return data;
        });
        picture=new(Guid.NewGuid().ToString("N"),path,Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)));
        var mime=Path.GetExtension(path).ToLowerInvariant() switch {".bmp"=>"bmp",".png"=>"png",_=>"jpeg"};
        return new{id=picture.Id,name=Path.GetFileName(path),url="data:image/"+mime+";base64,"+Convert.ToBase64String(bytes)};
    }

    internal MediaPlan Resolve(Choices c)
    {
        c.Validate();
        var (path,stamp,edition)=images.Resolve(c.Source,c.Edition,c.Direct);
        var output=c.Mode==0?null:Path.Combine(folders.Resolve(c.Folder),c.Name);
        UsbDisk? disk=null;
        if(c.Mode!=1 && (scanning || !disks.TryGetValue(c.Drive??"",out disk)))
            throw new IOException("Refresh the drive list and select your USB again.");
        var plan=new MediaPlan(c,path,stamp,edition,disk,output,output==null?null:IsoStamp.Capture(output),c.Picture==null?null:picture);
        plan.Validate();
        return plan;
    }
    public void Dispose(){download.Dispose();}
}
