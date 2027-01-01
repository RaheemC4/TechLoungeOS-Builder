param([switch]$Library)
$ErrorActionPreference='Stop'
if(!$Library){$env:PSModulePath=(Join-Path $PSHOME 'Modules')+';'+$env:PSModulePath}

function Test-DesktopSetupRelative([string]$Path) {
 if(!$Path -or $Path.Length -gt 220 -or $Path -match '[\p{Cc}:/\*?"<>|]'){return $false}
 foreach($part in $Path.Split('\')){
  if(!$part -or $part -in @('.','..') -or $part.EndsWith('.') -or $part.EndsWith(' ') -or $part.Split('.')[0].ToUpperInvariant() -cmatch '\A(CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|COM[0-9\u00b9\u00b2\u00b3]|LPT[0-9\u00b9\u00b2\u00b3])\z'){return $false}
 }
 return $true
}

function Get-DesktopSetupPath([string]$Root,[string]$Relative) {
 if(!(Test-DesktopSetupRelative $Relative)){throw 'Unsafe desktop setup path'}
 $base=[IO.Path]::GetFullPath($Root).TrimEnd('\')+'\'
 $path=[IO.Path]::GetFullPath((Join-Path $base $Relative))
 if(!$path.StartsWith($base,[StringComparison]::OrdinalIgnoreCase)){throw 'Desktop setup path escaped its root'}
 return $path
}

function Assert-DesktopSetupUnlinked([string]$Path) {
 $part=[IO.Path]::GetFullPath($Path)
 while($part){
  if((Test-Path -LiteralPath $part) -and ((Get-Item -LiteralPath $part -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Linked desktop setup paths are not supported'}
  $part=Split-Path -Parent $part
 }
}

function Invoke-DesktopFileRead([scriptblock]$Operation) {
 # Windows may still have a newly staged file open. Retry only sharing or
 # byte-range lock conflicts. Never retry an installer or a failed checksum.
 for($delay=250;;$delay*=2){
  try { return (& $Operation) }
  catch {
   $reason=$_.Exception.GetBaseException()
   if($delay -gt 2000 -or $reason -isnot [IO.IOException] -or ($reason.HResult -band 65535) -notin @(32,33)){throw}
   Start-Sleep -Milliseconds $delay
  }
 }
}

function Copy-DesktopSetupInput($Item,[string]$SourceRoot,[string]$CacheRoot) {
 Invoke-DesktopFileRead {Copy-VerifiedDesktopFile $Item $SourceRoot $CacheRoot}
}

function Copy-VerifiedDesktopFile($Item,[string]$SourceRoot,[string]$CacheRoot) {
 if([long]$Item.Bytes -lt 0 -or [long]$Item.Bytes -gt 4294967296 -or [string]$Item.Sha256 -notmatch '\A[a-fA-F0-9]{64}\z'){throw 'Unsafe desktop setup file metadata'}
 $source=Get-DesktopSetupPath $SourceRoot ([string]$Item.Path)
 $target=Get-DesktopSetupPath $CacheRoot ([string]$Item.Destination)
 Assert-DesktopSetupUnlinked $source
 Assert-DesktopSetupUnlinked $target
 # CacheRoot is created beneath the already protected SYSTEM task directory.
 New-Item -ItemType Directory -Path (Split-Path -Parent $target) -Force|Out-Null
 $temporary=$target+'.'+[Guid]::NewGuid().ToString('N')+'.partial'
 Assert-DesktopSetupUnlinked $temporary
 try {
 $input=[IO.FileStream]::new($source,'Open','Read','Read',1MB,'SequentialScan')
 try {
  if($input.Length -ne [long]$Item.Bytes){throw 'Desktop setup input length changed'}
  # The same handle denies writers/deletion until copying has finished.
  $output=[IO.FileStream]::new($temporary,'CreateNew','ReadWrite','None',1MB,'SequentialScan')
  try {
   # Hash while copying to the protected cache rather than reading the source twice.
   # Publish the executable cache name only after both checks have succeeded.
   $sha=[Security.Cryptography.SHA256]::Create()
   try {
    $hashing=[Security.Cryptography.CryptoStream]::new($output,$sha,[Security.Cryptography.CryptoStreamMode]::Write,$true)
    try{$input.CopyTo($hashing,1MB);$hashing.FlushFinalBlock();$actual=([BitConverter]::ToString($sha.Hash)).Replace('-','')}finally{$hashing.Dispose()}
    if($actual -ine [string]$Item.Sha256){throw 'Desktop setup input checksum changed'}
   }finally{$sha.Dispose()}
   $output.Flush($true);$output.Position=0
   $verify=[Security.Cryptography.SHA256]::Create()
   try{$copied=([BitConverter]::ToString($verify.ComputeHash($output))).Replace('-','')}finally{$verify.Dispose()}
   if($copied -ine [string]$Item.Sha256){throw 'Desktop setup cache readback checksum changed'}
  }finally{$output.Dispose()}
 }finally{$input.Dispose()}
 if([IO.File]::Exists($target)){[IO.File]::Replace($temporary,$target,[NullString]::Value)}else{[IO.File]::Move($temporary,$target)}
 }finally{if([IO.File]::Exists($temporary)){[IO.File]::Delete($temporary)}}
}

# Unit checks may load the file-copy boundary without registering/running tasks.
# One in-process reader can fill the protected cache while the first
# installer runs. It cannot start an installer, publish a receipt or change
# the manifest. The Office pass still checks every cached file against it.
function Test-OfficeReadAhead([int]$Processors,[long]$FreeMB,[long]$CommitMB,[long]$DiskBytes,[long]$PendingBytes) {
 return ($Processors -ge 4 -and $FreeMB -ge 384 -and $CommitMB -ge 512 -and
         $PendingBytes -ge 8MB -and $DiskBytes -ge ($PendingBytes+8GB))
}

function Start-OfficeReadAhead($Files,[string]$Source,[string]$Cache) {
 $reader=[PowerShell]::Create()
 try {
  $job={
   param($Worker,$Files,$Source,$Cache)
   . $Worker -Library
   foreach($file in $Files){
    if($file.Root -cne 'Windows' -or $file.Destination -notlike 'Office\*' -or [long]$file.Bytes -lt 8MB){continue}
    if(Test-Path -LiteralPath (Get-DesktopSetupPath $Cache $file.Destination)){continue}
    Copy-DesktopSetupInput $file $Source $Cache
   }
  }
  [void]$reader.AddScript($job.ToString()).AddArgument($PSCommandPath).AddArgument($Files).AddArgument($Source).AddArgument($Cache)
  return @{Reader=$reader;Handle=$reader.BeginInvoke()}
 }catch{$reader.Dispose();throw}
}

function Close-OfficeReadAhead($Work) {
 if(!$Work){return}
 try{[void]$Work.Reader.EndInvoke($Work.Handle)}
 catch{Write-Verbose 'The Office step will prepare any remaining files.'}
 finally{$Work.Reader.Dispose()}
}

if($Library){return}
if([Security.Principal.WindowsIdentity]::GetCurrent().User.Value -ne 'S-1-5-18'){throw 'Desktop setup requires its fixed SYSTEM task'}
$root=[IO.Path]::GetFullPath($PSScriptRoot)
if($root -ine [IO.Path]::GetFullPath((Join-Path $env:ProgramData 'TechLoungeOS\MachineSetup'))){throw 'Desktop setup must stay in its protected fixed folder'}
Assert-DesktopSetupUnlinked $root

function Write-DesktopSetupStatus([string]$Phase,[string]$Step,[string]$Message) {
 $status=[ordered]@{schema=1;phase=$Phase;step=$Step;message=$Message;updatedUtc=[DateTime]::UtcNow.ToString('o');completed=$script:done;total=$script:total}
 $path=Join-Path $root 'status.json';$temporary=$path+'.tmp'
 [IO.File]::WriteAllText($temporary,($status|ConvertTo-Json -Compress),[Text.UTF8Encoding]::new($false))
 if(Test-Path -LiteralPath $path){[IO.File]::Replace($temporary,$path,[NullString]::Value)}else{[IO.File]::Move($temporary,$path)}
}

$gate=[IO.File]::Open((Join-Path $root 'install.lock'),'OpenOrCreate','ReadWrite','None')
$script:done=0;$script:total=0;$current=''
$deferOffice=!(Test-Path -LiteralPath (Join-Path $root 'core-ready'))
$readAhead=$null
$stageStarted=[DateTime]::UtcNow
try {
 if(Test-Path -LiteralPath (Join-Path $root 'runtime-policy.ps1')){
  . (Join-Path $root 'runtime-policy.ps1')
  Initialize-TweaksRuntimePolicies
 }
 if(Test-Path -LiteralPath (Join-Path $root 'complete')){exit 0}
 $runningFile=Join-Path $root 'running.json'
 if(Test-Path -LiteralPath $runningFile){
  $prior=[IO.File]::ReadAllText($runningFile,[Text.Encoding]::UTF8)|ConvertFrom-Json
  $active=Get-Process -Id ([int]$prior.pid) -ErrorAction SilentlyContinue
  if($active -and $active.StartTime.ToUniversalTime().ToString('o') -ceq [string]$prior.startedUtc){
   Write-DesktopSetupStatus 'installing' ([string]$prior.id) 'The previous installer is still running. No duplicate was started.';exit 4
  }
 }
 # There is no boot trigger. The ordinary-user launcher also checks actual shell windows.
 if(!@(Get-Process explorer -ErrorAction SilentlyContinue|Where-Object {$_.SessionId -gt 0}).Count){
  Write-DesktopSetupStatus 'waiting' '' 'Waiting for the Windows desktop. No installer was started.';exit 3
 }
 $manifest=Join-Path $root 'steps.json'
 if((Get-Item -LiteralPath $manifest).Length -gt 1048576){throw 'Desktop setup manifest exceeds its budget'}
 $steps=ConvertFrom-Json -InputObject ([IO.File]::ReadAllText($manifest,[Text.Encoding]::UTF8))
 $steps=@($steps)
 $order=@('Runtimes','Edge','StoreXbox','HWiNFO','LegacyNetwork','Recovery','Office')
 $previous=-1
 foreach($step in $steps){
  $index=[Array]::IndexOf($order,[string]$step.Id)
  if($index -le $previous -or @($step.Files).Count -lt 1 -or @($step.Files).Count -gt 4096){throw 'Unsupported or unordered desktop setup step'}
  $previous=$index
  $names=@{}
  foreach($file in $step.Files){
   if($file.Root -cnotin @('Windows','Common') -or !(Test-DesktopSetupRelative ([string]$file.Path)) -or !(Test-DesktopSetupRelative ([string]$file.Destination)) -or
      [long]$file.Bytes -lt 0 -or [long]$file.Bytes -gt 4294967296 -or [string]$file.Sha256 -notmatch '\A[a-fA-F0-9]{64}\z' -or $names.ContainsKey([string]$file.Destination)){throw 'Unsafe desktop setup file manifest'}
   $names[[string]$file.Destination]=$true
  }
  if(($step.Files|Measure-Object Bytes -Sum).Sum -gt 10737418240){throw 'Desktop setup step exceeds its byte budget'}
 }
 if(!$steps.Count){throw 'No machine installation steps were staged'}
 $script:total=$steps.Count
 foreach($step in $steps){
  $current=[string]$step.Id;$receipt=Join-Path $root ($current+'.done')
  if(Test-Path -LiteralPath $receipt){$script:done++;continue}
  if($current -ceq 'Office' -and $deferOffice){
   Close-OfficeReadAhead $readAhead
   $readAhead=$null
   [IO.File]::WriteAllText((Join-Path $root 'core-ready'),'Required components verified; Office is deferred until selected apps finish.')
   Write-DesktopSetupStatus 'queued' 'Office' 'Required components are ready. Selected apps install next, then Microsoft 365.'
   exit 0
  }
  $stageStarted=[DateTime]::UtcNow
  $cache=Get-DesktopSetupPath $root ('payloads\'+$current)
  Assert-DesktopSetupUnlinked $cache
  New-Item -ItemType Directory -Path $cache -Force|Out-Null
  $drive=[IO.DriveInfo]::new([IO.Path]::GetPathRoot($cache))
  $reserve=if($current -ceq 'Office'){6442450944}else{2147483648}
  Write-DesktopSetupStatus 'preparing' $current 'Preparing and verifying installer files. You can keep using your desktop.'
  $cached=Test-Path -LiteralPath (Join-Path $cache 'cache-ready')
  # A retry only needs room for inputs that still have to be copied.
  $needed=0L
  $pending=foreach($file in $step.Files){
   $target=Get-DesktopSetupPath $cache ([string]$file.Destination)
   Assert-DesktopSetupUnlinked $target
   # Office writes its actual local source into this protected working configuration.
   if($cached -and $current -ceq 'Office' -and $file.Destination -ceq 'Configuration.xml' -and (Test-Path -LiteralPath $target)){continue}
   if((Test-Path -LiteralPath $target) -and (Get-Item -LiteralPath $target).Length -eq [long]$file.Bytes){
    $digest=Invoke-DesktopFileRead {(Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash}
    if($digest -ieq [string]$file.Sha256){continue}
   }
   $needed+=[long]$file.Bytes
   $file
  }
  if($drive.AvailableFreeSpace -lt ($needed+$reserve)){throw 'Free more space on the Windows drive before retrying setup'}
  foreach($file in $pending){
   $sourceRoot=if($file.Root -ceq 'Windows'){$env:SystemRoot}else{$env:ProgramData}
   Copy-DesktopSetupInput $file $sourceRoot $cache
  }
  [IO.File]::WriteAllText((Join-Path $cache 'cache-ready'),'Pinned files copied and read back successfully')
  Write-DesktopSetupStatus 'installing' $current 'Installing quietly. Your Windows desktop remains available.'
  $launcher=Join-Path $env:ProgramData 'TechLoungeOS\FirstLogin.exe'
  $start=[Diagnostics.ProcessStartInfo]::new($launcher,('--machine-installer '+$current))
  $start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.WorkingDirectory=$cache
  $installer=[Diagnostics.Process]::Start($start)
  try {
   try{[IO.File]::WriteAllText((Join-Path $root 'running.json'),(@{id=$current;pid=$installer.Id;startedUtc=$installer.StartTime.ToUniversalTime().ToString('o')}|ConvertTo-Json -Compress))}
   catch{if(!$installer.HasExited){throw}}
   if($deferOffice -and $script:done -eq 0 -and $steps[-1].Id -ceq 'Office'){
    try{
     $files=$steps[-1].Files
     $next=Get-DesktopSetupPath $root 'payloads\Office'
     $memory=Get-CimInstance Win32_OperatingSystem -Property FreePhysicalMemory,FreeVirtualMemory -OperationTimeoutSec 5
     if(!(Test-Path -LiteralPath $next) -and
        (Test-OfficeReadAhead ([Environment]::ProcessorCount) ([math]::Floor($memory.FreePhysicalMemory/1024)) ([math]::Floor($memory.FreeVirtualMemory/1024)) $drive.AvailableFreeSpace ($steps.Files|Measure-Object Bytes -Sum).Sum)){
      $readAhead=Start-OfficeReadAhead $files $env:SystemRoot $next
     }
    }catch{Write-Verbose 'Office files will be prepared during the Office step.'}
   }
  # Never terminate Windows servicing or a vendor installer to satisfy a timer.
  while(!$installer.WaitForExit(1000)){
   $elapsed=[TimeSpan]([DateTime]::UtcNow-$stageStarted)
   $message=if($current -ceq 'Office'){'Installing Microsoft 365 from its verified offline files. Smaller selected apps have finished.'}else{'Installing quietly. Your Windows desktop remains available.'}
   Write-DesktopSetupStatus 'installing' $current ($message+' This stage: '+$elapsed.ToString('hh\:mm\:ss')+'. Keep this PC on; do not restart.')
  }
  if($installer.ExitCode -notin @(0,3010)){throw ('Installer did not complete: '+$current+' (exit '+$installer.ExitCode+')')}
  }finally{$installer.Dispose()}
  $marker=switch($current){
   'StoreXbox'{Join-Path $cache 'packages-ready'}
   'Office'{Join-Path $cache 'TechLoungeOS-Office-State\complete'}
   'LegacyNetwork'{Join-Path $env:ProgramData 'TechLoungeOS\legacy-network\complete'}
   'Recovery'{Join-Path $env:ProgramData 'TechLoungeOS\recovery\complete'}
   default{Join-Path $cache 'complete'}
  }
  if(!(Test-Path -LiteralPath $marker)){throw ('Installer verification is incomplete: '+$current)}
  if((Test-Path -LiteralPath (Join-Path $cache 'restart-required')) -or
     (Test-Path -LiteralPath (Join-Path $cache 'TechLoungeOS-Office-State\restart-required')) -or
     ($current -ceq 'LegacyNetwork' -and (Test-Path -LiteralPath (Join-Path $env:ProgramData 'TechLoungeOS\legacy-network\restart-required')))){
    [IO.File]::WriteAllText((Join-Path $root 'restart-required'),'A normal Windows restart is needed. None was forced.')
  }
  [IO.File]::WriteAllText($receipt,'Installer and completion receipt verified')
  $script:done++
 }
 [IO.File]::WriteAllText((Join-Path $root 'complete'),'All required machine installers completed')
 [IO.File]::WriteAllText((Join-Path $root 'core-ready'),'Required components verified')
 Write-DesktopSetupStatus 'complete' '' 'Required installers are ready. Selected apps and final settings can continue.'
 Remove-Item -LiteralPath (Join-Path $root 'running.json') -ErrorAction SilentlyContinue
}catch{
 Write-DesktopSetupStatus 'failed' $current $_.Exception.Message
 throw
}finally{
 try{Close-OfficeReadAhead $readAhead}finally{$gate.Dispose()}
}
