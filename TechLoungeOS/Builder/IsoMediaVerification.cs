namespace TechLoungeOS;

// Verify the whole exported tree, including WIM bytes that a boot test may never read.
internal static class IsoMediaVerification
{
    public static IReadOnlyList<MediaFile> Snapshot(string media,CancellationToken ct)=>BootableDrive.Scan(media,ct);

    public static async Task Verify(ICommandRunner run, string partial, string manifest, CancellationToken ct)
    {
        Policy.RequireUnlinkedPath(manifest);
        // The GUID-named staged ISO was created by this export. Specify its type
        // explicitly and release only the object returned by our own mount.
        await run.PowerShell($$"""
            # TechLoungeOS complete ISO file verification
            $verificationManifest = {{Policy.Ps(manifest)}}
            $mountedExport = $null
            $verificationFailure = $null
            try {
                $mountedExport = Mount-DiskImage -ImagePath {{Policy.Ps(partial)}} -StorageType ISO -Access ReadOnly -PassThru
                $exportVolumes = @()
                for ($attempt=0; $attempt -lt 20; $attempt++) {
                    $exportVolumes = @($mountedExport | Get-Volume)
                    if ($exportVolumes.Count -eq 1 -and $exportVolumes[0].DriveLetter) { break }
                    Start-Sleep -Milliseconds 500
                }
                if ($exportVolumes.Count -ne 1 -or !$exportVolumes[0].DriveLetter -or $exportVolumes[0].DriveType -ne 'CD-ROM') { throw 'Exported ISO has no unambiguous optical volume.' }
                $verificationRoot = ([string]$exportVolumes[0].DriveLetter) + ':\'
                {{TreeBody}}
            } catch { $verificationFailure = $_ }
            finally {
                if ($mountedExport -and $mountedExport.DevicePath) {
                    $releaseFailure = $null
                    for ($releaseAttempt=0; $releaseAttempt -lt 3; $releaseAttempt++) {
                        try { Dismount-DiskImage -DevicePath $mountedExport.DevicePath | Out-Null; $releaseFailure=$null; break }
                        catch { $releaseFailure=$_; if ($releaseAttempt -lt 2) { Start-Sleep -Milliseconds 500 } }
                    }
                    if ($releaseFailure) {
                        throw ('Private ISO mount needs recovery at ' + {{Policy.Ps(partial)}} + ' (' + $mountedExport.DevicePath + '). Verification: ' + ($verificationFailure | Out-String) + ' Release: ' + ($releaseFailure | Out-String))
                    }
                }
            }
            if ($verificationFailure) { throw $verificationFailure }
            """, ct);
    }

    internal static string DirectoryScript(string root, string manifest) =>
        "$verificationRoot=" + Policy.Ps(root) + ";$verificationManifest=" + Policy.Ps(manifest) + ";\n" + TreeBody;

    private const string TreeBody = """
        $expectedTree = [IO.File]::ReadAllText($verificationManifest,[Text.Encoding]::UTF8) | ConvertFrom-Json
        $expectedFiles = New-Object 'Collections.Generic.Dictionary[string,object]' ([StringComparer]::OrdinalIgnoreCase)
        $expectedBytes = 0L
        foreach ($entry in @($expectedTree)) {
            if (!$entry.RelativePath -or [IO.Path]::IsPathRooted($entry.RelativePath) -or $entry.RelativePath.Contains(':') -or $entry.RelativePath -match '(^|[\\/])\.{1,2}([\\/]|$)' -or $entry.Sha256 -notmatch '\A[0-9A-Fa-f]{64}\z' -or $entry.Length -lt 0) { throw 'Invalid export verification manifest.' }
            $expectedFiles.Add($entry.RelativePath,$entry)
            $expectedBytes += [long]$entry.Length
        }
        if (!$expectedFiles.Count) { throw 'Empty export verification manifest.' }
        $basePath = [IO.Path]::GetFullPath($verificationRoot).TrimEnd('\') + '\'
        $pending = New-Object 'Collections.Generic.Stack[string]'
        $pending.Push($basePath)
        $verifiedFiles = 0
        $verifiedBytes = [long]0
        # Reuse one buffer for all files. Report progress during the large WIM
        # read and reserve completion until all file digests match.
        $buffer = [byte[]]::new(1MB)
        $lastPercent = 0
        $sha = [Security.Cryptography.SHA256]::Create()
        try {
            while ($pending.Count) {
                $folder = $pending.Pop()
                if ([IO.File]::GetAttributes($folder) -band [IO.FileAttributes]::ReparsePoint) { throw 'Linked export directory refused.' }
                foreach ($file in [IO.DirectoryInfo]::new($folder).EnumerateFileSystemInfos()) {
                    if ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Linked export entry refused.' }
                    if ($file -is [IO.DirectoryInfo]) { $pending.Push($file.FullName); continue }
                    $absolute = [IO.Path]::GetFullPath($file.FullName)
                    if (!$absolute.StartsWith($basePath,[StringComparison]::OrdinalIgnoreCase)) { throw 'Export entry leaves its mounted volume.' }
                    $relative = $absolute.Substring($basePath.Length)
                    if (!$expectedFiles.ContainsKey($relative)) { throw ('Unexpected exported file: ' + $relative) }
                    $expected = $expectedFiles[$relative]
                    if ($file.Length -ne $expected.Length) { throw ('Exported file failed its size/checksum verification: ' + $relative) }
                    $hashStream=[IO.FileStream]::new($file.FullName,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read,1,[IO.FileOptions]::SequentialScan)
                    try {
                        $sha.Initialize()
                        while (($count = $hashStream.Read($buffer,0,$buffer.Length)) -gt 0) {
                            [void]$sha.TransformBlock($buffer,0,$count,$null,0)
                            $value = [Math]::Floor(100.0*($verifiedBytes+$hashStream.Position)/$expectedBytes)
                            if ($value -gt $lastPercent -and $value -lt 100) {
                                "$value% complete"
                                $lastPercent = $value
                            }
                        }
                        [void]$sha.TransformFinalBlock($buffer,0,0)
                        $actualHash = [BitConverter]::ToString($sha.Hash).Replace('-','')
                    } finally { $hashStream.Dispose() }
                    if ($actualHash -ne $expected.Sha256) { throw ('Exported file failed its size/checksum verification: ' + $relative) }
                    $verifiedFiles++
                    $verifiedBytes += $file.Length
                    [void]$expectedFiles.Remove($relative)
                }
            }
        } finally { $sha.Dispose() }
        if ($expectedFiles.Count) { throw ('Exported ISO is missing ' + $expectedFiles.Count + ' source files.') }
        "100% complete"
        'Full ISO readback verified ' + $verifiedFiles + ' files / ' + $verifiedBytes + ' bytes.'
        """;
}
