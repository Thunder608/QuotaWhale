[CmdletBinding()]param()
$ErrorActionPreference='Stop'
$root=$PSScriptRoot;$rt=Join-Path $root 'runtime';$qa=Join-Path $env:TEMP ('QuotaWhale-Test-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $qa|Out-Null
$m=Get-Content -Raw -Encoding UTF8 -LiteralPath (Join-Path $rt 'payload-manifest.json')|ConvertFrom-Json
foreach($row in $m.files){$src=Join-Path $rt $row.name;if((Get-FileHash -LiteralPath $src).Hash -ne $row.sha256){throw 'Runtime hash mismatch'};Copy-Item -LiteralPath $src -Destination $qa}
foreach($check in @(@('QuotaWhale-Lifecycle.exe','--selftest'),@('NativePanel-v1.2.0.exe','--provider-selftest'),@('NativePanel-v1.2.0.exe','--zorder-selftest'),@('NativePanel-v1.2.0.exe','--probe'),@('NativePanel-v1.2.0.exe','--history-probe'))){
 $r=Start-Process -FilePath (Join-Path $qa $check[0]) -ArgumentList $check[1] -WorkingDirectory $qa -WindowStyle Hidden -PassThru -Wait
 if($r.ExitCode -ne 0){throw ('Failed test: '+($check -join ' ')+' code '+$r.ExitCode)}
 Write-Output (($check -join ' ')+' PASS')
}
$node=Get-Command node.exe -ErrorAction SilentlyContinue
if($node){& $node.Source (Join-Path $qa 'sync-billing.js') --selftest;if($LASTEXITCODE -ne 0){throw 'Node fixture failed'};Write-Output 'Node billing fixture PASS'}else{Write-Output 'Node billing fixture SKIPPED: Node not installed; provider CLI is optional.'}
Write-Output ('Synthetic test output: '+$qa+'; no live account or Codex task was accessed.')