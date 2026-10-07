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
foreach($runnerName in @('powershell.exe','pwsh.exe','dotnet.exe','cmd.exe')){
    $script:rows=@((Row $runnerName ($session+1)))
    Check (@(Get-DocViewStandProcessFacts).Count -eq 0) ('A foreign empty CommandLine ignored: '+$runnerName)
    Check (@(Get-DocViewStandProcessFacts -GuiSessionOnly).Count -eq 0) ('A legacy GUI flag keeps foreign empty CommandLine ignored: '+$runnerName)
    Check ((Get-CompletedDialogStandSnapshot).Rows.Count -eq 0) ('B foreign empty CommandLine ignored: '+$runnerName)
    $script:rows=@((Row $runnerName $session))
    Check (@(Get-DocViewStandProcessFacts).Count -eq 1) ('A current empty CommandLine refuses admission: '+$runnerName)
    Check (@(Get-DocViewStandProcessFacts -GuiSessionOnly).Count -eq 1) ('A legacy GUI flag still refuses current empty CommandLine: '+$runnerName)
    $denied=$false;try{$null=Get-CompletedDialogStandSnapshot}catch{$denied=$_.Exception.Data['Category'] -eq 'RUNNER_COMMAND_LINE_UNREADABLE'}
    Check $denied ('B current empty CommandLine refuses admission: '+$runnerName)
}
# Throwing metadata getters prove that filtering precedes both classification and CommandLine access.
$foreign=[pscustomobject]@{SessionId=$session+1}
$foreign|Add-Member -MemberType ScriptProperty -Name Name -Value {throw 'ForeignNameMustNotBeRead'}
$foreign|Add-Member -MemberType ScriptProperty -Name CommandLine -Value {throw 'ForeignCommandLineMustNotBeRead'}
$script:rows=@($foreign)
Check (@(Get-DocViewStandProcessFacts).Count -eq 0) 'A filters foreign session before reading any runner metadata'
Check ((Get-CompletedDialogStandSnapshot).Rows.Count -eq 0) 'B filters foreign session before reading any runner metadata'
foreach($fixture in @((Row 'DocView.Presentation.Wpf.exe' ($session+1)),(Row 'dotnet.exe' ($session+1) 'dotnet test DocView.Tests'))){
    $script:rows=@($fixture)
    Check (@(Get-DocViewStandProcessFacts).Count -eq 0) ('A independent foreign runtime ignored: '+$fixture.Name)
    Check ((Get-CompletedDialogStandSnapshot).Rows.Count -eq 0) ('B independent foreign runtime ignored: '+$fixture.Name)
}
$script:rows=@((Row 'DocView.Presentation.Wpf.exe' $session))
Check (@(Get-DocViewStandProcessFacts).Count -eq 1) 'A current GUI runtime blocks'
Check ((Get-CompletedDialogStandSnapshot).Rows[0].Kind -eq 'StandProcess') 'B current GUI runtime blocks'
$script:rows=@((Row 'powershell.exe' $session));$script:rows[0].SessionId=$null
Check (@(Get-DocViewStandProcessFacts).Count -eq 1) 'A unknown session remains fail closed'
$denied=$false;try{$null=Get-CompletedDialogStandSnapshot}catch{$denied=$_.Exception.Data['Category'] -eq 'RUNNER_COMMAND_LINE_UNREADABLE'}
Check $denied 'B unknown session remains fail closed'
$script:rows=@((Row 'dotnet.exe' $session 'dotnet DocView.UiAutomation.dll'))
Check (@(Get-DocViewStandProcessFacts).Count -eq 1) 'A actual current automation driver blocks'
$script:rows=@((Row 'DocView.Presentation.Wpf.exe' $session));$script:rows[0].SessionId=$null
Check (@(Get-DocViewStandProcessFacts).Count -eq 1) 'A relevant runtime with unknown session blocks'
$script:unavailable=$true
$denied=$false;try{$null=Get-DocViewStandProcessFacts}catch{$denied=$true}
Check $denied 'A inventory failure remains fail closed'
$denied=$false;try{$null=Get-CompletedDialogStandSnapshot}catch{$denied=$_.Exception.Message -eq 'STAND_INVENTORY_UNREADABLE'}
Check $denied 'B inventory failure remains fail closed'
foreach($wrapper in @('post-merge/Invoke-PostMergeStandCase.ps1','post-merge/Test-NativeTextReachability.ps1','post-merge/Test-DocumentShutdown.ps1','workspace-composition/Test-WorkspaceComposition.ps1','ui-parity/Test-CompletedDialogs.ps1','ui-parity/Test-CompletedDialogs-Adaptation.ps1','search-workflow/Test-SearchWorkflow.ps1','search-workflow/Test-SearchOwnerCorrections.ps1','search-workflow/Test-SearchNeighborReadiness.ps1')){
    $tokens=$null;$errors=$null
    $ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $Repository ('tools/validation/'+$wrapper)),[ref]$tokens,[ref]$errors)
    Check ($errors.Count -eq 0) ('wrapper syntax: '+$wrapper)
    $literals=@($ast.FindAll({param($node) $node -is [Management.Automation.Language.StringConstantExpressionAst]},$true)|ForEach-Object Value)
    Check ('Local\DocView.AgentAB.StandLease' -in $literals -and 'Global\DocView.AgentAB.StandLease' -notin $literals) ('session-local lease: '+$wrapper)
}
# Exercise the nested image runner's actual occupancy expression, without launching UI.
$tokens=$null;$errors=$null
$imageAst=[Management.Automation.Language.Parser]::ParseFile((Join-Path $Repository 'tools/validation/image-workflow/Test-DocViewImageWorkflow.ps1'),[ref]$tokens,[ref]$errors)
Check ($errors.Count -eq 0) 'image runner syntax'
$occupancy=$imageAst.Find({param($node) $node -is [Management.Automation.Language.IfStatementAst] -and $node.Clauses[0].Item1.Extent.Text -like '*Get-Process DocView.Presentation.Wpf,testhost*'},$true)
Check ($null -ne $occupancy) 'image runner occupancy guard found'
$condition=[scriptblock]::Create($occupancy.Clauses[0].Item1.Extent.Text)
function Get-Process {param($Name,$ErrorAction) $script:imageProcesses}
$script:imageProcesses=@([pscustomobject]@{SessionId=$session+1})
Check (-not (& $condition)) 'image runner ignores foreign GUI process'
$script:imageProcesses=@([pscustomobject]@{SessionId=$session})
Check ([bool](& $condition)) 'image runner refuses current GUI process'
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
