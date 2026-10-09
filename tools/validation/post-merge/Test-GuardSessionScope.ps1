<#
.SYNOPSIS
Regression of real A/B process classifiers against isolated cross-session CIM fixtures.
.DESCRIPTION
No live inventory, GUI, SQL, mutex or process cleanup. Confirms independent RDP isolation and
refusal of unreadable current-session runners before any scenario can start.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Repository,[Parameter(Mandatory)][string]$ArtifactDirectory)
$ErrorActionPreference='Stop'
. (Join-Path $Repository 'tools/validation/workspace-composition/StandLeaseGuard.ps1')
. (Join-Path $Repository 'tools/validation/ui-parity/CompletedDialogStandGuard.ps1')
$session=[Diagnostics.Process]::GetCurrentProcess().SessionId
$results=[Collections.Generic.List[object]]::new()
function Get-CimInstance {param($ClassName,$Property,$OperationTimeoutSec,$ErrorAction) if($script:unavailable){throw 'SyntheticInventoryUnavailable'};$script:rows}
function Row([string]$name,[int]$sessionId,[string]$command=''){
    [pscustomobject]@{ProcessId=31415;ParentProcessId=0;Name=$name;SessionId=$sessionId;CommandLine=$command;CreationDate=[DateTime]::UtcNow}
}
function Check([bool]$condition,[string]$name){if(-not $condition){throw $name};$results.Add([pscustomobject]@{Name=$name;Passed=$true})}
# User override 2026-10-08: no inter-agent admission, even inside one session.
$root=[pscustomobject]@{ProcessId=$PID;ParentProcessId=0;Name='powershell.exe';SessionId=$session;CreationDate=[DateTime]::UtcNow.AddSeconds(-10)}
$foreign=Row 'powershell.exe' $session
$foreign.CommandLine=$null
$script:rows=@($root,$foreign)
Check (@(Get-DocViewStandProcessFacts).Count -eq 0) 'unrelated same-session runner ignored without CommandLine'
Check ((Get-CompletedDialogStandProof (Get-CompletedDialogStandSnapshot)).Reusable) 'unrelated native inventory does not gate admission'
$foreign.ParentProcessId=$PID
Check (@(Get-DocViewStandProcessFacts).Count -eq 1) 'own child remains observable'
$identity=[pscustomobject]@{Id=$PID;ParentId=0;SessionId=$session;CreatedUtcTicks=$root.CreationDate.ToUniversalTime().Ticks}
Check (-not (Get-CompletedDialogStandProof (Get-CompletedDialogStandSnapshot) @($identity) @($PID)).Reusable) 'own live child prevents completion proof'
$script:unavailable=$true
$denied=$false;try{$null=Get-DocViewStandProcessFacts}catch{$denied=$true}
Check $denied 'own inventory failure remains fail closed'
$script:unavailable=$false
foreach($wrapper in @('post-merge/Invoke-PostMergeStandCase.ps1','post-merge/Test-NativeTextReachability.ps1','post-merge/Test-DocumentShutdown.ps1','workspace-composition/Test-WorkspaceComposition.ps1','ui-parity/Test-CompletedDialogs.ps1','ui-parity/Test-CompletedDialogs-Adaptation.ps1','search-workflow/Test-SearchWorkflow.ps1','search-workflow/Test-SearchOwnerCorrections.ps1','search-workflow/Test-SearchNeighborReadiness.ps1')){
    $tokens=$null;$errors=$null
    $ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $Repository ('tools/validation/'+$wrapper)),[ref]$tokens,[ref]$errors)
    Check ($errors.Count -eq 0) ('wrapper syntax: '+$wrapper)
    $text=$ast.Extent.Text
    Check ($text.Contains('Local\DocView.Run.') -and -not $text.Contains("::new(`$false,'Local\DocView.AgentAB.StandLease'")) ('private invocation mutex: '+$wrapper)
}
$null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
function Check-MultipleOwnedManifest {
    $casePath=Join-Path $ArtifactDirectory 'multiple-owned-identities'
    $null=New-Item -ItemType Directory -Path $casePath -Force
    $identities=@(
        [pscustomobject]@{Id=31415;StartTimeUtcTicks=1;Executable='synthetic-launcher';Kind='Launcher'},
        [pscustomobject]@{Id=31416;StartTimeUtcTicks=2;Executable='synthetic-child';Kind='Descendant'})
    $identities|ConvertTo-Json|Set-Content (Join-Path $casePath 'owned-runtime-identities.json') -Encoding UTF8
    $observations=[pscustomobject]@{OwnExitProven=$true;Processes=@(
        [pscustomobject]@{Id=31415;Kind='Launcher';Exited=$true},
        [pscustomobject]@{Id=31416;Kind='Descendant';Exited=$true})}
    $observations|ConvertTo-Json -Depth 4|Set-Content (Join-Path $casePath 'owned-exit-observations.json') -Encoding UTF8
    $proof=Test-DocViewOwnedCaseExit -CaseDirectory $casePath -InspectInstance {param($identity) [pscustomobject]@{ActualInstanceGone=$true;IdentityKnown=$true}}
    Check ($proof.OwnExitProven -and @($proof.ProcessStates).Count -eq 2) 'A every identity in a multiple-process JSON manifest is verified'
    $proof=Test-DocViewOwnedCaseExit -CaseDirectory $casePath -InspectInstance {param($identity) [pscustomobject]@{ActualInstanceGone=($identity.Id -eq 31415);IdentityKnown=$true}}
    Check (-not $proof.OwnExitProven -and @($proof.ProcessStates).Count -eq 2) 'A surviving second process refuses release despite exited launcher'
}
Check-MultipleOwnedManifest
$receipt=[pscustomobject]@{Success=$true;Passed=$results.Count;Cases=@($results.ToArray());Mode='IsolatedCimNoStandAccess'}
$receipt|ConvertTo-Json -Depth 5|Set-Content (Join-Path $ArtifactDirectory 'session-scope-regression.json') -Encoding UTF8
$receipt|Select-Object Success,Passed,Mode
