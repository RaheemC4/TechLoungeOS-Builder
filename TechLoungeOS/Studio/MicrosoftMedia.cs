using System.Globalization;
using System.Net.Http;
using System.Xml;
using System.Xml.Linq;
using TechLoungeOS;

// Microsoft's public x64 consumer media catalogue, Download Center 108844.
// The SHA-256 applies to the downloaded ESD. The assembled ISO has its own checks.
internal sealed record MicrosoftMedia(string Code,string Language,Uri Address,long Size,string Sha256)
{
    internal const string Catalog="https://download.microsoft.com/download/94d0e279-394d-40cf-a23a-3f466694fe27/products.xml";
    internal string FileName=>$"Windows 11 26H2 {Code} x64.iso";
    internal static async Task<MicrosoftMedia[]> Load(HttpClient client,CancellationToken ct)
    {
        using var request=new HttpRequestMessage(HttpMethod.Get,Catalog);
        using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);
        response.EnsureSuccessStatusCode();
        if(response.RequestMessage?.RequestUri?.AbsoluteUri!=Catalog || response.Content.Headers.ContentLength>4194304)
            throw new IOException("Microsoft’s Windows catalogue changed location or size.");
        await response.Content.LoadIntoBufferAsync(4194304,ct);
        using var input=await response.Content.ReadAsStreamAsync(ct);
        return Parse(input);
    }
    internal static MicrosoftMedia[] Parse(Stream input)
    {
        using var reader=XmlReader.Create(input,new XmlReaderSettings{
            DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=4194304});
        var root=XDocument.Load(reader).Root;
        var languages=new Dictionary<string,MicrosoftMedia>(StringComparer.OrdinalIgnoreCase);
        foreach(var entry in root?.Element("Files")?.Elements("File")??[]){
            string Field(string name)=>entry.Element(name)?.Value??"";
            if(Field("Edition")!="Professional" || Field("Architecture")!="x64")continue;
            var code=Field("LanguageCode");
            var language=Field("Language");
            var name=Field("FileName");
            var hash=Field("Sha256");
            const string prefix="http://dl.delivery.mp.microsoft.com/filestreamingservice/files/";
            var path=Field("FilePath");
            if(code.Length is <4 or >16 || !code.All(c=>char.IsAsciiLetterOrDigit(c)||c=='-') ||
                language.Length is <1 or >100 || language.Any(char.IsControl) ||
                !name.StartsWith("26300.",StringComparison.Ordinal) ||
                !name.EndsWith("_CLIENTCONSUMER_RET_x64FRE_"+code+".esd",StringComparison.Ordinal) ||
                !name.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '_' or '.') ||
                hash.Length!=64 || !hash.All(char.IsAsciiHexDigit) ||
                !long.TryParse(Field("Size"),NumberStyles.None,CultureInfo.InvariantCulture,out long size) ||
                size is <(1L<<30) or >(16L<<30) || !path.StartsWith(prefix,StringComparison.Ordinal) ||
                path[prefix.Length..].Split('/') is not [var guid,var file] || file!=name || !Guid.TryParseExact(guid,"D",out _))
                throw new IOException("Microsoft’s Windows catalogue contains an unexpected package.");
            // Use the HTTPS Microsoft Update Catalog endpoint for the same delivery ID.
            var address=new Uri("https://catalog.sf.dl.delivery.mp.microsoft.com/filestreamingservice/files/"+guid+"/"+file);
            if(!languages.TryAdd(code,new(code,language,address,size,hash.ToUpperInvariant())))
                throw new IOException("Multiple Windows downloads matched this language.");
        }
        if(languages.Count is <1 or >150)throw new IOException("No supported Windows 11 packages were found.");
        return languages.Values.OrderBy(x=>x.Code switch{"en-gb"=>0,"en-us"=>1,_=>2}).ThenBy(x=>x.Language,StringComparer.Ordinal).ToArray();
    }

    internal async Task Fetch(HttpClient client,string path,Action<long> received,CancellationToken ct)
    {
        Policy.RequireUnlinkedPath(path);
        await using var output=new FileStream(path,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,1,FileOptions.Asynchronous);
        await new MicrosoftPayload(Address,Size,Sha256).Fetch(client,output,received,ct);
    }

    internal async Task CreateIso(HttpClient client,string destination,Action<long,string> update,CancellationToken ct)
    {
        destination=Path.GetFullPath(destination);
        Policy.RequireUnlinkedPath(destination);
        var parent=Path.GetDirectoryName(destination)!;
        if(Path.Exists(destination)||!destination.EndsWith(".iso",StringComparison.OrdinalIgnoreCase)||!Directory.Exists(parent))
            throw new IOException("Choose a new ISO filename in an existing folder.");
        var drive=new DriveInfo(Path.GetPathRoot(destination)!);
        if(drive.DriveType!=DriveType.Fixed||drive.DriveFormat!="NTFS"||drive.AvailableFreeSpace<2*Size+(5L<<30))
            throw new IOException($"Save the Windows ISO on a local NTFS drive with at least {Math.Ceiling((2*Size+(5L<<30))/1e9)} GB free for setup files.");
        var root=Path.Combine(parent,".tlos-media-"+Guid.NewGuid().ToString("N"));
        if(root.IndexOfAny([',','#'])>=0)throw new IOException("Choose a save folder without a comma or # sign for Windows Setup.");
        var workspace=new MediaWorkspace(root,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TechLoungeOS","Builder","Logs"));
        workspace.Create(root);
        try{
            using var wim=WimPacking.OpenVerifiedTool("wimlib-imagex.exe");
            using var library=WimPacking.OpenVerifiedTool("libwim-15.dll");
            var tool=Path.Combine(root,"oscdimg.exe");
            var media=Path.Combine(root,"media");
            var esd=Path.Combine(root,"package.esd");
            var boot=Path.Combine(media,@"sources\boot.wim");
            var install=Path.Combine(media,@"sources\install.esd");
            var run=new ProcessRunner(_=>{});
            update(0,"Getting the Microsoft ISO tool");
            await IsoTool.Fetch(client,tool,ct);
            using var lockedTool=File.OpenRead(tool);
            if(!IsoTool.Approved(tool))throw new IOException("The Microsoft ISO tool failed verification.");
            await Fetch(client,esd,n=>update(n,n==Size?"Checking Microsoft’s download":"Downloading Windows 11"),ct);
            update(Size,"Preparing Windows setup files");
            Directory.CreateDirectory(media);
            await run.Run(wim.Name,["apply",esd,"1",media,"--no-acls"],ct);
            foreach(string file in new[]{@"boot\etfsboot.com",@"efi\microsoft\boot\efisys.bin","setup.exe"}){
                var path=Path.Combine(media,file);
                Policy.RequireUnlinkedPath(path);
                if(!File.Exists(path))throw new IOException("Microsoft’s Windows package is missing a required setup file.");
            }
            if(Path.Exists(boot)||Path.Exists(install)||Path.Exists(Path.ChangeExtension(install,"wim")))
                throw new IOException("Unexpected Windows setup image layout.");
            int threads=Math.Clamp(Environment.ProcessorCount/2,1,12);
            update(Size,"Creating the Windows boot image");
            await run.Run(wim.Name,["export",esd,"2",boot,"--compress=LZX:30","--threads="+threads],ct);
            await run.Run(wim.Name,["export",esd,"3",boot,"--boot","--threads="+threads],ct);
            if(WinPeImage.ReadBootIndex(boot)!=2)throw new IOException("Windows Setup did not create a bootable image.");
            // The first three indexes contain setup files and WinPE. Keep the
            // remaining consumer editions in their original solid compression.
            foreach(var index in new[]{"3","2","1"})await run.Run(wim.Name,["delete",esd,index,"--soft"],ct);
            File.Move(esd,install);
            var editions=ImageMetadata.Parse(await run.PowerShell("$image="+Policy.Ps(install)+"\n"+ImageMetadata.QueryScript,ct));
            if(!editions.Any(e=>e.EditionId=="Professional")||editions.Any(e=>e.Architecture!="9"||Version.Parse(e.Version).Build!=26300))
                throw new IOException("The Windows editions in Microsoft’s package did not match Windows 11 26H2 x64.");
            update(Size,"Saving the Windows ISO");
            await IsoExport.Create(run,media,destination,tool,_=>{},ct,phase=>update(Size,phase));
        }
        finally{workspace.Finish();}
    }
}
