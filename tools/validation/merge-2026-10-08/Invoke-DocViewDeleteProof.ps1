<# MERGE-VAL-04: exact merged scoped wrapper restricted to the independent DeleteRecovery case after the original batch stopped on SubsetRecovery failure. Guard, scenario and assertions unchanged. #>
<# Two bounded existing B13 scenarios under the session lease and retained-process supervisor. #>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ArtifactDirectory)
$ErrorActionPreference='Stop'
$tools=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
. "$tools\Write-DocViewUiScenarioState.ps1"
. "$tools\validation\workspace-composition\StandLeaseGuard.ps1"
. "$tools\validation\post-merge\OwnedProcessIdentity.ps1"
$mutex=[Threading.Mutex]::new($false,'Local\DocView.AgentAB.StandLease')
$previousSubset=$env:DOCVIEW_SUBSET_UI_CASE
$previousImage=$env:DOCVIEW_IMAGE_UI_CASE
$previousSubsetUnc=$env:DOCVIEW_SUBSET_UI_UNC
$previousImageUnc=$env:DOCVIEW_IMAGE_UI_UNC
try {
    $env:DOCVIEW_SUBSET_UI_CASE='UnknownFirst'
    $env:DOCVIEW_IMAGE_UI_CASE='LostDelete'
    $env:DOCVIEW_SUBSET_UI_UNC='0'
    $env:DOCVIEW_IMAGE_UI_UNC='0'
    $null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
    $acquire={ $held=$false;$abandoned=$false;try{$held=$mutex.WaitOne(0)}catch [Threading.AbandonedMutexException]{$held=$true;$abandoned=$true};[pscustomobject]@{Held=$held;Abandoned=$abandoned} }
    $run={param($case)
        $scriptPath=if($case -eq 'SubsetRecovery'){Join-Path $tools 'validation\subset-desktop\Test-DocViewSubsetDesktop.ps1'}else{Join-Path $tools 'validation\image-workflow\Test-DocViewImageWorkflow.ps1'}
        Invoke-DocViewOwnedUiScenario -ScriptPath $scriptPath -ArtifactDirectory (Join-Path $ArtifactDirectory $case) -TimeoutSeconds 600 -StepTimeoutSeconds 65
    }
    $prove={param($case) Test-DocViewOwnedCaseExit -CaseDirectory (Join-Path $ArtifactDirectory ($case+'-supervisor'))}
    $record={param($receipt) Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'lease-receipt.json') $receipt}
    $null=Invoke-DocViewStandLeaseBatch -Cases @('DeleteRecovery') -Acquire $acquire -Release {$mutex.ReleaseMutex()} -GetLiveProcesses {Get-DocViewStandProcessFacts} -RunCase $run -ProveOwnExit $prove -WriteReceipt $record
} finally {
    $env:DOCVIEW_SUBSET_UI_CASE=$previousSubset
    $env:DOCVIEW_IMAGE_UI_CASE=$previousImage
    $env:DOCVIEW_SUBSET_UI_UNC=$previousSubsetUnc
    $env:DOCVIEW_IMAGE_UI_UNC=$previousImageUnc
    $mutex.Dispose()
}
