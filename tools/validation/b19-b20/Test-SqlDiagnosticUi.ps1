#requires -Version 5.1
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ProbeExecutable,
      [Parameter(Mandatory)][ValidatePattern('^[A-Fa-f0-9]{64}$')][string]$ExpectedSha256,
      [ValidateSet('SqlAndPreferences','StartupSplash')][string]$Case='SqlAndPreferences',
      [string]$ArtifactDirectory=(Join-Path $env:TEMP ('DocView-B19-SqlUi-'+[guid]::NewGuid().ToString('N'))))
$ErrorActionPreference='Stop'
$exe=[IO.Path]::GetFullPath($ProbeExecutable);$artifact=[IO.Path]::GetFullPath($ArtifactDirectory)
if((Get-FileHash -LiteralPath $exe).Hash -ne $ExpectedSha256){throw 'PROBE_TRUST_MISMATCH'}
if(-not $artifact.StartsWith([IO.Path]::GetTempPath().TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $artifact)){throw 'NEW_PRIVATE_TEMP_REQUIRED'}
$null=New-Item -ItemType Directory -Path $artifact
. (Join-Path $PSScriptRoot '../post-merge/OwnedProcessIdentity.ps1')
. (Join-Path $PSScriptRoot '../../Write-DocViewUiScenarioState.ps1')
$admission=Join-Path $artifact 'admitted'
foreach($value in @($exe,$artifact,$admission)){if($value.Contains('"')){throw 'LITERAL_ARGUMENTS_REQUIRED'}}
$arguments='"'+$admission+'" "'+$artifact+'"'
if($Case -eq 'StartupSplash'){$arguments+=' StartupSplash'}
$start=[Diagnostics.ProcessStartInfo]::new($exe,$arguments)
$start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.WorkingDirectory=$artifact
$start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
$mutex=[Threading.Mutex]::new($false,('Local\DocView.SqlUi.'+[guid]::NewGuid().ToString('N')))
$held=$false;$success=$false
try{
    $held=$mutex.WaitOne(0);if(-not $held){throw 'OWN_MUTEX_UNAVAILABLE'}
    $result=Invoke-DocViewOwnedProcess -StartInfo $start -ArtifactDirectory $artifact -AdmissionFile $admission -DeadlineSeconds 60
    $success=$result.Success
    Get-Content -Raw -Encoding UTF8 (Join-Path $artifact 'result.json') | ConvertFrom-Json
}finally{
    $returned=$false;if($held){$mutex.ReleaseMutex();$returned=$true};$mutex.Dispose()
    Write-DocViewScenarioJson (Join-Path $artifact 'invocation-release.json') ([pscustomobject]@{Success=$success;MutexReturned=$returned;SharedAdmission=$false})
}
