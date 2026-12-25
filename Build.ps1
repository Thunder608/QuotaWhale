[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
$root=$PSScriptRoot;$src=Join-Path $root 'src';$assets=Join-Path $root 'assets';$rt=Join-Path $root 'runtime'
if(!(Test-Path -LiteralPath $rt)){New-Item -ItemType Directory -Path $rt|Out-Null}
if((Get-Item -LiteralPath $rt).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Unsafe build output directory'}
$csc=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if(!(Test-Path -LiteralPath $csc -PathType Leaf)){throw '.NET Framework x64 C# compiler is required.'}
$dll=Join-Path $rt 'DeepSeekBadge-v1.2.0.dll';$exe=Join-Path $rt 'NativePanel-v1.2.0.exe';$watch=Join-Path $rt 'QuotaWhale-Lifecycle.exe'
& $csc /nologo /target:library /platform:x64 /optimize+ ('/out:'+$dll) /r:System.Windows.Forms.dll /r:System.Drawing.dll ('/resource:'+(Join-Path $assets 'DeepSeek-official-icon.png')+',DeepSeekOfficialWhale.png') @('BadgeForm-v1.2.0.cs','DpiHelper-v0.4.cs','WindowMotionTracker-v1.0.1.cs','AlphaLayer-v0.5.cs'|ForEach-Object{Join-Path $src $_})
if($LASTEXITCODE -ne 0){throw 'Badge DLL build failed'}
& $csc /nologo /target:winexe /platform:x64 /optimize+ ('/out:'+$exe) /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.Security.dll ('/r:'+$dll) @('NativePanel-v1.2.0.cs','BalanceProviders.cs','CallHistoryForm.cs','UsageSnapshotReader-v1.1.2.cs','OfficialTailAnimation.cs','ForegroundAnchor-v1.1.3.cs'|ForEach-Object{Join-Path $src $_})
if($LASTEXITCODE -ne 0){throw 'Native panel build failed'}
& $csc /nologo /target:winexe /platform:x64 /optimize+ ('/out:'+$watch) (Join-Path $src 'QuotaWhale-Lifecycle.cs')
if($LASTEXITCODE -ne 0){throw 'Lifecycle build failed'}
Copy-Item -LiteralPath (Join-Path $assets 'DeepSeek-running-whale-official.png') -Destination $rt -Force
Copy-Item -LiteralPath (Join-Path $src 'sync-billing.js') -Destination $rt -Force
Copy-Item -LiteralPath (Join-Path $root 'Manage.ps1') -Destination $rt -Force
$files=@('DeepSeekBadge-v1.2.0.dll','NativePanel-v1.2.0.exe','QuotaWhale-Lifecycle.exe','DeepSeek-running-whale-official.png','sync-billing.js','Manage.ps1')
$rows=@(foreach($n in $files){$f=Join-Path $rt $n;[pscustomobject]@{name=$n;bytes=(Get-Item -LiteralPath $f).Length;sha256=(Get-FileHash -LiteralPath $f).Hash}})
@{product='QuotaWhale';version='1.2.0-rc.1';files=$rows}|ConvertTo-Json -Depth 5|Set-Content -Encoding UTF8 -LiteralPath (Join-Path $rt 'payload-manifest.json')
'Built runtime and SHA-256 manifest. The runtime directory is not source-controlled.'