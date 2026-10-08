<# Actual incoming wrapper/factory/window, original durable B13 abort and delivery restart.
The bounded proof names its private approved-capture/admission/cleanup fixture seam. No SQL. #>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ArtifactDirectory,[switch]$ScenarioWorker)
$ErrorActionPreference='Stop'
$tools=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
. "$tools\Write-DocViewUiScenarioState.ps1"
. "$tools\validation\workspace-composition\StandLeaseGuard.ps1"
. "$tools\validation\post-merge\OwnedProcessIdentity.ps1"
if(-not $ScenarioWorker){
    $null=New-Item -ItemType Directory -Path $ArtifactDirectory
    $env:DOCVIEW_R08_WIRING_SHARED=Join-Path $ArtifactDirectory 'private'
    $env:DOCVIEW_DEMO_INCOMING_DIRECTORY=Join-Path $env:DOCVIEW_R08_WIRING_SHARED 'incoming'
    $null=New-Item -ItemType Directory -Path $env:DOCVIEW_DEMO_INCOMING_DIRECTORY -Force
    [IO.File]::WriteAllBytes((Join-Path $env:DOCVIEW_DEMO_INCOMING_DIRECTORY 'synthetic.pdf'),[byte[]](1..128))
    $env:DOCVIEW_DEMO_INCOMING_SCOPE=[Guid]::NewGuid().ToString('N')
    $env:DOCVIEW_DEMO_INCOMING_LOSE_REPLY='false'
    $env:DOCVIEW_FULL_PAGE_CACHE_ENABLED='false'
    $mutex=[Threading.Mutex]::new($false,('Local\DocView.Run.'+[guid]::NewGuid().ToString('N')));$scriptPath=$PSCommandPath
    try{
        $acquire={$held=$false;$abandoned=$false;try{$held=$mutex.WaitOne(0)}catch [Threading.AbandonedMutexException]{$held=$true;$abandoned=$true};[pscustomobject]@{Held=$held;Abandoned=$abandoned}}
        $run={param($case)
            $env:DOCVIEW_R08_WIRING_MODE=if($case -eq 'Initial'){'initial'}else{'reopen'}
            Invoke-DocViewOwnedUiScenario -ScriptPath $scriptPath -ArtifactDirectory (Join-Path $ArtifactDirectory $case) -TimeoutSeconds 190 -StepTimeoutSeconds 70
        }
        $prove={param($case) Test-DocViewOwnedCaseExit -CaseDirectory (Join-Path $ArtifactDirectory ($case+'-supervisor'))}
        $record={param($receipt) Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'lease-receipt.json') $receipt}
        $null=Invoke-DocViewStandLeaseBatch -Cases @('Initial','Reopen') -Acquire $acquire -Release {$mutex.ReleaseMutex()} -GetLiveProcesses {Get-DocViewStandProcessFacts} -RunCase $run -ProveOwnExit $prove -WriteReceipt $record
    }finally{$mutex.Dispose()}
    return
}
$proof=Join-Path $PSScriptRoot 'DesktopRecoveryProof\bin\Release\net10.0-windows\DocView.DesktopRecovery.Proof.exe'
$supervisor=Join-Path $PSScriptRoot 'Supervisor\bin\Release\net10.0-windows\DocView.PreMerge.Supervisor.exe'
$worker=[IO.Path]::GetFullPath((Join-Path $tools '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\ImagingWorker\DocView.Imaging.Worker.exe'))
& $supervisor $proof $ArtifactDirectory $worker $env:DOCVIEW_R08_WIRING_MODE
if($LASTEXITCODE){throw 'Desktop wiring proof failed; retain the original outcome and owned-exit evidence'}
