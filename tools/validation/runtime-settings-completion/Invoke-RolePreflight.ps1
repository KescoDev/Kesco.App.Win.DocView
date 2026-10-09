#requires -Version 5.1
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ArtifactDirectory,
      [Parameter(Mandatory)][ValidatePattern('^[A-Fa-f0-9]{64}$')][string]$ExpectedProbeSha256,
      [switch]$ProbeSql)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$artifact=[IO.Path]::GetFullPath($ArtifactDirectory)
if(-not $artifact.StartsWith([IO.Path]::GetTempPath().TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $artifact)){throw 'NEW_PRIVATE_TEMP_REQUIRED'}
$probe=Join-Path $root 'tools/DocView.DeploymentProbe/bin/Release/net10.0/win-x64/DocView.DeploymentProbe.exe'
if((Get-FileHash -LiteralPath $probe).Hash -ne $ExpectedProbeSha256){throw 'PROBE_TRUST_MISMATCH'}
$null=New-Item -ItemType Directory -Path $artifact
. (Join-Path $root 'tools/validation/post-merge/OwnedProcessIdentity.ps1')
. (Join-Path $root 'tools/Write-DocViewUiScenarioState.ps1')
$admission=Join-Path $artifact 'admitted';$inputFile=Join-Path $artifact 'input.json'
[IO.File]::WriteAllText($inputFile,(@{ProbeSql=[bool]$ProbeSql;ArchiveReadFiles=@()}|ConvertTo-Json),[Text.UTF8Encoding]::new($false))
foreach($value in @($probe,$admission,$inputFile)){if($value.Contains('"')){throw 'LITERAL_ARGUMENTS_REQUIRED'}}
$start=[Diagnostics.ProcessStartInfo]::new($probe,('"'+$admission+'" "'+$inputFile+'"'))
$start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.WorkingDirectory=$artifact
$start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
$mutex=[Threading.Mutex]::new($false,('Local\DocView.RuntimeRolePreflight.'+[guid]::NewGuid().ToString('N')))
$held=$false;$success=$false
try{
    $held=$mutex.WaitOne(0);if(-not $held){throw 'OWN_MUTEX_UNAVAILABLE'}
    $result=Invoke-DocViewOwnedProcess -StartInfo $start -ArtifactDirectory $artifact -AdmissionFile $admission -DeadlineSeconds 25
    $success=$result.Success;$result
}finally{
    $returned=$false;if($held){$mutex.ReleaseMutex();$returned=$true};$mutex.Dispose()
    Write-DocViewScenarioJson (Join-Path $artifact 'invocation-release.json') ([pscustomobject]@{Success=$success;MutexReturned=$returned;SharedAdmission=$false;ProbeSha256=$ExpectedProbeSha256})
}
