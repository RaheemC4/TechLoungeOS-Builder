#requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Lab,
    [Parameter(Mandatory)][string]$Dotnet,
    [Parameter(Mandatory)][hashtable]$Inventory,
    [string]$Nsis = 'C:\Program Files (x86)\NSIS\makensis.exe'
)
$ErrorActionPreference = 'Stop'
$work = Join-Path $Lab 'SetupLab'
$inputRoot = Join-Path $Lab 'package'
$panel = Join-Path $work 'bin\Installer\release\TechLoungeOS.Setup.exe'
$project = Join-Path $PSScriptRoot 'Installer.csproj'
$destination = Join-Path $Lab 'TechLoungeOS Builder Setup.exe'
$uninstaller = Join-Path $work 'Uninstall.exe'
$archive = Join-Path $work "payload-$([guid]::NewGuid().ToString('N')).zip"
if (!(Test-Path -LiteralPath $Nsis -PathType Leaf)) { throw 'NSIS is required to build Windows removal support.' }

function Build-SetupWindow([string]$Payload) {
    & $Dotnet build $project -c Release --artifacts-path $work -m:1 -nr:false -v:q -p:UseSharedCompilation=false "-p:SetupArchive=$Payload"
    if ($LASTEXITCODE) { throw 'Builder Setup compilation failed.' }
}
Build-SetupWindow ''
if ((Get-Item -LiteralPath $panel).Length -gt 4MB) { throw 'Unexpected data in the removal window.' }
& $Nsis /V2 "/DOut=$work" "/DPanel=$panel" "$PSScriptRoot\Remove.nsi"
if ($LASTEXITCODE) { throw 'Cannot build the uninstaller.' }
$generator = Start-Process -FilePath "$work\MakeRemoval.exe" -WindowStyle Hidden -PassThru -Wait
if ($generator.ExitCode -ne 0 -or !(Test-Path -LiteralPath $uninstaller -PathType Leaf)) { throw 'Missing uninstaller.' }

$index = [Collections.Generic.List[string]]::new()
function Add-SetupFile([string]$Source, [string]$Name, [string]$Digest) {
    $entry = $zip.CreateEntry($Name.Replace('\','/'),[IO.Compression.CompressionLevel]::Fastest)
    $inputStream = [IO.File]::OpenRead($Source)
    try {
        $actual = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($inputStream))
        if ($Digest -and $actual -cne $Digest) { throw "Changed package file $Name." }
        $index.Add("$actual`t$Name")
        $inputStream.Position = 0
        $stream = $entry.Open()
        try { $inputStream.CopyTo($stream) } finally { $stream.Dispose() }
    } finally { $inputStream.Dispose() }
}
$zip = [IO.Compression.ZipFile]::Open($archive, [IO.Compression.ZipArchiveMode]::Create)
try {
    try {
        foreach ($relative in ($Inventory.Keys | Sort-Object)) {
            if ([IO.Path]::IsPathRooted($relative) -or $relative.Contains(':') -or $relative.Split([char[]]'\/').Contains('..')) { throw 'Invalid package path.' }
            Add-SetupFile (Join-Path $inputRoot $relative) $relative $Inventory[$relative]
        }
        Add-SetupFile $uninstaller 'Uninstall.exe' ''
        Add-SetupFile "$PSScriptRoot\..\FirstLogin\Fonts\OFL.txt" 'Notices\Sora.txt' ''
        Add-SetupFile "$PSScriptRoot\..\PeBackground\Fonts\OFL.txt" 'Notices\Manrope.txt' ''
        $writer = [IO.StreamWriter]::new($zip.CreateEntry('Builder.sha256').Open(),[Text.UTF8Encoding]::new($false))
        try { foreach ($row in $index) { $writer.WriteLine($row) } } finally { $writer.Dispose() }
    } finally { $zip.Dispose() }
    Build-SetupWindow $archive
    if ((Get-Item -LiteralPath $panel).Length -lt (Get-Item -LiteralPath $archive).Length) { throw 'Missing embedded package.' }
    [IO.File]::Move($panel, $destination, $true)
    "Created $destination with $($index.Count) verified files."
} finally {
    Remove-Item -LiteralPath $archive -ErrorAction Stop
}
