using TechLoungeOS;

// Only catalogue choices and opaque handles come from the document.
internal sealed record Choices(string Source,int Edition,bool Direct,int Mode,string? Drive,string Label,
    string? Folder,string Name,int[] Removed,string[] Apps,int Region,int Keyboard,string? Preset,string? Picture,bool Updates,string? UpdateKey=null)
{
    internal static readonly string?[] Regions=["en-GB","en-US","en-CA","en-AU","en-IE",null];
    internal static readonly string?[] Keyboards=["00000809","00000409","00020409","0000040C","00000407",null];

    internal Component[] Components()
    {
        var list=Policy.RemovableApps.Select(x=>new Component("Appx",x))
            .Concat(Policy.RemovableFeatures.Select(x=>new Component("Feature",x))).ToArray();
        if(Removed==null || Removed.Distinct().Count()!=Removed.Length || Removed.Any(i=>(uint)i>=list.Length))
            throw new IOException("Review the Windows apps and features to leave out.");
        return Removed.Select(i=>list[i]).ToArray();
    }
    internal void Validate()
    {
        if(Mode is <0 or >2 || Direct && Mode!=0 || Edition<1 || string.IsNullOrWhiteSpace(Source))
            throw new IOException("Choose an ISO and output type.");
        if(Mode!=1)BootableDrive.VolumeLabel(Label);
        if(Mode!=0 && (string.IsNullOrWhiteSpace(Name) || Name.Length>80 || Name!=Name.Trim() ||
            Name.IndexOfAny(Path.GetInvalidFileNameChars())>=0 || Name.Length<=4 || !Name.EndsWith(".iso",StringComparison.OrdinalIgnoreCase) ||
            System.Text.RegularExpressions.Regex.IsMatch(Name,@"^(CON|PRN|AUX|NUL|COM\d|LPT\d) *\.",System.Text.RegularExpressions.RegexOptions.IgnoreCase)))
            throw new IOException("Choose a valid ISO filename without a folder or drive letter.");
        if(Updates && (Direct || UpdateKey is not {Length:64} || !UpdateKey.All(char.IsAsciiHexDigit)))
            throw new IOException("Check this ISO for updates again before adding an update.");
        if(Direct)return;
        _=Components();
        if(Apps==null || Apps.Any(string.IsNullOrWhiteSpace) || !Policy.ValidApps(Apps) || !Policy.ValidApps(RecommendedApps.ForBuild(Apps)))
            throw new IOException("Review your optional apps. Remove unsupported packages or duplicate selections.");
        if((uint)Region>=Regions.Length || (uint)Keyboard>=Keyboards.Length || (Picture!=null && Preset!=null))
            throw new IOException("Review your wallpaper, region and keyboard.");
        WallpaperPresets.Validate(Preset);
    }
}

internal sealed record PictureFile(string Id,string Path,string Hash)
{
    internal void Confirm()
    {
        Wallpaper.Validate(Path);
        if(BootableDrive.Hash(Path)!=Hash)throw new IOException("The selected picture changed. Select it again.");
    }
}

internal sealed record MediaPlan(Choices Choice,string Source,IsoStamp Stamp,Edition Edition,
    UsbDisk? Drive,string? Output,IsoStamp? Previous,PictureFile? Picture)
{
    internal static string Support=>Path.Combine(AppContext.BaseDirectory,"integration");
    internal static void CheckPackage()
    {
        Preflight.ValidatePackage();
        if(!Provisioning.HasPrivateRuntime(Support))throw new IOException("The integration folder is incomplete. Repair Builder before creating a customised image.");
        NvidiaSetup.Validate(Support);
    }

    internal void Validate()
    {
        Choice.Validate();
        if(Choice.Edition!=Edition.ImageIndex || !IsoStamp.LocalName(Source) ||
            (Drive!=null)!=(Choice.Mode!=1) || (Output!=null)!=(Choice.Mode!=0) || Choice.Picture!=Picture?.Id)
            throw new IOException("The media selection changed. Review the source and output again.");
        Stamp.Confirm(Source);
        if(Output!=null)
        {
            if(!IsoStamp.LocalName(Output) || Path.GetFileName(Output)!=Choice.Name || !Directory.Exists(Path.GetDirectoryName(Output)))
                throw new IOException("Choose a local ISO destination.");
            if(Path.GetFullPath(Output).Equals(Path.GetFullPath(Source),StringComparison.OrdinalIgnoreCase) ||
                (Previous!=null && Previous==Stamp))
                throw new IOException("The selected output is your source ISO. Choose another filename to keep the original.");
            _=IsoOutput.StagingPath(Output);
            if(Previous==null && (File.Exists(Output)||Directory.Exists(Output)))
                throw new IOException("An item appeared at the destination. Review the ISO filename again.");
            Previous?.Confirm(Output);
        }
        if(!Choice.Direct)Picture?.Confirm();
        if(Drive!=null)CheckDrive(Drive);
    }

    internal void CheckDrive(UsbDisk current)
    {
        BootableDrive.SameDevice(Drive!,current);
        foreach(var file in new[]{Source,Output,Picture?.Path,AppContext.BaseDirectory})
            if(file!=null && current.Volumes.Contains(Path.GetPathRoot(file)![..1],StringComparer.OrdinalIgnoreCase))
                throw new IOException("The USB contains an input, the app or the saved ISO. Choose another drive.");
    }

    internal BuildOptions Options(string work,string staged) =>
        new(Source,Edition.ImageIndex,work,staged,IsoTool.CachePath,Choice.Components(),Choice.Apps,true,true,Support) {
            ExportIso=Output!=null,UsbTargetBytes=Drive?.Size,
            WallpaperFile=Picture?.Path,WallpaperPreset=Choice.Preset,AnimatedWinPe=true,
            UseCurrentTweaksInstaller=true,IncludeNet8=true,UpdateWindows=Choice.Updates,UpdateKey=Choice.Updates?Choice.UpdateKey:null,
            SetupRegion=Choices.Regions[Choice.Region],SetupKeyboard=Choices.Keyboards[Choice.Keyboard]
        };
}
