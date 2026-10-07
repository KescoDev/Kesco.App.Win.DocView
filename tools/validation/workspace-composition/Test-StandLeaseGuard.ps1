<#
.SYNOPSIS
Focused A05-R1 regression of the actual wrapper guard using isolated ports and process doubles.
.DESCRIPTION
Does not acquire the shared stand mutex, enumerate live processes, open GUI/SQL or terminate processes.
Only its fresh artifact directory receives receipts. Tests invoke the same functions as the GUI wrapper.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ArtifactDirectory)
$ErrorActionPreference='Stop'
. "$PSScriptRoot\StandLeaseGuard.ps1"
if((Test-Path -LiteralPath $ArtifactDirectory) -and @(Get-ChildItem -LiteralPath $ArtifactDirectory -Force).Count){throw 'Use fresh empty private artifacts.'}
$null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
$watch=[Diagnostics.Stopwatch]::StartNew();$results=[Collections.Generic.List[object]]::new()
function Check([bool]$condition,[string]$message){if(-not $condition){throw $message}}
function Batch([hashtable]$options){
    $harnessState=@{Held=$true;Abandoned=$false;Before=$false;After=$false;InventoryFails=$false;RunFails=$false;ExitProven=$true;ReleaseFails=$false;ReceiptFails=$false;Runs=0;Releases=0;Inventories=0;Receipt=$null}
    foreach($key in $options.Keys){$harnessState[$key]=$options[$key]}
    $ports=@{
        Cases=@('first','must-not-follow-failure')
        Acquire={ [pscustomobject]@{Held=$harnessState.Held;Abandoned=$harnessState.Abandoned} }.GetNewClosure()
        Release={ $harnessState.Releases++;if($harnessState.ReleaseFails){throw 'ReleaseFailure'} }.GetNewClosure()
        GetLiveProcesses={
            $harnessState.Inventories++;if($harnessState.InventoryFails){throw 'InventoryUnavailable'}
            if(($harnessState.Before -and $harnessState.Runs -eq 0) -or ($harnessState.After -and $harnessState.Runs -gt 0)){
                [pscustomobject]@{Id=123;Name='SyntheticSurvivor';Identifiable=$false}
            }
        }.GetNewClosure()
        RunCase={param($name) $harnessState.Runs++;if($harnessState.RunFails){throw 'OriginalScenarioFailure'};[pscustomobject]@{Success=$true} }.GetNewClosure()
        ProveOwnExit={param($name) [pscustomobject]@{OwnExitProven=$harnessState.ExitProven;Case=$name} }.GetNewClosure()
        WriteReceipt={param($value) $harnessState.Receipt=$value;if($harnessState.ReceiptFails){throw 'ReceiptFailure'} }.GetNewClosure()
    }
    $harnessState.Error=$null
    try{$null=Invoke-DocViewStandLeaseBatch @ports}catch{$harnessState.Error=$_.Exception.Message}
    return $harnessState
}
function Test([string]$name,[scriptblock]$body){& $body;$results.Add([pscustomobject]@{Name=$name;Passed=$true})}
Test 'busy lease prevents inventory/input and never returns an unowned mutex' {
    $s=Batch @{Held=$false};Check ($s.Runs -eq 0 -and $s.Inventories -eq 0 -and $s.Releases -eq 0 -and $s.Error -eq 'StandLeaseBusy' -and -not $s.Receipt.StandReleaseSuccess) 'busy admitted work'
}
Test 'ordinary acquire with survivor refuses work' {
    $s=Batch @{Before=$true};Check ($s.Runs -eq 0 -and $s.Releases -eq 1 -and $s.Error -eq 'StandPreflightSurvivors' -and -not $s.Receipt.StandReleaseSuccess) 'normal acquire bypassed preflight'
}
Test 'abandoned acquire with survivor refuses work' {
    $s=Batch @{Before=$true;Abandoned=$true};Check ($s.Runs -eq 0 -and $s.Error -eq 'StandPreflightSurvivors' -and -not $s.Receipt.StandReleaseSuccess) 'abandoned acquire bypassed preflight'
}
Test 'ordinary retry after abandoned refusal still refuses surviving process' {
    $first=Batch @{Before=$true;Abandoned=$true};$retry=Batch @{Before=$true}
    Check ($first.Releases -eq 1 -and $retry.Releases -eq 1 -and $retry.Runs -eq 0 -and $retry.Error -eq 'StandPreflightSurvivors') 'returned mutex erased blocker'
}
Test 'failed scenario with nonexiting own child preserves first failure and blocks next case' {
    $s=Batch @{RunFails=$true;ExitProven=$false}
    Check ($s.Runs -eq 1 -and $s.Error -eq 'OriginalScenarioFailure' -and $s.Receipt.CleanupFailureType -and -not $s.Receipt.StandReleaseSuccess) 'cleanup erased failure or admitted another case'
}
Test 'unproven exit alone blocks next case and release-success' {
    $s=Batch @{ExitProven=$false};Check ($s.Runs -eq 1 -and $s.Error -eq 'OwnedExitUnproven' -and -not $s.Receipt.StandReleaseSuccess) 'unproven exit accepted'
}
Test 'postflight survivor blocks next case' {
    $s=Batch @{After=$true};Check ($s.Runs -eq 1 -and $s.Error -eq 'StandPostflightSurvivors' -and -not $s.Receipt.StandReleaseSuccess) 'postflight survivor accepted'
}
Test 'unavailable inventory refuses before scenario' {
    $s=Batch @{InventoryFails=$true};Check ($s.Runs -eq 0 -and $s.Error -eq 'InventoryUnavailable' -and -not $s.Receipt.StandReleaseSuccess) 'unavailable inventory treated as empty'
}
Test 'clean batch proves each exit before successful return' {
    $s=Batch @{};Check ($s.Runs -eq 2 -and $s.Releases -eq 1 -and $s.Inventories -eq 6 -and -not $s.Error -and $s.Receipt.OwnExitProofs.Count -eq 2 -and $s.Receipt.StandReleaseSuccess) 'clean batch missing proof'
}
Test 'release failure cannot claim reusable stand' {
    $s=Batch @{ReleaseFails=$true};Check ($s.Error -eq 'ReleaseFailure' -and -not $s.Receipt.MutexReturned -and -not $s.Receipt.StandReleaseSuccess) 'release failure accepted'
}
Test 'receipt failure retains original scenario failure' {
    $s=Batch @{RunFails=$true;ExitProven=$false;ReceiptFails=$true};Check ($s.Error -eq 'OriginalScenarioFailure' -and -not $s.Receipt.StandReleaseSuccess) 'receipt replaced first failure'
}
Test 'actual worker wait adapter treats false finite wait as nonexit' {
    $fake=[pscustomobject]@{Id=123;HasExited=$false;ExitCode=0;Waits=0}
    $fake|Add-Member ScriptMethod WaitForExit {param($milliseconds) if($milliseconds -ne 5000){throw 'wrong deadline'};$this.Waits++;return $false}
    $observed=Get-DocViewOwnedExitObservation $fake 'Decoder'
    Check (-not $observed.Exited -and $null -eq $observed.ExitCode -and $fake.Waits -eq 1) 'false WaitForExit accepted'
}
$identityDirectory=Join-Path $ArtifactDirectory 'fake-identities';$null=New-Item -ItemType Directory -Path $identityDirectory
$fakeIdentity=[pscustomobject]@{Id=123;StartTimeUtcTicks=1;Executable='SyntheticOwned.exe';Kind='Decoder'}
ConvertTo-Json -InputObject @($fakeIdentity)|Set-Content -LiteralPath (Join-Path $identityDirectory 'owned-runtime-identities.json') -Encoding UTF8
$gone={param($identity) [pscustomobject]@{ActualInstanceGone=$true;IdentityKnown=$true}}
function Observations([bool]$proven,[bool]$exited){[pscustomobject]@{OwnExitProven=$proven;Processes=@([pscustomobject]@{Id=123;Kind='Decoder';Exited=$exited;ExitCode=if($exited){0}else{$null}})}|ConvertTo-Json -Depth 4|Set-Content -LiteralPath (Join-Path $identityDirectory 'owned-exit-observations.json') -Encoding UTF8}
Test 'missing worker exit observations cannot prove success' {Check (-not (Test-DocViewOwnedCaseExit $identityDirectory -InspectInstance $gone).OwnExitProven) 'missing observations accepted'}
Test 'false worker wait remains unproven even when later inventory is empty' {Observations $false $false;Check (-not (Test-DocViewOwnedCaseExit $identityDirectory -InspectInstance $gone).OwnExitProven) 'late absence erased wait failure'}
Test 'unknown owned process identity cannot prove success' {Observations $true $true;$unknown={param($identity) [pscustomobject]@{ActualInstanceGone=$true;IdentityKnown=$false}};Check (-not (Test-DocViewOwnedCaseExit $identityDirectory -InspectInstance $unknown).OwnExitProven) 'unknown identity accepted'}
Test 'live actual owned instance cannot prove success' {Observations $true $true;$live={param($identity) [pscustomobject]@{ActualInstanceGone=$false;IdentityKnown=$true}};Check (-not (Test-DocViewOwnedCaseExit $identityDirectory -InspectInstance $live).OwnExitProven) 'live instance accepted'}
Test 'actual absence plus successful worker observations proves owned exit' {Observations $true $true;Check ((Test-DocViewOwnedCaseExit $identityDirectory -InspectInstance $gone).OwnExitProven) 'clean owned proof refused'}
$receipt=[pscustomobject]@{Success=$true;Tests=$results.Count;Passed=$results.Count;NativeExitCode=0;ElapsedSeconds=$watch.Elapsed.TotalSeconds;SourceSha=(git -C "$PSScriptRoot\..\..\.." rev-parse HEAD);Mode='IsolatedPortsNoStandAccess';Cases=@($results.ToArray())}
$receipt|ConvertTo-Json -Depth 6|Set-Content -LiteralPath (Join-Path $ArtifactDirectory 'guard-regression-receipt.json') -Encoding UTF8
$receipt|Select-Object Success,Tests,Passed,NativeExitCode,ElapsedSeconds,SourceSha,Mode
