#requires -Version 5.1
[CmdletBinding()]
param([Parameter(Mandatory)][ValidateSet('Build','Smoke','HostName','BuildUiAutomation')][string]$Case,
      [Parameter(Mandatory)][string]$ArtifactDirectory,
      [ValidatePattern('^[A-Fa-f0-9]{64}$')][string]$ExpectedProofSha256,
      [string]$AdmissionFile)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$artifact=[IO.Path]::GetFullPath($ArtifactDirectory)
if(-not $artifact.StartsWith([IO.Path]::GetTempPath().TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'PRIVATE_TEMP_REQUIRED'}
if($AdmissionFile){
    $wait=[Diagnostics.Stopwatch]::StartNew()
    while(-not [IO.File]::Exists($AdmissionFile)){if($wait.Elapsed.TotalSeconds -gt 30){exit 2};Start-Sleep -Milliseconds 20}
    Set-Location -LiteralPath $root
    $project=if($Case -eq 'BuildUiAutomation'){Join-Path $root 'tools/DocView.UiAutomation/DocView.UiAutomation.csproj'}else{Join-Path $PSScriptRoot 'Probe/DocView.MergeOnly.Proof.csproj'}
    & dotnet build $project -c Release -m:1 --disable-build-servers -p:UseSharedCompilation=false -p:BuildProjectReferences=false -p:DocViewSkipPublishedWorkers=true -v:minimal
    exit $LASTEXITCODE
}
if(Test-Path -LiteralPath $artifact){throw 'NEW_PRIVATE_TEMP_REQUIRED'}
$null=New-Item -ItemType Directory -Path $artifact
. (Join-Path $root 'tools/validation/post-merge/OwnedProcessIdentity.ps1')
. (Join-Path $root 'tools/Write-DocViewUiScenarioState.ps1')
$admission=Join-Path $artifact 'admitted'
foreach($value in @($PSCommandPath,$artifact,$admission)){if($value.Contains('"')){throw 'LITERAL_ARGUMENTS_REQUIRED'}}
if($Case -in @('Build','BuildUiAutomation')){
    $exe=Join-Path $PSHOME 'powershell.exe'
    $arguments='-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "'+$PSCommandPath+'" -Case '+$Case+' -ArtifactDirectory "'+$artifact+'" -AdmissionFile "'+$admission+'"'
    $deadline=300
}else{
    $exe=Join-Path $PSScriptRoot 'Probe/bin/Release/net10.0-windows/DocView.MergeOnly.Proof.exe'
    if(-not $ExpectedProofSha256 -or (Get-FileHash -LiteralPath $exe).Hash -ne $ExpectedProofSha256){throw 'PROOF_TRUST_MISMATCH'}
    $arguments='"'+$admission+'" "'+$artifact+'"';$deadline=120
    if($Case -eq 'HostName'){
        $main=Join-Path $root 'src/DocView.Presentation.Wpf/bin/Release/net10.0-windows/DocView.exe'
        $arguments+=' HostName "'+$main+'" '+(Get-FileHash -LiteralPath $main).Hash
    }
}
$start=[Diagnostics.ProcessStartInfo]::new($exe,$arguments)
$start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.WorkingDirectory=$artifact
$start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
$mutex=[Threading.Mutex]::new($false,('Local\DocView.MergeOnly06.'+[guid]::NewGuid().ToString('N')))
$held=$false;$success=$false
try{
    $held=$mutex.WaitOne(0);if(-not $held){throw 'OWN_MUTEX_UNAVAILABLE'}
    $result=Invoke-DocViewOwnedProcess -StartInfo $start -ArtifactDirectory $artifact -AdmissionFile $admission -DeadlineSeconds $deadline
    $success=$result.Success;$result
}finally{
    $returned=$false;if($held){$mutex.ReleaseMutex();$returned=$true};$mutex.Dispose()
    Write-DocViewScenarioJson (Join-Path $artifact 'invocation-release.json') ([pscustomobject]@{Success=$success;MutexReturned=$returned;SharedAdmission=$false})
}
