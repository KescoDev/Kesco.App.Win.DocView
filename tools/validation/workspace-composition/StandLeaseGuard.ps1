<#
.SYNOPSIS
Private validation coordination contracts. No GUI, SQL, process termination or ACL changes live here.
.DESCRIPTION
The same batch function is used by the real wrapper and isolated port-driven regression harness.
Every successful acquire, including a newly created or formerly abandoned mutex, requires fresh process evidence.
Physical mutex return is distinct from a proven reusable stand. All ports are synchronous, finite owner calls.
#>
function Invoke-DocViewStandLeaseBatch {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string[]]$Cases,[Parameter(Mandatory)][scriptblock]$Acquire,
        [Parameter(Mandatory)][scriptblock]$Release,[Parameter(Mandatory)][scriptblock]$GetLiveProcesses,
        [Parameter(Mandatory)][scriptblock]$RunCase,[Parameter(Mandatory)][scriptblock]$ProveOwnExit,
        [Parameter(Mandatory)][scriptblock]$WriteReceipt)
    $held=$false;$firstFailure=$null;$exitFailure=$null;$reusable=$false;$mutexReturned=$false
    $started=0;$proofs=[Collections.Generic.List[object]]::new()
    try{
        $acquisition=& $Acquire;$held=$acquisition.Held -eq $true
        if(-not $held){throw 'StandLeaseBusy'}
        # Abandoned is diagnostic only. Every acquire must prove freedom; a previous refusal cannot erase survivors.
        $live=@(& $GetLiveProcesses);if($live.Count){throw 'StandPreflightSurvivors'}
        foreach($case in $Cases){
            $live=@(& $GetLiveProcesses);if($live.Count){throw 'StandPreflightSurvivors'}
            $started++;$caseFailure=$null;$outcome=$null;$proof=$null
            try{$outcome=& $RunCase $case}catch{$caseFailure=$_}
            try{
                $proof=& $ProveOwnExit $case
                if($null -eq $proof -or $proof.OwnExitProven -ne $true){throw 'OwnedExitUnproven'}
                $live=@(& $GetLiveProcesses);if($live.Count){throw 'StandPostflightSurvivors'}
            }catch{$exitFailure=$_}
            if($proof){$proofs.Add($proof)}
            if($caseFailure){$firstFailure=$caseFailure;throw $caseFailure}
            if($exitFailure){throw $exitFailure}
            if($null -eq $outcome -or $outcome.Success -ne $true){throw 'ScenarioSuccessUnproven'}
        }
        $live=@(& $GetLiveProcesses);if($live.Count){throw 'StandFinalSurvivors'}
        $reusable=$true
    }catch{if(-not $firstFailure){$firstFailure=$_}}
    finally{
        if($held){try{& $Release|Out-Null;$mutexReturned=$true}catch{if(-not $firstFailure){$firstFailure=$_};$reusable=$false}}
        # Even when finally returns the kernel mutex after a failure, no release-success is claimed.
        # The next invocation's unconditional preflight refuses surviving/unknown processes again.
        $receipt=[pscustomobject]@{Acquired=$held;CasesStarted=$started;MutexReturned=$mutexReturned;
            StandReleaseSuccess=$reusable -and -not $firstFailure;OwnExitProofs=@($proofs.ToArray());
            FirstFailureType=if($firstFailure){$firstFailure.Exception.GetType().Name}else{$null};
            CleanupFailureType=if($exitFailure){$exitFailure.Exception.GetType().Name}else{$null}}
        try{& $WriteReceipt $receipt|Out-Null}catch{if(-not $firstFailure){$firstFailure=$_};$reusable=$false;$receipt.StandReleaseSuccess=$false}
    }
    if($firstFailure){throw $firstFailure}
    return $receipt
}

function Get-DocViewStandProcessFacts {
    [CmdletBinding()]
    param([int[]]$ExcludeIds=@($PID),[int]$SessionId=[Diagnostics.Process]::GetCurrentProcess().SessionId,[switch]$GuiSessionOnly)
    # Command lines are used only for classification and never returned, logged or published.
    # Enumeration failures propagate: an unavailable process inventory is not proof of an empty stand.
    foreach($entry in @(Get-CimInstance Win32_Process -OperationTimeoutSec 5 -ErrorAction Stop)){
        if($ExcludeIds -contains [int]$entry.ProcessId){continue}
        if($GuiSessionOnly -and $null -ne $entry.SessionId -and [int]$entry.SessionId -ne $SessionId){continue}
        $runtime=$entry.Name -match '(?i)docview|^testhost\.exe$|^CefSharp\.BrowserSubprocess\.exe$|^sqlcmd\.exe$|^Архив документов\.exe$'
        # Inaccessible generic shells on another desktop are not confirmed stand users.
        # Known stand runtimes/runners still conflict across sessions: SQL/archive are shared.
        # Generic shells cannot establish GUI occupancy; the lease serializes admitted launchers.
        # Shared-resource admission remains conservative about current/unknown-session shells.
        $unknownRunner=-not $GuiSessionOnly -and [string]::IsNullOrWhiteSpace($entry.CommandLine) -and
            ($null -eq $entry.SessionId -or [int]$entry.SessionId -eq $SessionId)
        $runner=$entry.Name -match '^(?i:powershell|pwsh|dotnet)\.exe$' -and
            ($unknownRunner -or $entry.CommandLine -match '(?i)DocView\.Tests|DocView\.UiAutomation|WindowDriver|Invoke-CombinedTests|Invoke-DocViewUiScenario|Test-DocView|tools[\\/]validation[\\/]|(?:Initialize|Prepare|Import)-DocView')
        if($runtime -or $runner){[pscustomobject]@{Id=[int]$entry.ProcessId;Name=[string]$entry.Name;Identifiable=([int]$entry.ProcessId -gt 0 -and $null -ne $entry.CreationDate)}}
    }
}

function Get-DocViewOwnedExitObservation {
    param([Parameter(Mandatory)]$Owned,[Parameter(Mandatory)][string]$Kind)
    # The worker holds this process instance. A false finite wait is evidence of failure, never success.
    $ownedId=$null
    try{
        $ownedId=$Owned.Id;$exited=$Owned.HasExited
        if(-not $exited){$exited=$Owned.WaitForExit(5000) -and $Owned.HasExited}
        return [pscustomobject]@{Kind=$Kind;Id=$ownedId;Exited=$exited;ExitCode=if($exited){$Owned.ExitCode}else{$null}}
    }catch{return [pscustomobject]@{Kind=$Kind;Id=$ownedId;Exited=$false;ExitCode=$null}}
}

function Get-DocViewOwnedIdentityState {
    param([Parameter(Mandatory)]$Identity)
    $lookupErrors=@()
    $candidate=Get-Process -Id ([int]$Identity.Id) -ErrorAction SilentlyContinue -ErrorVariable lookupErrors
    if(@($lookupErrors|Where-Object {$_.FullyQualifiedErrorId -notlike 'NoProcessFoundForGivenId,*'}).Count){
        return [pscustomobject]@{ActualInstanceGone=$false;IdentityKnown=$false}
    }
    if($null -eq $candidate){return [pscustomobject]@{ActualInstanceGone=$true;IdentityKnown=$true}}
    try{
        # A reused PID never grants permission to kill or operate on that unrelated instance.
        $same=$candidate.StartTime.ToUniversalTime().Ticks -eq [long]$Identity.StartTimeUtcTicks -and $candidate.Path -eq $Identity.Executable
        return [pscustomobject]@{ActualInstanceGone=(-not $same -or $candidate.HasExited);IdentityKnown=$true}
    }catch{return [pscustomobject]@{ActualInstanceGone=$false;IdentityKnown=$false}}finally{$candidate.Dispose()}
}

function Test-DocViewOwnedCaseExit {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$CaseDirectory,[scriptblock]$InspectInstance={param($identity) Get-DocViewOwnedIdentityState $identity})
    $manifestPath=Join-Path $CaseDirectory 'owned-runtime-identities.json'
    if(-not (Test-Path -LiteralPath $manifestPath -PathType Leaf)){return [pscustomobject]@{OwnExitProven=$false;Reason='OwnedIdentityManifestMissing'}}
    # Windows PowerShell emits a JSON array as one pipeline item. Normalize the
    # assigned value so every retained process is checked rather than nesting it.
    $identities=Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8|ConvertFrom-Json
    $identities=@($identities)
    if(-not $identities.Count){return [pscustomobject]@{OwnExitProven=$false;Reason='OwnedIdentityManifestEmpty'}}
    $observationsPath=Join-Path $CaseDirectory 'owned-exit-observations.json'
    if(-not (Test-Path -LiteralPath $observationsPath -PathType Leaf)){return [pscustomobject]@{OwnExitProven=$false;Reason='OwnedExitObservationsMissing'}}
    $observations=Get-Content -LiteralPath $observationsPath -Raw -Encoding UTF8|ConvertFrom-Json
    $states=[Collections.Generic.List[object]]::new();$proven=$observations.OwnExitProven -eq $true
    foreach($identity in $identities){
        if([int]$identity.Id -le 0 -or [long]$identity.StartTimeUtcTicks -le 0 -or -not $identity.Executable){$proven=$false;continue}
        $actual=& $InspectInstance $identity
        $gone=$actual.ActualInstanceGone -eq $true;$known=$actual.IdentityKnown -eq $true
        $observed=@($observations.Processes|Where-Object {$_.Id -eq $identity.Id -and $_.Kind -eq $identity.Kind})
        if(-not $known -or -not $gone -or -not $observed.Count -or @($observed|Where-Object {$_.Exited -ne $true}).Count){$proven=$false}
        $states.Add([pscustomobject]@{Kind=$identity.Kind;Id=[int]$identity.Id;ActualInstanceGone=$gone;IdentityKnown=$known})
    }
    [pscustomobject]@{OwnExitProven=$proven;ProcessStates=@($states.ToArray());Reason=if($proven){'ActualInstancesAbsent'}else{'OwnedExitUnproven'}}
}
