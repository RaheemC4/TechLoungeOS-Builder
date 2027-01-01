using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Windows;

using TechLoungeOS;

// The local UI can display the recent location. Only picker results and saved IDs select a file.
internal sealed class LocalIso(RecentIsoStore? recent)
{
    private sealed record Selection(string Id,FileInfo Source,Edition[] Editions,IsoStamp? Stamp)
    {
        internal void Confirm()
        {
            Stamp?.Confirm(Source.FullName);
            var current=new FileInfo(Source.FullName);
            if(!current.Exists || current.Length!=Source.Length || current.LastWriteTimeUtc!=Source.LastWriteTimeUtc)
                throw new FileNotFoundException("Choose the image again.");
        }
    }
    private Selection? build,copy;
    private int choosing;
    internal static Task<string?> Pick(Func<Window,string?> choose) =>
        Application.Current.Dispatcher.InvokeAsync(()=>choose(Application.Current.MainWindow)).Task;

    internal (string Path,IsoStamp Stamp,Edition Edition) Resolve(string id,int index,bool direct)
    {
        var selected=direct && copy?.Id==id?copy:build;
        if(selected?.Id!=id || selected?.Stamp==null || selected.Editions.SingleOrDefault(e=>e.ImageIndex==index) is not { } edition)
            throw new IOException("Select your Windows ISO and edition again. A local file is required.");
        selected.Confirm();
        return (selected.Source.FullName,selected.Stamp,edition);
    }
    private static string Friendly(Version v)=>WindowsReleaseCatalog.DisplayName(v).Replace("Windows 11 ","");
    private static string Number(Version v)=>v.Build+"."+v.Revision;
    private static string? Date(DateOnly? d)=>d?.ToString("dd/MM/yyyy",CultureInfo.InvariantCulture);
    private static string Display(string s)=>new(s.Where(c=>!char.IsControl(c) && char.GetUnicodeCategory(c)!=UnicodeCategory.Format).Take(180).ToArray());

    internal object Recent(bool showLocation)
    {
        var entry=recent?.Read();
        if(entry==null)return new{empty=true};
        return new{id=entry.Id,filename=Path.GetFileName(entry.Path),drive=entry.Path[..2],
            folder=showLocation?Path.GetDirectoryName(entry.Path):null,
            bytes=entry.Stamp.Bytes,state=entry.State(),finished=entry.Finished};
    }

    internal object Forget(string? id)=>new{forgotten=id!=null && recent?.Forget(id)==true};

    internal string? RememberOutput(string path,IsoStamp stamp)=>recent?.Store(path,stamp,true);

    internal async Task<object> Select(bool direct,string? reuse=null,string? download=null)
    {
        if(Interlocked.Exchange(ref choosing,1)!=0)return new{error="busy"};
        try{
            var entry=reuse==null?null:recent?.Read();
            if(reuse!=null && (entry==null || entry.Id!=reuse || entry.State()!="ready"))return new{error="stale"};
            string? path;
            try{path=download??entry?.Path??await Pick(owner=>WindowsIsoPicker.Choose(direct,owner));}
            catch(Exception){return new{error="picker"};}
            if(path==null)return new{cancelled=true};
            var source=new FileInfo(path);
            if(!source.Exists || source.Length==0)return new{error="invalid"};
            var stamp=entry?.Stamp??IsoStamp.Capture(path);
            var engines=await new BuildEngine(_=>{}).Import(path);
            var editions=engines.Where(e=>e.Architecture=="9" &&
                Version.TryParse(e.Version,out var v) && v is {Major:10,Minor:0,Build:>=22000,Revision:>=0}).ToArray();
            if(editions.Length is 0 or >256)return new{error="edition"};
            var selected=new Selection(Convert.ToHexString(RandomNumberGenerator.GetBytes(12)),source,editions,stamp);
            selected.Confirm();
            if(reuse==null && stamp!=null)recent?.Remember(path,stamp);
            if(direct)copy=selected;else build=selected;
            return new{
                id=selected.Id,filename=source.Name,bytes=source.Length,
                editions=editions.Select(e=>{
                    var v=Version.Parse(e.Version);
                    return new{index=e.ImageIndex,label=Display(e.ImageName),name=Friendly(v),build=Number(v)};
                }).ToArray()
            };
        }catch(FileNotFoundException){return new{error="stale"};}
        catch(Exception){return new{error="read"};}
        finally{Volatile.Write(ref choosing,0);}
    }

    internal async Task<object> Read(string id,int index,string request)
    {
        var selected=build?.Id==id?build:copy?.Id==id?copy:null;
        var edition=selected?.Editions.FirstOrDefault(e=>e.ImageIndex==index);
        if(selected==null||edition==null)throw new FileNotFoundException();
        selected.Confirm();
        if(request=="available")return new{available=true};
        if(request=="wallpaper"){
            var image=await SourceWallpaper.Read(selected.Source.FullName,index);
            selected.Confirm();
            return image;
        }
        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(24));
        var version=Version.Parse(edition.Version);
        var offer=await ImageUpdateOffer.Check(edition,deadline.Token);
        var report=offer.Report;
        selected.Confirm();
        var compatible=offer.Target;
        return new{
            warning=offer.Warning,key=offer.Key,
            advisory=offer.Key!=null && VerifiedCompactSource.Matches(edition) && compatible.Version.ToString()==VerifiedCompactSource.TargetVersion
                ?"This update adds one offline scanner file and an outbound firewall rule for File Explorer. Defender Antivirus stayed absent in testing.":null,
            newer=offer.Upgrade!=null && report.Upgrade?.Target.Version>compatible.Version?Number(report.Upgrade.Target.Version):null,
            current=new{name=report.LatestCompatible.Name,build=Number(version),date=Date(report.Current?.Published)},
            target=compatible.Version>version?new{name=compatible.Name,build=Number(compatible.Version),date=Date(compatible.Published)}:null,
            ahead=compatible.Version<version,checkedOn=Date(DateOnly.FromDateTime(report.CheckedAt.LocalDateTime))
        };
    }
}
