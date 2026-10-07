<#
.SYNOPSIS
Regression of real A/B process classifiers against isolated cross-session CIM fixtures.
.DESCRIPTION
No live inventory, GUI, SQL, mutex or process cleanup. Confirms desktop isolation while
shared-resource A admission retains confirmed cross-session stand users and unknown ownership.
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
$script:rows=@((Row 'powershell.exe' ($session+1)))
Check (@(Get-DocViewStandProcessFacts).Count -eq 0) 'A foreign unknown shell does not occupy shared stand'
Check (@((Get-CompletedDialogStandSnapshot).Rows).Count -eq 0) 'B foreign unknown shell is excluded before classification'
$script:rows=@((Row 'powershell.exe' $session))
Check (@(Get-DocViewStandProcessFacts).Count -eq 1) 'A current unknown shell blocks'
Check (@(Get-DocViewStandProcessFacts -GuiSessionOnly).Count -eq 0) 'A current generic shell does not establish GUI occupancy'
$denied=$false;try{$null=Get-CompletedDialogStandSnapshot}catch{$denied=$_.Exception.Data['Category'] -eq 'RUNNER_COMMAND_LINE_UNREADABLE'}
Check $denied 'B current unreadable shell remains fail closed'
$script:rows=@((Row 'DocView.Presentation.Wpf.exe' ($session+1)))
Check (@(Get-DocViewStandProcessFacts).Count -eq 1) 'A confirmed foreign runtime blocks shared resources'
Check (@(Get-DocViewStandProcessFacts -GuiSessionOnly).Count -eq 0) 'A foreign GUI runtime does not occupy current desktop'
Check (@((Get-CompletedDialogStandSnapshot).Rows).Count -eq 0) 'B foreign GUI runtime is excluded from current desktop'
$script:rows=@((Row 'dotnet.exe' ($session+1) 'dotnet test DocView.Tests'))
Check (@(Get-DocViewStandProcessFacts).Count -eq 1) 'A confirmed foreign test runner blocks shared resources'
Check (@(Get-DocViewStandProcessFacts -GuiSessionOnly).Count -eq 0) 'A confirmed foreign runner does not occupy current desktop'
$script:rows=@((Row 'DocView.Presentation.Wpf.exe' $session))
Check (@(Get-DocViewStandProcessFacts -GuiSessionOnly).Count -eq 1) 'A current GUI runtime blocks'
Check ((Get-CompletedDialogStandSnapshot).Rows[0].Kind -eq 'StandProcess') 'B current GUI runtime blocks'
$script:rows=@((Row 'powershell.exe' $session));$script:rows[0].SessionId=$null
Check (@(Get-DocViewStandProcessFacts).Count -eq 1) 'A shared-resource unknown session remains fail closed'
$denied=$false;try{$null=Get-CompletedDialogStandSnapshot}catch{$denied=$_.Exception.Data['Category'] -eq 'RUNNER_COMMAND_LINE_UNREADABLE'}
Check $denied 'B unknown session remains fail closed'
$script:rows=@((Row 'dotnet.exe' $session 'dotnet DocView.UiAutomation.dll'))
Check (@(Get-DocViewStandProcessFacts -GuiSessionOnly).Count -eq 1) 'A actual current automation driver blocks'
$script:rows=@((Row 'DocView.Presentation.Wpf.exe' $session));$script:rows[0].SessionId=$null
Check (@(Get-DocViewStandProcessFacts -GuiSessionOnly).Count -eq 1) 'A relevant runtime with unknown session blocks'
$script:unavailable=$true
$denied=$false;try{$null=Get-DocViewStandProcessFacts -GuiSessionOnly}catch{$denied=$true}
Check $denied 'A inventory failure remains fail closed'
$denied=$false;try{$null=Get-CompletedDialogStandSnapshot}catch{$denied=$_.Exception.Message -eq 'STAND_INVENTORY_UNREADABLE'}
Check $denied 'B inventory failure remains fail closed'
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
