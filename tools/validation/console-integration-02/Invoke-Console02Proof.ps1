#requires -Version 5.1
[CmdletBinding()]
param([Parameter(Mandatory)][ValidateSet('Build','BuildSharedUi','Worker','Sql','Console','Thumbnails','SharedWeb','SharedForms')][string]$Case,
    [Parameter(Mandatory)][string]$ArtifactDirectory,
    [string]$ExpectedProofSha256,[string]$ExpectedWorkerSha256,[string]$WorkerExecutable,[string]$AdmissionFile)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$artifact=[IO.Path]::GetFullPath($ArtifactDirectory)
if(-not $artifact.StartsWith([IO.Path]::GetTempPath().TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'PRIVATE_TEMP_REQUIRED'}
if($AdmissionFile){
    $watch=[Diagnostics.Stopwatch]::StartNew()
    while(-not [IO.File]::Exists($AdmissionFile)){if($watch.Elapsed.TotalSeconds -gt 30){exit 2};Start-Sleep -Milliseconds 20}
    Set-Location -LiteralPath $root
    if($Case -eq 'Build'){
        & dotnet build tools/validation/console-integration-02/Proof/DocView.Console02.Proof.csproj -c Release -m:1 --disable-build-servers -p:UseSharedCompilation=false -p:DocViewSkipPublishedWorkers=true -p:RuntimeIdentifiers=win-x64 -v:minimal
        exit $LASTEXITCODE
    }
    if($Case -eq 'BuildSharedUi'){
        & dotnet build tools/validation/legacy-ui-polish-09/Probe/DocView.LegacyUiPolish.Probe.csproj -c Release -m:1 --disable-build-servers -p:UseSharedCompilation=false -p:DocViewSkipPublishedWorkers=true '-p:RuntimeIdentifier=' -p:RuntimeIdentifiers=win-x64 -p:PlatformTarget=AnyCPU -v:minimal
        if($LASTEXITCODE -ne 0){exit $LASTEXITCODE}
        & dotnet build tools/validation/ui-unification/Supervisor/DocView.UiUnification.Supervisor.csproj -c Release -m:1 --disable-build-servers -p:UseSharedCompilation=false '-p:RuntimeIdentifier=' -v:minimal
        exit $LASTEXITCODE
    }
    if($Case -in @('SharedWeb','SharedForms')){
        $probe=Join-Path $root 'tools/validation/legacy-ui-polish-09/Probe/bin/Release/net10.0-windows/DocView.LegacyUiPolish.Probe.exe'
        $supervisor=Join-Path $root 'tools/validation/ui-unification/Supervisor/bin/Release/net10.0/DocView.UiUnification.Supervisor.exe'
        if(-not $ExpectedProofSha256 -or (Get-FileHash $probe).Hash -ne $ExpectedProofSha256){throw 'EXACT_SHARED_PROBE_PIN_REQUIRED'}
        $mode=if($Case -eq 'SharedWeb'){'web@96@ru'}else{'forms@96@ru'}
        & $supervisor $probe $artifact $mode
        exit $LASTEXITCODE
    }
    $exe=Join-Path $PSScriptRoot 'Proof/bin/Release/net10.0-windows/DocView.Console02.Proof.exe'
    $worker=if($WorkerExecutable){[IO.Path]::GetFullPath($WorkerExecutable)}else{Join-Path $root 'src/DocView.Presentation.Wpf/bin/Release/net10.0-windows/ImagingWorker/DocView.Imaging.Worker.exe'}
    if(-not $ExpectedProofSha256 -or (Get-FileHash $exe).Hash -ne $ExpectedProofSha256 -or -not $ExpectedWorkerSha256 -or (Get-FileHash $worker).Hash -ne $ExpectedWorkerSha256){throw 'EXACT_BINARY_PIN_REQUIRED'}
    & $exe $Case $artifact $worker $ExpectedWorkerSha256
    exit $LASTEXITCODE
}
if(Test-Path -LiteralPath $artifact){throw 'NEW_PRIVATE_TEMP_REQUIRED'}
$null=New-Item -ItemType Directory -Path $artifact
. (Join-Path $root 'tools/validation/post-merge/OwnedProcessIdentity.ps1')
. (Join-Path $root 'tools/Write-DocViewUiScenarioState.ps1')
$admission=Join-Path $artifact 'admitted'
foreach($value in @($PSCommandPath,$artifact,$admission)){if($value.Contains('"')){throw 'LITERAL_ARGUMENTS_REQUIRED'}}
$arguments='-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "'+$PSCommandPath+'" -Case '+$Case+' -ArtifactDirectory "'+$artifact+'" -AdmissionFile "'+$admission+'"'
if($ExpectedProofSha256){$arguments+=' -ExpectedProofSha256 '+$ExpectedProofSha256}
if($ExpectedWorkerSha256){$arguments+=' -ExpectedWorkerSha256 '+$ExpectedWorkerSha256}
if($WorkerExecutable){if($WorkerExecutable.Contains('"')){throw 'LITERAL_WORKER_PATH_REQUIRED'};$arguments+=' -WorkerExecutable "'+$WorkerExecutable+'"'}
$start=[Diagnostics.ProcessStartInfo]::new((Join-Path $PSHOME 'powershell.exe'),$arguments)
$start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.WorkingDirectory=$artifact
$start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
$mutex=[Threading.Mutex]::new($false,('Local\DocView.Console02.'+[guid]::NewGuid().ToString('N')))
$held=$false;$success=$false
try{
    $held=$mutex.WaitOne(0);if(-not $held){throw 'OWN_MUTEX_UNAVAILABLE'}
    $deadline=if($Case -in @('Build','BuildSharedUi')){300}else{120}
    $result=Invoke-DocViewOwnedProcess -StartInfo $start -ArtifactDirectory $artifact -AdmissionFile $admission -DeadlineSeconds $deadline
    $success=$result.Success;$result
}finally{
    $returned=$false;if($held){$mutex.ReleaseMutex();$returned=$true};$mutex.Dispose()
    Write-DocViewScenarioJson (Join-Path $artifact 'invocation-release.json') ([pscustomobject]@{Success=$success;MutexReturned=$returned;SharedAdmission=$false})
}
