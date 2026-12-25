[CmdletBinding()]
param(
 [ValidateSet('Check','Install','Uninstall')][string]$Mode='Check',
 [string]$FixtureDirectory=''
)
$ErrorActionPreference='Stop'
$source=$PSScriptRoot
$fixture=![string]::IsNullOrWhiteSpace($FixtureDirectory)
$target=Join-Path $env:LOCALAPPDATA 'Programs\QuotaWhale'
if($fixture){
 $f=[IO.Path]::GetFullPath($FixtureDirectory).TrimEnd('\')
 $temp=[IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
 if(!($f.StartsWith($temp+'\',[StringComparison]::OrdinalIgnoreCase)) -or (Split-Path $f -Leaf) -notmatch '^QuotaWhale-Fixture-[0-9a-f]{32}$'){throw 'Fixture must be a new, explicitly named QuotaWhale test directory under TEMP.'}
 $target=$f
}
$target=[IO.Path]::GetFullPath($target).TrimEnd('\')
$manifestPath=Join-Path $source 'payload-manifest.json'
$installedPath=Join-Path $target 'installed-manifest.json'
$sid=[Security.Principal.WindowsIdentity]::GetCurrent().User.Value
$taskName='QuotaWhale-Lifecycle-'+$sid
$watcher=Join-Path $target 'QuotaWhale-Lifecycle.exe'
function Assert-SafeDirectory([string]$path){
 if(Test-Path -LiteralPath $path){$i=Get-Item -Force -LiteralPath $path;if(!$i.PSIsContainer -or ($i.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Unsafe destination directory.'}}
}
function Assert-Regular([string]$path){
 if(!(Test-Path -LiteralPath $path -PathType Leaf)){throw ('Missing file: '+(Split-Path $path -Leaf))}
 $i=Get-Item -Force -LiteralPath $path;if($i.Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Reparse file refused.'}
}
function Read-Manifest([string]$path){
 Assert-Regular $path
 $m=Get-Content -Raw -Encoding UTF8 -LiteralPath $path | ConvertFrom-Json
 if($m.product -ne 'QuotaWhale' -or !$m.files -or $m.version -notmatch '^\d+\.\d+\.\d+(-rc\.\d+)?$'){throw 'Invalid package manifest.'}
 $names=@{};foreach($row in $m.files){
  $n=[string]$row.name;if($n -notmatch '^[a-zA-Z0-9][a-zA-Z0-9._-]{0,100}$' -or $n -in @('installed-manifest.json','payload-manifest.json','billing.json','daily-usage.json','widget-settings.json') -or $n -match '\.dpapi$|\.log$' -or $names.ContainsKey($n)){throw 'Unsafe or duplicate manifest path.'}
  if([string]$row.sha256 -notmatch '^[a-fA-F0-9]{64}$'){throw 'Invalid file hash.'};$names[$n]=$true
 }
 return $m
}
function Verify-Payload($m,[string]$root){
 Assert-SafeDirectory $root
 foreach($row in $m.files){$f=Join-Path $root $row.name;Assert-Regular $f;if((Get-Item -LiteralPath $f).Length -ne [long]$row.bytes -or (Get-FileHash -LiteralPath $f).Hash -ne $row.sha256){throw ('Package check failed: '+$row.name)}}
}
function Task-IfOwned {
 if($fixture){return $null};$t=Get-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue
 if($t){if(@($t.Actions).Count -ne 1 -or [IO.Path]::GetFullPath($t.Actions[0].Execute) -ne $watcher){throw 'A different scheduled task has this name; refusing to change it.'}};return $t
}
function Stop-Owned($prior){
 if($fixture){return};$t=Task-IfOwned;if($t -and $t.State -ne 'Ready'){Stop-ScheduledTask -TaskName $taskName -ErrorAction Stop;Start-Sleep -Milliseconds 300}
 if(!$prior){return}
 foreach($row in $prior.files|Where-Object {$_.name -match '^(QuotaWhale-Lifecycle|NativePanel-v\d+\.\d+\.\d+)\.exe$'}){
  $expected=Join-Path $target $row.name
  foreach($p in @(Get-Process -Name ([IO.Path]::GetFileNameWithoutExtension($row.name)) -ErrorAction SilentlyContinue)){if($p.Path -eq $expected){Stop-Process -Id $p.Id -ErrorAction Stop}}
 }
}
function Register-OwnedTask {
 if($fixture){return}
 $null=Task-IfOwned
 $svc=New-Object -ComObject 'Schedule.Service';$svc.Connect();$folder=$svc.GetFolder('\')
 $def=$svc.NewTask(0);$def.RegistrationInfo.Description='QuotaWhale local companion; current user only; starts on logon, unlock and resume.'
 $def.Principal.UserId=$sid;$def.Principal.LogonType=3;$def.Principal.RunLevel=0
 $def.Settings.Enabled=$true;$def.Settings.StartWhenAvailable=$true;$def.Settings.DisallowStartIfOnBatteries=$false;$def.Settings.StopIfGoingOnBatteries=$false;$def.Settings.ExecutionTimeLimit='PT0S';$def.Settings.MultipleInstances=2;$def.Settings.RestartInterval='PT1M';$def.Settings.RestartCount=3
 $logon=$def.Triggers.Create(9);$logon.UserId=$sid;$logon.Delay='PT10S';$logon.Enabled=$true
 $unlock=$def.Triggers.Create(11);$unlock.UserId=$sid;$unlock.StateChange=8;$unlock.Delay='PT3S';$unlock.Enabled=$true
 $resume=$def.Triggers.Create(0);$resume.Subscription='<QueryList><Query Id="0" Path="System"><Select Path="System">*[System[Provider[@Name="Microsoft-Windows-Power-Troubleshooter"] and EventID=1]]</Select></Query></QueryList>';$resume.Delay='PT10S';$resume.Enabled=$true
 $act=$def.Actions.Create(0);$act.Path=$watcher;$act.WorkingDirectory=$target
 $null=$folder.RegisterTaskDefinition($taskName,$def,6,$sid,$null,3,$null)
 $t=Task-IfOwned;if(!$t -or $t.Triggers.Count -ne 3 -or $t.Principal.RunLevel -ne 'Limited'){throw 'Startup task could not be verified.'}
}
function Shortcut-Path {Join-Path ([Environment]::GetFolderPath('Programs')) 'QuotaWhale.lnk'}
function Set-Shortcut([bool]$remove){
 if($fixture){return};$where=Shortcut-Path;$shell=New-Object -ComObject WScript.Shell
 if(Test-Path -LiteralPath $where){$old=$shell.CreateShortcut($where);if($old.TargetPath -ne $watcher){Write-Warning 'An unrelated shortcut has the same name; left unchanged.';return};if($remove){Remove-Item -LiteralPath $where -Force;return}}
 if(!$remove){$s=$shell.CreateShortcut($where);$s.TargetPath=$watcher;$s.Arguments='--resume';$s.WorkingDirectory=$target;$s.Description='QuotaWhale - restore the local widget';$s.Save()}
}
Assert-SafeDirectory $target
if($Mode -eq 'Check' -or $Mode -eq 'Install'){
 if(!$env:LOCALAPPDATA){throw 'No per-user application directory.'}
 if(![Environment]::Is64BitOperatingSystem){throw 'Windows x64 is required.'}
 $m=Read-Manifest $manifestPath;Verify-Payload $m $source
 Write-Output ("Verified QuotaWhale package "+$m.version+" ("+@($m.files).Count+" files).")
 if($Mode -eq 'Check'){return}
 $prior=$null;if(Test-Path -LiteralPath $installedPath){$prior=Read-Manifest $installedPath}
 if(!(Test-Path -LiteralPath $target)){New-Item -ItemType Directory -Path $target -Force|Out-Null}
 if(!$prior -and @(Get-ChildItem -LiteralPath $target -Force).Count -gt 0){throw 'Installation directory is not empty and has no trusted QuotaWhale manifest. Refusing to overwrite.'}
 $oldNames=@{};if($prior){foreach($r in $prior.files){$oldNames[$r.name]=$true}}
 foreach($r in $m.files){$f=Join-Path $target $r.name;if(Test-Path -LiteralPath $f){Assert-Regular $f;if(!$oldNames.ContainsKey($r.name)){throw ('Unowned destination file: '+$r.name)}}}
 $back=Join-Path $target ('rollback-'+[guid]::NewGuid().ToString('N'))
 New-Item -ItemType Directory -Path $back|Out-Null
 if($prior){Copy-Item -LiteralPath $installedPath -Destination (Join-Path $back 'installed-manifest.json');foreach($r in $prior.files){$f=Join-Path $target $r.name;if(Test-Path -LiteralPath $f){Assert-Regular $f;Copy-Item -LiteralPath $f -Destination (Join-Path $back $r.name)}}}
 $changed=New-Object 'System.Collections.Generic.List[string]'
 try{
  Stop-Owned $prior
  foreach($r in $m.files){
   $f=Join-Path $target $r.name;$tmp=Join-Path $target ('.stage-'+[guid]::NewGuid().ToString('N'));Copy-Item -LiteralPath (Join-Path $source $r.name) -Destination $tmp
   if((Get-FileHash -LiteralPath $tmp).Hash -ne $r.sha256){throw 'Staging hash mismatch.'}
   $changed.Add($r.name);if(Test-Path -LiteralPath $f){[IO.File]::Replace($tmp,$f,(Join-Path $back ("replaced-"+$r.name)))}else{[IO.File]::Move($tmp,$f)}
  }
  # Retire obsolete managed binaries only when their previous hash still matches.
  $nowNames=@{};foreach($row in $m.files){$nowNames[$row.name]=$true}
  if($prior){foreach($row in $prior.files){if(!$nowNames.ContainsKey($row.name)){$f=Join-Path $target $row.name;if(Test-Path -LiteralPath $f){Assert-Regular $f;if((Get-FileHash -LiteralPath $f).Hash -eq $row.sha256){$changed.Add($row.name);Remove-Item -LiteralPath $f -Force}else{Write-Warning ('Modified older file retained: '+$row.name)}}}}}
  Verify-Payload $m $target
  Copy-Item -LiteralPath $manifestPath -Destination $installedPath -Force
  Register-OwnedTask
  Set-Shortcut $false
  if(!$fixture){Start-ScheduledTask -TaskName $taskName}
  Write-Output ('Installed to '+$target)
 }catch{
  foreach($n in $changed){$f=Join-Path $target $n;$old=Join-Path $back $n;if(Test-Path -LiteralPath $old){Copy-Item -LiteralPath $old -Destination $f -Force}elseif(Test-Path -LiteralPath $f){Remove-Item -LiteralPath $f -Force}}
  if($prior){Copy-Item -LiteralPath (Join-Path $back 'installed-manifest.json') -Destination $installedPath -Force;if(!$fixture){try{$t=Task-IfOwned;if($t){Start-ScheduledTask -TaskName $taskName}}catch{}}}else{if(Test-Path -LiteralPath $installedPath){Remove-Item -LiteralPath $installedPath -Force};if(!$fixture){try{$owned=Task-IfOwned;if($owned){Unregister-ScheduledTask -TaskName $taskName -Confirm:$false};Set-Shortcut $true}catch{}}}
  throw
 }
}else{
 if(!(Test-Path -LiteralPath $installedPath)){throw 'No verified QuotaWhale install manifest; nothing removed.'}
 $m=Read-Manifest $installedPath;Stop-Owned $m
 if(!$fixture){$t=Task-IfOwned;if($t){Unregister-ScheduledTask -TaskName $taskName -Confirm:$false};Set-Shortcut $true}
 $remaining=@()
 foreach($r in $m.files){$f=Join-Path $target $r.name;if(!(Test-Path -LiteralPath $f)){continue};Assert-Regular $f;if((Get-FileHash -LiteralPath $f).Hash -eq $r.sha256){Remove-Item -LiteralPath $f -Force}else{$remaining+=$r.name}}
 if($remaining.Count){Write-Warning ('Modified files retained: '+($remaining -join ', '))}else{Remove-Item -LiteralPath $installedPath -Force}
 Write-Output ('Uninstalled managed program files; configuration, local history and rollback backups retained at '+$target)
}