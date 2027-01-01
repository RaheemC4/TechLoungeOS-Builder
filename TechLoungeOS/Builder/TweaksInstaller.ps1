# This step runs as the signed-in user. Preserve upstream installation/update code;
# never grant antivirus exclusions or launch its manual presets automatically.
# The installer in the image remains available without a network connection.
# Fetch a newer one only when the current feed and published asset agree.
function Save-TweaksZip([string]$url,[string]$file,[long]$bytes) {
  $request=[Net.HttpWebRequest]::CreateHttp($url)
  $request.UserAgent='TechLoungeOS-Builder'
  $request.Timeout=12000
  $request.ReadWriteTimeout=15000
  $response=$request.GetResponse()
  try {
    if($response.ResponseUri.Scheme -ne 'https' -or ($response.ContentLength -ge 0 -and $response.ContentLength -ne $bytes)){throw 'Unexpected Tweaks download.'}
    $inputStream=$response.GetResponseStream()
    $outputStream=[IO.File]::Open($file,'CreateNew','Write','None')
    try {
      $timer=[Diagnostics.Stopwatch]::StartNew()
      $buffer=[byte[]]::new(131072)
      while(($count=$inputStream.Read($buffer,0,$buffer.Length)) -gt 0) {
        if($outputStream.Length+$count -gt $bytes -or $timer.Elapsed.TotalMinutes -gt 5){throw 'Tweaks download exceeded its limits.'}
        $outputStream.Write($buffer,0,$count)
      }
      if($outputStream.Length -ne $bytes){throw 'Incomplete Tweaks download.'}
    } finally {$outputStream.Dispose()}
  } finally {$response.Dispose()}
}
function Get-TweaksUpdate([version]$minimum,[string]$work) {
  $query='?check='+[Math]::Floor([DateTime]::UtcNow.Ticks/[TimeSpan]::TicksPerMinute)
  $options=@{TimeoutSec=6;UseBasicParsing=$true;UserAgent='TechLoungeOS-Builder';ErrorAction='Stop'}
  $release=Invoke-RestMethod -Uri ('https://raw.githubusercontent.com/RaheemC4/tech-tips/main/TechLoungeTweaks/release-v2.json'+$query) @options
  $next=$release.version
  if($release.schema -ne 2 -or $release.distribution -cne 'installer' -or $next -isnot [string] -or $next -cnotmatch '\A[0-9]{4}\.[0-9]{2}\.[0-9]{2}\.[0-9]{6}\z'){throw 'Unsupported Tweaks feed.'}
  if([version]$next -le $minimum){return}
  $hash=$release.files.'TechLoungeTweaks/TechLoungeTweaks.zip'
  $hex='\A[a-fA-F0-9]{64}\z'
  if($hash -isnot [string] -or $hash -notmatch $hex -or $release.app_revision -isnot [string] -or $release.app_revision -notmatch $hex){throw 'Missing Tweaks release hash.'}
  $tag="app-$next-"+$hash.Substring(0,12).ToLowerInvariant()
  $url="https://github.com/RaheemC4/tech-tips/releases/download/$tag/TechLoungeTweaks.zip"
  if($release.release_tag -cne $tag -or $release.download_url -cne $url){throw 'Unexpected Tweaks release location.'}
  $published=Invoke-RestMethod -Uri ('https://api.github.com/repos/RaheemC4/tech-tips/releases/latest'+$query) @options
  $assets=@($published.assets | Where-Object {$_.name -ceq 'TechLoungeTweaks.zip'})
  if($published.tag_name -cne $tag -or $published.draft -isnot [bool] -or $published.draft -or $published.prerelease -isnot [bool] -or $published.prerelease -or $assets.Count -ne 1){throw 'Unconfirmed Tweaks release.'}
  $asset=$assets[0]
  $bytes=[long]$asset.size
  if($asset.browser_download_url -cne $url -or $asset.digest -ne "sha256:$hash" -or $bytes -le 0 -or $bytes -gt 512MB){throw 'Tweaks asset does not match its release.'}
  Add-Type -AssemblyName System.IO.Compression.FileSystem
  $file=Join-Path $work download.zip
  $setup=Join-Path $work TechLoungeTweaks-Setup.exe
  Save-TweaksZip $url $file $bytes
  if((Get-Item -LiteralPath $file).Length -ne $bytes -or (Get-FileHash -LiteralPath $file).Hash -ne $hash){throw 'Tweaks archive verification failed.'}
  $zip=[IO.Compression.ZipFile]::OpenRead($file)
  try {
    $meta=$zip.GetEntry('installer.json')
    $exe=$zip.GetEntry('TechLoungeTweaks-Setup.exe')
    if($zip.Entries.Count -ne 3 -or !$zip.GetEntry('INSTALL.txt') -or !$meta -or !$exe -or $meta.Length -gt 16384 -or $exe.Length -lt 1024 -or $exe.Length -gt 512MB){throw 'Unexpected Tweaks package.'}
    $reader=[IO.StreamReader]::new($meta.Open())
    try {$inner=$reader.ReadToEnd() | ConvertFrom-Json} finally {$reader.Dispose()}
    if($inner.schema -ne 2 -or $inner.version -cne $next -or $inner.app_revision -cne $release.app_revision -or $inner.sha256 -isnot [string] -or $inner.sha256 -notmatch $hex){throw 'Unexpected Tweaks installer manifest.'}
    [IO.Compression.ZipFileExtensions]::ExtractToFile($exe,$setup,$false)
    if((Get-FileHash -LiteralPath $setup).Hash -ne $inner.sha256){throw 'New Tweaks installer verification failed.'}
    return @{Path=$setup;Version=$next;Sha256=$inner.sha256}
  } finally {$zip.Dispose()}
}
Invoke-Step 'tweaks-install' {
  $payload = Join-Path $env:ProgramData 'TechLoungeOS\TweaksInstaller'
  $manifest = Get-Content -LiteralPath (Join-Path $payload installer.json) -Raw | ConvertFrom-Json
  if ($manifest.Version -notmatch '^\d{4}\.\d{2}\.\d{2}\.\d{6}$' -or $manifest.Sha256 -notmatch '^[a-fA-F0-9]{64}$') { throw 'Invalid Tweaks installer manifest.' }
  $setup = Join-Path $payload TechLoungeTweaks-Setup.exe
  if ((Get-FileHash -LiteralPath $setup).Hash -ne $manifest.Sha256) { throw 'Tweaks installer integrity check failed. Review Windows Security if files were removed.' }
  $settings = Get-ItemProperty 'HKCU:\Software\TechLoungeTweaks' -ErrorAction SilentlyContinue
  $root = if ($settings.InstallRoot) { [string]$settings.InstallRoot } else { Join-Path $env:LOCALAPPDATA 'Programs\TechLoungeTweaks' }
  if (![IO.Path]::IsPathRooted($root) -or $root.StartsWith('\\') -or $root.IndexOf(':',2) -ge 0) { throw 'Unsupported existing Tweaks installation location.' }
  $current = Join-Path $root current.txt
  $version = if (Test-Path -LiteralPath $current) { ([IO.File]::ReadAllText($current)).Trim() } else { '' }
  if ($version -and $version -notmatch '^\d{4}\.\d{2}\.\d{2}\.\d{6}$') { throw 'Existing Tweaks version marker needs review; it was left unchanged.' }
  $runtime = Join-Path $env:ProgramData 'TechLoungeOS\WebView2Runtime'
  if (!(Test-Path -LiteralPath (Join-Path $runtime msedgewebview2.exe))) { throw 'The private Microsoft WebView2 runtime is missing.' }
  $policies = @{ BrowserExecutableFolder = $runtime; UserDataFolder = (Join-Path $env:LOCALAPPDATA 'TechLoungeOS\WebView2') }
  if(Test-Path -LiteralPath (Join-Path $env:ProgramData 'TechLoungeOS\AccountSetup.exe')) {
    $accountState=Join-Path $env:ProgramData 'TechLoungeOS\account-setup'
    for($attempt=0;$attempt -lt 30 -and !(Test-Path -LiteralPath (Join-Path $accountState tweaks-runtime-ready));$attempt++) {
      if(Test-Path -LiteralPath (Join-Path $accountState tweaks-runtime-failed)){throw 'The account setup could not prepare the app-specific runtime policy. Review account-setup\tweaks-runtime-failed.'}
      Start-Sleep -Seconds 1
    }
  }
  # Scope policies to this executable only, including launches from the unchanged
  # upstream updater/tray. An existing different policy requires human review.
  foreach ($name in $policies.Keys) {
    foreach ($hive in @('HKLM:','HKCU:')) {
      $key = "$hive\Software\Policies\Microsoft\Edge\WebView2\$name"
      $old = Get-ItemProperty -LiteralPath $key -Name TechLoungeTweaks.exe -ErrorAction SilentlyContinue
      if ($old -and $old.'TechLoungeTweaks.exe' -ne $policies[$name]) { throw 'An existing app-specific WebView2 policy differs. It was left unchanged.' }
    }
  }
  # Browser data remains the app's normal per-user location when no existing
  # user override is present. Setup owns only the shared executable-specific path.
  $runtimeReady=$false
  foreach($hive in @('HKLM:','HKCU:')){
    $present=Get-ItemProperty -LiteralPath ($hive+'\Software\Policies\Microsoft\Edge\WebView2\BrowserExecutableFolder') -Name TechLoungeTweaks.exe -ErrorAction SilentlyContinue
    if($present -and $present.'TechLoungeTweaks.exe' -ieq $runtime){$runtimeReady=$true}
  }
  if(!$runtimeReady){throw 'The app-specific private runtime is not registered. An administrator must retry the fixed machine setup task. No user policy or permissions were changed.'}
  $minimum=[Version]$manifest.Version
  if($version -and [Version]$version -gt $minimum){$minimum=[Version]$version}
  $work=Join-Path ([IO.Path]::GetTempPath()) ('Builder-Tweaks-'+[Guid]::NewGuid().ToString('N'))
  $created=$false
  try {
    try {
      if(Test-Path -LiteralPath $work){throw 'Temporary path is already in use.'}
      [void][IO.Directory]::CreateDirectory($work)
      $created=$true
      $upgrade=Get-TweaksUpdate $minimum $work
      if($upgrade){$manifest=$upgrade;$setup=$upgrade.Path}
    } catch {
      $warning='Could not verify a newer Tweaks release. Keeping the bundled or newer installed version. '+$_.Exception.Message
      Write-Warning $warning
      if($null -ne $script:warnings){$script:warnings.Add($warning)}
    }
    if (!$version -or [Version]$version -lt [Version]$manifest.Version) {
      # Fresh installs have no tray task or unsolicited window. Existing preferences
      # stay intact. /UPDATE suppresses the installer's immediate tray launch.
      if (!$settings -or $null -eq $settings.Startup) {
        New-Item 'HKCU:\Software\TechLoungeTweaks' -Force | Out-Null
        New-ItemProperty 'HKCU:\Software\TechLoungeTweaks' -Name Startup -Value '0' -PropertyType String -Force | Out-Null
      }
      $locked=[IO.File]::Open($setup,'Open','Read','Read')
      try {
        if((Get-FileHash -InputStream $locked).Hash -ne $manifest.Sha256){throw 'Tweaks installer changed before launch.'}
        $process = Start-Process -FilePath $setup -ArgumentList '/S /UPDATE' -WindowStyle Hidden -Wait -PassThru
      } finally {$locked.Dispose()}
      if ($process.ExitCode -ne 0) { throw "Tweaks installer failed (exit $($process.ExitCode))." }
      $settings = Get-ItemProperty 'HKCU:\Software\TechLoungeTweaks' -ErrorAction Stop
      $root = [string]$settings.InstallRoot
      $version = ([IO.File]::ReadAllText((Join-Path $root current.txt))).Trim()
      if ($version -notmatch '^\d{4}\.\d{2}\.\d{2}\.\d{6}$' -or [Version]$version -lt [Version]$manifest.Version) { throw 'Tweaks did not confirm the requested version.' }
    }
  } finally {
    if($created){
      try {
        [IO.File]::Delete((Join-Path $work download.zip))
        [IO.File]::Delete((Join-Path $work TechLoungeTweaks-Setup.exe))
        [IO.Directory]::Delete($work,$false)
      } catch { Write-Warning 'Could not remove the temporary Tweaks download.' }
    }
  }
  $launcher = Join-Path $root TechLounge.exe
  $core = Join-Path $root "versions\$version\TechLoungeTweaks.exe"
  if (!(Test-Path -LiteralPath $launcher) -or !(Test-Path -LiteralPath $core)) { throw 'Tweaks application files are missing. Review Windows Security; no exclusions were added.' }
  $shell = New-Object -ComObject WScript.Shell
  $link = $shell.CreateShortcut((Join-Path ([Environment]::GetFolderPath('Desktop')) 'TechLoungeTweaks.lnk'))
  $link.TargetPath = $launcher
  $link.WorkingDirectory = $root
  $link.IconLocation = $core
  $link.Save()
  $versionRoot = Split-Path $core
  $advanced = @('resources\defender-remover\payload\Remove_Defender\DisableDefenderPolicies.reg',
    '_internal\vendor\mas\HWID_Activation.cmd', 'resources\defender-remover\Defender.Remover.13.exe',
    '_internal\vendor\mas\Change_Windows_Edition.cmd')
  $missing = @($advanced | Where-Object { !(Test-Path -LiteralPath (Join-Path $versionRoot $_)) })
  $health = Join-Path $env:LOCALAPPDATA TechLoungeOS
  [void][IO.Directory]::CreateDirectory($health)
  @{version=$version;corePresent=$true;upstreamInstallerUnmodified=$true;antivirusExceptionsAdded=$false;missingAdvancedTools=$missing} |
    ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $health tweaks-compatibility.json)
  if ($missing.Count) {
    $warning = 'Tweaks opens, but some advanced activation/Defender-removal tools are absent from their known package paths. Review tweaks-compatibility.json and Windows Security. Full functionality is not confirmed.'
    Write-Warning $warning
    if ($null -ne $script:warnings) { $script:warnings.Add($warning) }
  }
  Write-Output "TechLoungeTweaks $version installed with its original updater. Antivirus compatibility remains subject to local protection."
}
