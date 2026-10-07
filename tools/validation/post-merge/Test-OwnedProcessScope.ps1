<#
.SYNOPSIS
Native bounded job/identity regression with private process fixtures; no shared stand, GUI, SQL or ACL changes.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ArtifactDirectory)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot '../../Write-DocViewUiScenarioState.ps1')
. (Join-Path $PSScriptRoot 'OwnedProcessIdentity.ps1')
. (Join-Path $PSScriptRoot '../workspace-composition/StandLeaseGuard.ps1')
if(Test-Path -LiteralPath $ArtifactDirectory){throw 'Fresh artifacts required'}
$null=New-Item -ItemType Directory -Path $ArtifactDirectory
$worker=Join-Path $ArtifactDirectory 'worker.ps1'
$workerText=@'
param($Admission,$Mode)
$w=[Diagnostics.Stopwatch]::StartNew()
while(-not [IO.File]::Exists($Admission)){if($w.Elapsed.TotalSeconds -gt 10){exit 3};Start-Sleep -Milliseconds 10}
if($Mode -eq 'Fast'){exit 0}
if($Mode -eq 'Churn'){
    for($index=0;$index -lt 100;$index++){
        $info=[Diagnostics.ProcessStartInfo]::new('cmd.exe','/c exit 0');$info.UseShellExecute=$false;$info.CreateNoWindow=$true
        $child=[Diagnostics.Process]::Start($info);$child.Dispose()
    }
    exit 0
}
if($Mode -eq 'Denied'){Start-Sleep -Seconds 20;exit 0}
$seconds=if($Mode -eq 'Deadline'){20}else{2}
foreach($duration in @(0,$seconds)){
    $info=[Diagnostics.ProcessStartInfo]::new((Join-Path $PSHOME 'powershell.exe'),('-NoProfile -NonInteractive -Command "Start-Sleep -Seconds '+$duration+';exit 0"'))
    $info.UseShellExecute=$false;$info.CreateNoWindow=$true
    $child=[Diagnostics.Process]::Start($info);$child.Dispose()
}
# The parent deliberately exits before either child has been discovered by the external observer.
exit 0
'@
[IO.File]::WriteAllText($worker,$workerText)
$results=[Collections.Generic.List[object]]::new()
function Check([bool]$condition,[string]$name){if(-not $condition){throw $name}}
function Run([string]$mode,[int]$deadline=10,[scriptblock]$retain={param($processId) [DocViewValidation.RetainedProcess]::new($processId)}){
    $directory=Join-Path $ArtifactDirectory $mode;$null=New-Item -ItemType Directory -Path $directory
    $admission=Join-Path $directory 'admit'
    $info=[Diagnostics.ProcessStartInfo]::new((Join-Path $PSHOME 'powershell.exe'),('-NoProfile -NonInteractive -File "'+$worker+'" "'+$admission+'" '+$mode))
    $info.UseShellExecute=$false;$info.CreateNoWindow=$true;$info.RedirectStandardOutput=$true;$info.RedirectStandardError=$true
    $watch=[Diagnostics.Stopwatch]::StartNew();$failure=$null
    try{$null=Invoke-DocViewOwnedProcess -StartInfo $info -ArtifactDirectory $directory -AdmissionFile $admission -DeadlineSeconds $deadline -Retain $retain}catch{$failure=$_.Exception.GetType().Name}
    $record=Get-Content -Raw (Join-Path $directory 'harness-result.json')|ConvertFrom-Json
    [pscustomobject]@{Outcome=$record;Failure=$failure;Milliseconds=$watch.ElapsedMilliseconds;Directory=$directory}
}
$fast=Run 'Fast'
Check ($fast.Outcome.Success -and $fast.Outcome.WholeTreeProven -and $fast.Outcome.PipesDrained) 'Fast retained launcher did not exit normally'
$results.Add([pscustomobject]@{Case='fast-launcher';Passed=$true})
$churn=Run 'Churn'
Check ($churn.Outcome.Success -and $churn.Outcome.WholeTreeProven) 'Fast child churn did not prove whole tree'
$results.Add([pscustomobject]@{Case='one-hundred-native-fast-children';Passed=$true})
$orphans=Run 'Orphans'
Check ($orphans.Outcome.Success -and $orphans.Outcome.WholeTreeProven -and $orphans.Milliseconds -ge 2000 -and $orphans.Outcome.PipesDrained) 'Surviving second child or inherited pipes accepted early'
$results.Add([pscustomobject]@{Case='parent-exits-before-discovery-second-child-and-pipes';Passed=$true})
$deadline=Run 'Deadline' 2
Check ($deadline.Failure -and -not $deadline.Outcome.Success -and $deadline.Outcome.ForcedCleanup -and $deadline.Outcome.WholeTreeProven -and $deadline.Milliseconds -lt 18000) 'Deadline cleanup is not finite or was accepted as success'
$results.Add([pscustomobject]@{Case='whole-tree-deadline-cleanup-not-pass';Passed=$true})
$denied=Run 'Denied' 10 {
    param($processId)
    # A real live owned launcher with a deterministic native identity-port failure, without editing its DACL.
    $failure=[ComponentModel.Win32Exception]::new(5);$failure.Data['Api']='OpenProcess';$failure.Data['RequestedAccess']=[DocViewValidation.RetainedProcess]::Access
    throw $failure
}
$denial=Get-Content -Raw (Join-Path $denied.Directory 'identity-read-failure.json')|ConvertFrom-Json
$exit=Get-Content -Raw (Join-Path $denied.Directory 'owned-exit-observations.json')|ConvertFrom-Json
Check ($denied.Failure -and -not $denied.Outcome.Success -and -not $exit.OwnExitProven -and $denial.NativeErrorCode -eq 5 -and $denial.Api -eq 'OpenProcess' -and $denial.RequestedAccess -eq 1052672 -and $null -eq $denial.ActualExited) 'Unreadable live ownership was suppressed'
$results.Add([pscustomobject]@{Case='injected-access-denied-real-live-owned-process';Passed=$true})
$scope=[DocViewValidation.OwnedProcessScope]::new();$foreign=[DocViewValidation.RetainedProcess]::new($PID)
try{Check (-not $scope.Contains($foreign) -and $scope.ActiveCount -eq 0 -and -not $foreign.HasExited) 'Foreign/reused instance acquired job ownership'}finally{$foreign.Dispose();$scope.Dispose()}
$results.Add([pscustomobject]@{Case='foreign-retained-handle-never-owned';Passed=$true})
foreach($expected in @(0,7)){
    $info=[Diagnostics.ProcessStartInfo]::new('cmd.exe',('/c exit '+$expected));$info.UseShellExecute=$false;$info.CreateNoWindow=$true
    $native=[Diagnostics.Process]::Start($info)
    try{$null=$native.Handle;Check ($native.WaitForExit(5000) -and [DocViewValidation.FrameworkProcessExit]::Read($native) -eq $expected) 'Retained native exit code differs'}finally{$native.Dispose()}
    $results.Add([pscustomobject]@{Case=('retained-framework-native-exit-'+$expected);Passed=$true})
}
$self=[Diagnostics.Process]::GetCurrentProcess()
try{$refused=$false;try{$null=[DocViewValidation.FrameworkProcessExit]::Read($self)}catch{$refused=$true};Check $refused 'Live Framework handle was accepted as exited'}finally{$self.Dispose()}
$results.Add([pscustomobject]@{Case='retained-framework-live-exit-refused';Passed=$true})
$pending=[Threading.Tasks.TaskCompletionSource[int]]::new()
$watch=[Diagnostics.Stopwatch]::StartNew()
Check (-not (Wait-DocViewPipeDrain -Tasks @($pending.Task) -TimeoutMilliseconds 100) -and $watch.ElapsedMilliseconds -lt 2000) 'Unfinished redirected pipe drain is unbounded'
$pending.SetResult(0)
$results.Add([pscustomobject]@{Case='unknown-pipe-owner-finite-drain';Passed=$true})
# The same lease batch refuses a failed tree even when physical cleanup returns all job processes.
$receipt=$null
try{Invoke-DocViewStandLeaseBatch -Cases @('Denied') -Acquire {[pscustomobject]@{Held=$true}} -Release {} -GetLiveProcesses {} -RunCase {[pscustomobject]@{Success=$true}} -ProveOwnExit {[pscustomobject]@{OwnExitProven=$false}} -WriteReceipt {param($value) $script:receipt=$value}|Out-Null}catch{}
Check ($receipt -and -not $receipt.StandReleaseSuccess) 'Unknown tree released stand successfully'
$results.Add([pscustomobject]@{Case='failed-tree-denies-release';Passed=$true})
Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$true;Cases=@($results.ToArray());Gui=$false;Sql=$false;AclChanged=$false})
[pscustomobject]@{Success=$true;Passed=$results.Count}
