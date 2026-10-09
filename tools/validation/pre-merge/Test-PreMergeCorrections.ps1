<# Private synthetic B-MERGE-R08 proof. Original Guard and retained whole-tree supervisor stay authoritative. #>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ArtifactDirectory,[switch]$Baseline,[string]$OriginalWorker,[string]$CorpusDirectory,[switch]$ScenarioWorker)
$ErrorActionPreference='Stop'
$tools=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
. "$tools\Write-DocViewUiScenarioState.ps1"
. "$tools\validation\workspace-composition\StandLeaseGuard.ps1"
. "$tools\validation\post-merge\OwnedProcessIdentity.ps1"
if(-not $ScenarioWorker){
    $env:DOCVIEW_R08_MODE=if($OriginalWorker){'baseline-pdf'}elseif($Baseline){'baseline'}else{'fixed'}
    $env:DOCVIEW_R08_ORIGINAL_WORKER=$OriginalWorker
    if(-not $CorpusDirectory){throw 'Specify the exact A synthetic corpus directory'}
    $env:DOCVIEW_R08_CORPUS=[IO.Path]::GetFullPath($CorpusDirectory)
    $mutex=[Threading.Mutex]::new($false,('Local\DocView.Run.'+[guid]::NewGuid().ToString('N')));$scriptPath=$PSCommandPath
    $null=New-Item -ItemType Directory -Path $ArtifactDirectory
    try{
        $acquire={$held=$false;$abandoned=$false;try{$held=$mutex.WaitOne(0)}catch [Threading.AbandonedMutexException]{$held=$true;$abandoned=$true};[pscustomobject]@{Held=$held;Abandoned=$abandoned}}
        $run={param($case) Invoke-DocViewOwnedUiScenario -ScriptPath $scriptPath -ArtifactDirectory (Join-Path $ArtifactDirectory $case) -TimeoutSeconds 400 -StepTimeoutSeconds 120}
        $prove={param($case) Test-DocViewOwnedCaseExit -CaseDirectory (Join-Path $ArtifactDirectory ($case+'-supervisor'))}
        $record={param($receipt) Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'lease-receipt.json') $receipt}
        $null=Invoke-DocViewStandLeaseBatch -Cases @('Corrections') -Acquire $acquire -Release {$mutex.ReleaseMutex()} -GetLiveProcesses {Get-DocViewStandProcessFacts} -RunCase $run -ProveOwnExit $prove -WriteReceipt $record
    }finally{$mutex.Dispose()}
    return
}
$proof=Join-Path $PSScriptRoot 'Proof\bin\Release\net10.0-windows\DocView.PreMerge.Proof.exe'
$supervisor=Join-Path $PSScriptRoot 'Supervisor\bin\Release\net10.0-windows\DocView.PreMerge.Supervisor.exe'
$worker=[IO.Path]::GetFullPath((Join-Path $tools '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\ImagingWorker\DocView.Imaging.Worker.exe'))
if($env:DOCVIEW_R08_ORIGINAL_WORKER){$worker=$env:DOCVIEW_R08_ORIGINAL_WORKER}
& $supervisor $proof $ArtifactDirectory $worker $env:DOCVIEW_R08_MODE
if($LASTEXITCODE){throw 'Correction proof failed; retain result and owned-exit evidence'}
