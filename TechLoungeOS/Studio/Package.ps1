#requires -Version 7.2
[CmdletBinding()]
param(
    [string]$Lab = "$env:LOCALAPPDATA\TechLoungeOS\MediaLab",
    [string]$Dotnet = 'dotnet',
    [switch]$Queue,
    [switch]$Installer
)
$ErrorActionPreference = 'Stop'
$artifacts = Join-Path $Lab 'artifacts'
$package = Join-Path $Lab 'package'
$state = "$env:LOCALAPPDATA\TechLoungeOS\BuilderUpdater"
$ticket = Join-Path $state 'pending-desktop.json'
if ($Queue -and $Lab -ne "$env:LOCALAPPDATA\TechLoungeOS\MediaLab") { throw 'Queue only from the registered local package folder.' }
if (Test-Path -LiteralPath $ticket) { throw 'An earlier package is waiting for Builder to close.' }
foreach ($project in 'Studio.csproj','Updates\StudioUpdate.csproj') {
    & $Dotnet build (Join-Path $PSScriptRoot $project) -c Release -r win-x64 --artifacts-path $artifacts -v:q
    if ($LASTEXITCODE) { throw "Failed to build $project" }
}
$registration = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\TechLoungeOS.Builder.Desktop'
$location = $null
if ($Queue -and (Test-Path -LiteralPath $registration)) {
    $location = Get-ItemPropertyValue -LiteralPath $registration -Name InstallLocation
    $worker = Join-Path $state 'desktop\StudioUpdate.dll'
    $expected = Join-Path $artifacts 'bin\StudioUpdate\release_win-x64\StudioUpdate.dll'
    if (!(Test-Path -LiteralPath $worker -PathType Leaf) -or (Get-FileHash -LiteralPath $worker).Hash -ne (Get-FileHash -LiteralPath $expected).Hash) {
        throw 'Update the local background worker before queuing an update for a custom installation folder.'
    }
}
# Only use the signed distribution's private setup dependencies. Never install its old UI.
$envelope = Get-Content -LiteralPath "$Lab\builder-update.json" -Raw -Encoding UTF8 | ConvertFrom-Json
$data = [Convert]::FromBase64String($envelope.Payload)
$key = [Security.Cryptography.ECDsa]::Create()
try {
    $trust = Get-Content -LiteralPath "$PSScriptRoot\..\Builder\UpdateTrust.cs" -Raw -Encoding UTF8
    $spki = [regex]::Match($trust,'PublicKeySpki = "([^"]+)"').Groups[1].Value
    $read = 0
    $key.ImportSubjectPublicKeyInfo([Convert]::FromBase64String($spki),[ref]$read)
    if (!$key.VerifyData($data,[Convert]::FromBase64String($envelope.Signature),[Security.Cryptography.HashAlgorithmName]::SHA256)) {
        throw 'Invalid support manifest signature.'
    }
} finally { $key.Dispose() }
$manifest = [Text.Encoding]::UTF8.GetString($data) | ConvertFrom-Json
if ($manifest.Product -ne 'TechLoungeOS.Builder' -or $manifest.Channel -ne 'stable' -or $manifest.Architecture -ne 'win-x64') {
    throw 'Unexpected support package.'
}
$bin = "$artifacts\bin\Studio\release_win-x64"
$inventory = @{}
function Add-BuilderPackageFile([string]$Root,[string]$Relative,[string]$Expected) {
    if ([IO.Path]::IsPathRooted($Relative) -or $Relative.Contains(':') -or $Relative.Split('\').Contains('..')) { throw 'Invalid package path.' }
    $inputFile = Join-Path $Root $Relative
    $dest = Join-Path $package $Relative
    $hash = (Get-FileHash -LiteralPath $inputFile).Hash
    if ($Expected -and $Expected -ne $hash) { throw "Signature inventory mismatch for $Relative" }
    $null = [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dest))
    if (!(Test-Path -LiteralPath $dest) -or (Get-FileHash -LiteralPath $dest).Hash -ne $hash) {
        Copy-Item -LiteralPath $inputFile -Destination $dest -Force
    }
    $inventory.Add($Relative,$hash)
}
foreach ($file in Get-ChildItem -LiteralPath $bin -Recurse -File) {
    $path = [IO.Path]::GetRelativePath($bin,$file.FullName)
    if ($path -match '^(integration\\|TechLoungeOS\.Builder\.(exe|runtimeconfig\.json|deps\.json)$|Create-Shortcut\.ps1$|Read me\.txt$|Microsoft\.Web\.WebView2\..+\.xml$)' -or $path.EndsWith('.pdb')) { continue }
    Add-BuilderPackageFile $bin $path ''
}
foreach ($entry in $manifest.Files) {
    if ($entry.Path -notmatch '^integration[\\/]') { continue }
    Add-BuilderPackageFile "$Lab\support" $entry.Path.Replace('/','\') $entry.Sha256
}
foreach ($file in 'AccountSetup.exe','FirstLogin.exe','LockScreenBridge.exe','Personalise.exe','DiscordLauncher.exe','TechLoungeOS.Studio.exe','TechLoungeOS.Builder.dll','WindowsUpdateReview.exe','WebView2Loader.dll','integration\WebView2Runtime\msedgewebview2.exe') {
    if (!$inventory.ContainsKey($file)) { throw "Missing $file" }
}
if ($Installer) {
    & "$PSScriptRoot\..\Installer\Package.ps1" -Lab $Lab -Dotnet $Dotnet -Inventory $inventory
}
if ($Queue) {
    $null = [IO.Directory]::CreateDirectory($state)
    $temp = "$ticket.$([guid]::NewGuid().ToString('N'))"
    # Keep old unregistered desktop jobs compatible with the local task.
    $request = if ($location) { @{ InstallLocation=$location; Files=$inventory } } else { $inventory }
    $request | ConvertTo-Json -Depth 3 -Compress | Set-Content -LiteralPath $temp -Encoding utf8NoBOM
    [IO.File]::Move($temp,$ticket)
}
"Prepared $($inventory.Count) desktop files in $package. Queued = $Queue."
