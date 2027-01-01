namespace TechLoungeOS;

// Re-export the accepted updated image to omit obsolete WIM resources, without servicing its contents.
internal static class WimPacking
{
    internal static bool Needed(BuildOptions options,long projectedBytes)=>
        projectedBytes<0?throw new IOException("Invalid prepared media size."):
            options.UsbTargetBytes is long capacity && projectedBytes>capacity;

    // DISM appends modified resources at commit. For a small overrun, exporting
    // the one accepted index can reclaim dead space without recompressing data.
    internal static bool NearLimit(BuildOptions options,long projectedBytes,long wimBytes)=>
        options.UsbTargetBytes is long capacity && Needed(options,projectedBytes) &&
            projectedBytes-capacity<=Math.Min(wimBytes/100,128L<<20);
    private static readonly Dictionary<string,string> Payloads=new(StringComparer.Ordinal)
    {
        ["wimlib-imagex.exe"]="34C0C4165591AD1F592837ED99D08273C58D6ED3FE0ED6360CF34E7B0739B353",
        ["libwim-15.dll"]="BA853EE1E3FC5F5798581F02E8E066BA07A0A2375F0BF444FE981431FD508495",
        ["source.tar.gz"]="84221A3ABD5B91228F15F8E6065C335A336237B5738197B75BF419EEA561A194",
        ["COPYING.txt"]="ED5CC16630B6AA5EDAF9CFD440DBF5EDA8E2257471752EAD93634AC8EB102583",
        ["COPYING.GPLv3.txt"]="230184F60BAE2FEAF244F10A8BAC053C8FF33A183BCC365B4D8B876D2B7F4809",
        ["COPYING.LGPL.txt"]="B14C366C41CC9F62DC20EC1A0885F278CF9681076D98027012A910FCA5E89639",
        ["COPYING.libdivsufsort-lite.txt"]="6783C2BE541A8871BCCFD0E9A26253DEF3A32922FB1DA5344B6BBD43CBAB851F",
        ["README.txt"]="43854A34DB76EF7EB373E290179ADCC3BB11377B5EBB481E166FACDD2C9CDF78",
        ["README.WINDOWS.txt"]="912314E6258926AB9EBAE5CAE5D30AF515959DFEB6BF6D8C538A1D3748FABE32"
    };
    private static byte[] Read(string name,string expected)
    {
        using var input=typeof(WimPacking).Assembly.GetManifestResourceStream("TechLoungeOS.WimPacking."+name)
            ?? throw new IOException("The verified Windows image compressor was not packaged: "+name);
        if(input.Length is <1 or > (4<<20))throw new IOException("Invalid image-compressor payload size.");
        using var memory=new MemoryStream();input.CopyTo(memory);var bytes=memory.ToArray();
        if(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes))!=expected)throw new IOException("Image-compressor payload checksum differs: "+name);
        return bytes;
    }
    internal static FileStream OpenVerifiedTool(string name)
    {
        var path=Path.Combine(AppContext.BaseDirectory,"ThirdParty","Wimlib",name);
        Policy.RequireUnlinkedPath(path);
        var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        try
        {
            if(file.Length>4<<20 || Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(file))!=Payloads[name])
                throw new IOException("Image reader checksum mismatch.");
            return file;
        }
        catch{file.Dispose();throw;}
    }
    internal static void ValidatePackage(){foreach(var file in Payloads)Read(file.Key,file.Value);}

    // Solid LZMS images must be converted to a writable WIM. Do not use this
    // route for ordinary WIMs, where DISM can reuse existing LZX resources.
    internal static bool SolidSource(string source)
    {
        Span<byte> header=stackalloc byte[20];
        using var file=File.OpenRead(source);
        file.ReadExactly(header);
        return header[..8].SequenceEqual("MSWIM\0\0\0"u8) &&
            (System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(header[16..])&0x80000)!=0;
    }

    // The initial compression also determines the format DISM has to commit.
    // Keep size-sensitive USB, ordinary exports and constrained volumes on LZX.
    internal static bool FastSave(BuildOptions options,long freeWorkspace,long freeOutput)=>
        options is { ExportIso:true, UsbTargetBytes:null, UpdateWindows:true } &&
        freeWorkspace>=(32L<<30) && freeOutput>=(32L<<30);

    internal static async Task ExportEdition(ICommandRunner run,string source,string output,Edition edition,CancellationToken ct,bool fastSave=false)
    {
        Policy.RequireUnlinkedPath(source);
        Policy.RequireUnlinkedPath(output);
        if(File.Exists(output)||Directory.Exists(output))throw new IOException("The selected edition needs a fresh destination.");
        using var executable=OpenVerifiedTool("wimlib-imagex.exe");
        using var library=OpenVerifiedTool("libwim-15.dll");
        // A slightly denser initial WIM can avoid a second whole-image export
        // when the serviced edition is close to the 16 GB capacity limit.
        var parallel=BuildResources.OverlapPreparation(Environment.ProcessorCount,BuildResources.AvailableMemory());
        int threads=Math.Clamp(Environment.ProcessorCount/2,1,parallel?16:8);
        var compression=fastSave?"XPRESS":parallel?"LZX:60":"LZX:30";
        await run.Run(executable.Name,["export",source,edition.ImageIndex.ToString(System.Globalization.CultureInfo.InvariantCulture),
            output,"--compress="+compression,"--threads="+threads,"--check"],ct);
        await CheckEdition(run,output,edition,ct);
    }
    private static async Task CheckEdition(ICommandRunner run,string output,Edition edition,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var xml=await run.PowerShell("$image="+Policy.Ps(output)+"\n"+ImageMetadata.QueryScript,ct);
        var result=ImageMetadata.Parse(xml.Trim());
        if(result.Length!=1 || result[0]!=(edition with{ImageIndex=1}))
            throw new IOException("The exported Windows edition does not match the selected source. No changes were applied.");
    }
    internal static async Task<string?> Repack(ICommandRunner run,string source,string workspace,Edition edition,
        Func<string,bool> fits,Action<string> log,CancellationToken ct,Action<string>? phase=null)
    {
        ct.ThrowIfCancellationRequested();
        var output=Path.Combine(workspace,"packed-install.wim");
        Policy.RequireUnlinkedPath(source);
        Policy.RequireUnlinkedPath(output);
        if(Path.Exists(output))throw new IOException("Repacking needs an unused destination. Existing files have been retained.");
        var before=new FileInfo(source).Length;
        if(new DriveInfo(Path.GetPathRoot(output)!).AvailableFreeSpace<checked(before+(1L<<30)))return null;
        using var executable=OpenVerifiedTool("wimlib-imagex.exe");
        using var library=OpenVerifiedTool("libwim-15.dll");
        await run.Run(executable.Name,["export",source,"1",output,"--check","--threads=2"],ct);
        await CheckEdition(run,output,edition,ct);
        var after=new FileInfo(output).Length;
        log($"Repacked Windows image from {before} to {after} bytes. Rechecking the full USB space requirement.");
        if(!fits(output)){
            // Never discard the accepted source. The original compression path
            // can still make a smaller ESD from it.
            Policy.RequireUnlinkedPath(output);
            File.Delete(output);
            return null;
        }
        phase?.Invoke("Verifying the repacked Windows image");
        await run.Run(executable.Name,["verify",output],ct);
        ct.ThrowIfCancellationRequested();
        File.WriteAllText(Path.Combine(workspace,"image-packing.json"),System.Text.Json.JsonSerializer.Serialize(
            new{source,packed=output,before,after,version=edition.Version,componentsRemoved=false,compression="reused WIM resources",tool="wimlib1.14.5"}));
        return output;
    }
    internal static async Task<string> Compact(ICommandRunner run,string source,string workspace,Version expected,Action<string> log,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var resources=BuildResources.CompressionPlan();
        log($"Image compression: {resources.Threads} CPU threads, {resources.AvailableBytes/(double)(1L<<30):F1} GiB available RAM. The memory budget leaves headroom for Windows and other apps.");
        source=Path.GetFullPath(source);workspace=Path.GetFullPath(workspace);
        Policy.RequireUnlinkedPath(source);Policy.RequireUnlinkedPath(workspace);
        var packed=Path.Combine(workspace,"packed-install.esd");var tools=Path.Combine(workspace,"wim-packing-tools");
        if(source.Equals(packed,StringComparison.OrdinalIgnoreCase)||File.Exists(packed)||Directory.Exists(packed))
            throw new IOException("A fresh packed-image destination is required; existing files were retained.");
        var before=new FileInfo(source).Length;
        if(new DriveInfo(Path.GetPathRoot(workspace)!).AvailableFreeSpace<checked(before+(1L<<30)))
            throw new IOException("Not enough temporary space to compress the updated image safely. The accepted image was retained.");
        Policy.RequireUnlinkedPath(tools);
        if(File.Exists(tools)||Directory.Exists(tools))throw new IOException("A fresh compressor folder is required; existing files were retained.");
        var payloads=Payloads.ToDictionary(f=>f.Key,f=>Read(f.Key,f.Value),StringComparer.Ordinal);
        Directory.CreateDirectory(tools);foreach(var file in payloads)File.WriteAllBytes(Path.Combine(tools,file.Key),file.Value);
        // Keep the executable and its only non-system DLL immutable while the child runs.
        using(var executable=new FileStream(Path.Combine(tools,"wimlib-imagex.exe"),FileMode.Open,FileAccess.Read,FileShare.Read))
        using(var library=new FileStream(Path.Combine(tools,"libwim-15.dll"),FileMode.Open,FileAccess.Read,FileShare.Read))
            await run.Run(Path.Combine(tools,"wimlib-imagex.exe"),["export",source,"1",packed,"--solid","--threads="+resources.Threads,"--check"],ct);
        ct.ThrowIfCancellationRequested();
        var metadata=(await run.PowerShell("[string](Get-WindowsImage -ImagePath "+Policy.Ps(packed)+" -Index 1).Version")).Trim();
        if(!File.Exists(packed)||new FileInfo(packed).Length==0||!Version.TryParse(metadata,out var actual)||actual!=expected)
            throw new IOException("Packed image readback differs from the accepted Windows version. No ISO was exported; the accepted image was retained.");
        File.WriteAllText(Path.Combine(workspace,"image-packing.json"),System.Text.Json.JsonSerializer.Serialize(new{source,packed,before,after=new FileInfo(packed).Length,version=actual.ToString(),componentsRemoved=false,compression="solid LZMS, default64MiB chunks",threads=resources.Threads,availableMemoryBytes=resources.AvailableBytes,tool="wimlib1.14.5"}));
        log("Compressed the updated installation image without changing its components.");return packed;
    }
}
