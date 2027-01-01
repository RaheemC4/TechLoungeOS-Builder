namespace TechLoungeOS;

public static class SourceWallpaper
{
    // Only extract bounded byte streams from known locations. No image-supplied paths, attributes or scripts.
    internal static string Query(string executable,int index,string folder)
    {
        if(index<1)throw new ArgumentOutOfRangeException(nameof(index));
        return $$"""
            function Read-ImageItem([string]$item,[int]$limit) {
                $start=[Diagnostics.ProcessStartInfo]::new()
                $start.FileName={{Policy.Ps(executable)}}
                $start.UseShellExecute=$false
                $start.CreateNoWindow=$true
                $start.RedirectStandardOutput=$true
                $start.Arguments='extract "'+$image+'" {{index}} "'+$item+'" --no-globs --to-stdout'
                $p=[Diagnostics.Process]::Start($start)
                $bytes=[IO.MemoryStream]::new()
                try {
                    $buffer=New-Object byte[] 65536
                    while (($n=$p.StandardOutput.BaseStream.Read($buffer,0,$buffer.Length)) -gt 0) {
                        if ($bytes.Length+$n -gt $limit) { throw 'The source wallpaper exceeds the preview limit.' }
                        $bytes.Write($buffer,0,$n)
                    }
                    $p.WaitForExit()
                    if ($p.ExitCode -eq 49) { return }
                    if ($p.ExitCode -ne 0) { throw 'Could not read the selected Windows image.' }
                    return ,$bytes.ToArray()
                } finally {
                    if (!$p.HasExited) { $p.Kill();$p.WaitForExit() }
                    $bytes.Dispose();$p.Dispose()
                }
            }
            $picture='\Windows\Web\Wallpaper\Windows\img0.jpg'
            $theme=Read-ImageItem '\Windows\Resources\Themes\GHOSTV5_AI.01.theme' 262144
            if ($null -ne $theme) {
                $reader=[IO.StreamReader]::new([IO.MemoryStream]::new($theme),[Text.Encoding]::UTF8,$true)
                try { $text=$reader.ReadToEnd() } finally { $reader.Dispose() }
                if ($text -notmatch '(?im)^Wallpaper=%SystemRoot%\\Resources\\Themes\\GHOSTV5\\GHOST-PDX02\.jpg\s*$') { throw 'Unrecognised source theme.' }
                $picture='\Windows\Resources\Themes\GHOSTV5\GHOST-PDX02.jpg'
            }
            $jpg=Read-ImageItem $picture 33554432
            if (!$jpg -or $jpg.Length -lt 24) { throw 'Original desktop image unavailable.' }
            $out=[IO.File]::Open({{Policy.Ps(Path.Combine(folder,"preview.jpg"))}},[IO.FileMode]::CreateNew)
            try { $out.Write($jpg,0,$jpg.Length) } finally { $out.Dispose() }
            """;
    }

    public static async Task<byte[]> Read(string iso,int index)
    {
        using var tool=WimPacking.OpenVerifiedTool("wimlib-imagex.exe");
        using var library=WimPacking.OpenVerifiedTool("libwim-15.dll");
        var temp=Directory.CreateTempSubdirectory("TLOS-Wallpaper-");
        var path=Path.Combine(temp.FullName,"preview.jpg");
        try
        {
            var engine=new BuildEngine(_=>{});
            await engine.InspectImage(iso,Query(tool.Name,index,temp.FullName));
            Wallpaper.Validate(path);
            return await File.ReadAllBytesAsync(path);
        }
        finally{File.Delete(path);temp.Delete();}
    }
}
