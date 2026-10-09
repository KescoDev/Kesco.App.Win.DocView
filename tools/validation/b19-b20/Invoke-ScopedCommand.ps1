#requires -Version 5.1
<#
.SYNOPSIS
Runs one bounded B19/B20 build, targeted test or publication in an invocation-owned job.
.DESCRIPTION
The child waits for job admission before starting tools. Only owned descendants are
eligible for cleanup. A unique Local mutex is released in finally; no shared admission,
foreign process cleanup or schema checks. Raw compiler/test output stays in private TEMP.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][ValidateSet('Build','Tests','Publish')][string]$Case,
    [Parameter(Mandatory)][string]$ArtifactDirectory,
    [string]$Filter='FullyQualifiedName~OperatorLanguage', [string]$Destination,
    [ValidateSet('SharedRuntime','SelfContained')][string]$PackageMode='SharedRuntime',
    [ValidateSet('Wpf','DeploymentProbe','SqlDiagnosticProbe')][string]$BuildTarget='Wpf',
    [ValidateRange(30,1800)][int]$DeadlineSeconds=300, [string]$AdmissionFile)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$artifact=[IO.Path]::GetFullPath($ArtifactDirectory)
if(-not $artifact.StartsWith([IO.Path]::GetTempPath().TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Private TEMP evidence required'}
$null=New-Item -ItemType Directory -Path $artifact -Force
if($AdmissionFile){
    $barrier=[Diagnostics.Stopwatch]::StartNew()
    while(-not [IO.File]::Exists($AdmissionFile)){
        if($barrier.Elapsed.TotalSeconds -ge 30){throw 'Owned admission deadline exceeded'}
        Start-Sleep -Milliseconds 20
    }
    Set-Location -LiteralPath $root
    try{
        switch($Case){
            Build { $project=switch($BuildTarget){ 'DeploymentProbe'{'tools/DocView.DeploymentProbe/DocView.DeploymentProbe.csproj'} 'SqlDiagnosticProbe'{'tools/validation/b19-b20/SqlDiagnosticProbe/SqlDiagnosticProbe.csproj'} default{'src/DocView.Presentation.Wpf/DocView.Presentation.Wpf.csproj'} }; & dotnet build $project -c Release -m:1 --disable-build-servers -p:UseSharedCompilation=false -p:DocViewSkipPublishedWorkers=true -v:minimal }
            Tests { & dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release -m:1 --disable-build-servers -p:UseSharedCompilation=false --filter $Filter --logger 'trx;LogFileName=targeted.trx' --results-directory $artifact -v:minimal }
            Publish { & (Join-Path $root 'tools/Publish-DocViewStand.ps1') -Destination $Destination -SharedRuntime:($PackageMode -eq 'SharedRuntime'); if(-not (Test-Path -LiteralPath (Join-Path $Destination 'publish-receipt.json'))){throw 'Publication receipt missing'} }
        }
        if($LASTEXITCODE -ne 0){exit 1};exit 0
    }catch{Write-Output $_.Exception.GetType().Name;exit 1}
}
. (Join-Path $root 'tools/Write-DocViewUiScenarioState.ps1')
. (Join-Path $root 'tools/validation/post-merge/OwnedProcessIdentity.ps1')
$admission=Join-Path $artifact 'admitted'
foreach($value in @($PSCommandPath,$artifact,$admission,$Filter,$Destination)){if($value -and $value.Contains('"')){throw 'Literal command arguments required'}}
$arguments='-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "'+$PSCommandPath+'" -Case '+$Case+' -ArtifactDirectory "'+$artifact+'" -Filter "'+$Filter+'" -AdmissionFile "'+$admission+'"'
$arguments+=' -BuildTarget '+$BuildTarget
$arguments+=' -PackageMode '+$PackageMode
if($Destination){$arguments+=' -Destination "'+$Destination+'"'}
$start=[Diagnostics.ProcessStartInfo]::new((Join-Path $PSHOME 'powershell.exe'),$arguments)
$start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
$mutex=[Threading.Mutex]::new($false,('Local\DocView.B19B20.'+[guid]::NewGuid().ToString('N')))
$held=$false;$success=$false
try{
    $held=$mutex.WaitOne(0);if(-not $held){throw 'Own invocation mutex unavailable'}
    $result=Invoke-DocViewOwnedProcess -StartInfo $start -ArtifactDirectory $artifact -AdmissionFile $admission -DeadlineSeconds $DeadlineSeconds
    $success=$result.Success;$result
}finally{
    $returned=$false;if($held){$mutex.ReleaseMutex();$returned=$true};$mutex.Dispose()
    Write-DocViewScenarioJson (Join-Path $artifact 'invocation-release.json') ([pscustomobject]@{MutexReturned=$returned;Success=$success;SharedAdmission=$false})
}
