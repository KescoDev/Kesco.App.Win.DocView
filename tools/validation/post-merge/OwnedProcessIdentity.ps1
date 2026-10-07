<#
.SYNOPSIS
Retained minimum-access identities and whole-tree proof for an admitted validation launcher.
.DESCRIPTION
The launcher waits at an admission file before executing tools. A private non-breakaway
job owns all descendants before they start; zero active processes proves whole-tree exit.
Identity failures remain failures. A retained subset cannot release the stand.
All waits and pipe drains are finite; only this private job is eligible for forced cleanup.
#>
if(-not ('DocViewValidation.OwnedProcessScope' -as [type])){Add-Type -Path (Join-Path $PSScriptRoot 'OwnedProcessScope.cs')}
function Wait-DocViewPipeDrain {
    param([Parameter(Mandatory)][Threading.Tasks.Task[]]$Tasks,[ValidateRange(1,5000)][int]$TimeoutMilliseconds=5000)
    [Threading.Tasks.Task]::WaitAll($Tasks,$TimeoutMilliseconds)
}
function Invoke-DocViewOwnedUiScenario {
    param([Parameter(Mandatory)][string]$ScriptPath,[Parameter(Mandatory)][string]$ArtifactDirectory,
        [int]$TimeoutSeconds=600,[int]$StepTimeoutSeconds=65)
    # The existing UI supervisor requires an empty scenario directory on entry.
    $outer=$ArtifactDirectory+'-supervisor'
    $null=New-Item -ItemType Directory -Path $outer -Force
    $admission=Join-Path $outer 'admitted'
    $worker=Join-Path $PSScriptRoot 'Invoke-AdmittedUiScenario.ps1'
    foreach($path in @($worker,$admission,$ScriptPath,$ArtifactDirectory)){if($path.Contains('"')){throw 'Literal launcher paths required'}}
    $arguments='-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "'+$worker+'" -AdmissionFile "'+$admission+'" -ScriptPath "'+$ScriptPath+'" -ArtifactDirectory "'+$ArtifactDirectory+'" -TimeoutSeconds '+$TimeoutSeconds+' -StepTimeoutSeconds '+$StepTimeoutSeconds
    $start=[Diagnostics.ProcessStartInfo]::new((Join-Path $PSHOME 'powershell.exe'),$arguments)
    $start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
    Invoke-DocViewOwnedProcess -StartInfo $start -ArtifactDirectory $outer -AdmissionFile $admission -DeadlineSeconds ($TimeoutSeconds+30)
}
function Invoke-DocViewOwnedProcess {
    [CmdletBinding()]
    param([Parameter(Mandatory)][Diagnostics.ProcessStartInfo]$StartInfo,
        [Parameter(Mandatory)][string]$ArtifactDirectory,[Parameter(Mandatory)][string]$AdmissionFile,
        [ValidateRange(1,3600)][int]$DeadlineSeconds=720,
        [scriptblock]$Retain={param($processId) [DocViewValidation.RetainedProcess]::new($processId)})
    $job=[DocViewValidation.OwnedProcessScope]::new()
    $owned=[Collections.Generic.List[object]]::new()
    $identities=[Collections.Generic.List[object]]::new()
    $observations=[Collections.Generic.List[object]]::new()
    $departed=[Collections.Generic.List[object]]::new()
    $launcher=$null;$stdout=$null;$stderr=$null;$failure=$null;$forced=$false;$normal=$false;$nativeExit=$null
    $treeProven=$false;$pipesDrained=$false;$retainedProven=$false;$admitted=$false
    $watch=[Diagnostics.Stopwatch]::StartNew();$heartbeat=0
    function Capture-Members {
        foreach($processId in $job.Members()){
            if(@($owned | Where-Object {$_.Id -eq $processId -and -not $_.HasExited}).Count){continue}
            $instance=$null
            try{
                $instance=& $Retain $processId
                # A reused PID grants no ownership: verify membership of the retained handle.
                if(-not $job.Contains($instance)){$instance.Dispose();continue}
                if(-not $instance.IdentityKnown){
                    if(-not $instance.HasExited){throw 'Live unreadable retained process'}
                    $departed.Add([pscustomobject]@{Id=$processId;IdentityRetained=$false;Reason='RetainedHandleSignaledAfterIdentityFailure';
                        ActualExited=$true;Api=$instance.FailedApi;NativeErrorCode=$instance.IdentityErrorCode;RequestedAccess=[DocViewValidation.RetainedProcess]::Access})
                    $instance.Dispose();continue
                }
                if($owned.Count -ge 4096){throw 'Retained process bound exceeded'}
                $owned.Add($instance)
                $identities.Add([pscustomobject]@{Id=$instance.Id;StartTimeUtcTicks=$instance.StartTimeUtcTicks;Executable=$instance.Executable;Kind=if($instance.Id -eq $launcher.Id){'Launcher'}else{'Descendant'}})
            }catch{
                if($instance){$instance.Dispose()}
                $native=$_.Exception
                while($native.InnerException){$native=$native.InnerException}
                if($native -is [ComponentModel.Win32Exception] -and $native.NativeErrorCode -eq 87 -and $processId -notin $job.Members()){
                    # No per-instance exit claim: aggregate job accounting must still reach zero.
                    $departed.Add([pscustomobject]@{Id=$processId;IdentityRetained=$false;Reason='DepartedBeforeOpen';ActualExited=$null})
                    continue
                }
                Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'identity-read-failure.json') ([pscustomobject]@{
                    Id=$processId;FailureType=$native.GetType().Name;NativeErrorCode=if($native -is [ComponentModel.Win32Exception]){$native.NativeErrorCode}else{$null};
                    Api=$native.Data['Api'];RequestedAccess=$native.Data['RequestedAccess'];ActualExited=$null;JobOwned=$true})
                throw
            }
        }
        Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'owned-runtime-identities.json') @($identities.ToArray())
    }
    try{
        if(Test-Path -LiteralPath $AdmissionFile){throw 'Admission file must be fresh'}
        $launcher=[Diagnostics.Process]::Start($StartInfo);$null=$launcher.Handle
        $stdout=$launcher.StandardOutput.ReadToEndAsync();$stderr=$launcher.StandardError.ReadToEndAsync()
        $job.Admit($launcher);$admitted=$true
        Capture-Members
        [IO.File]::WriteAllText($AdmissionFile,'admitted')
        while($true){
            Capture-Members
            if($launcher.WaitForExit(100)){
                if($job.ActiveCount -eq 0){$normal=$true;$nativeExit=$launcher.ExitCode;break}
                Start-Sleep -Milliseconds 100
            }
            if($watch.Elapsed.TotalSeconds -ge $DeadlineSeconds){throw 'Owned tree overall deadline exceeded'}
            if($watch.Elapsed.TotalSeconds -ge $heartbeat+30){$heartbeat=[int]$watch.Elapsed.TotalSeconds;Write-Host ('Owned scenario running '+$heartbeat+'s')}
        }
    }catch{$failure=$_}
    finally{
        try{
            if($job.ActiveCount -gt 0){$forced=$true;$job.Terminate()}
            if($launcher -and -not $admitted -and -not $launcher.HasExited){$forced=$true;$launcher.Kill()}
            $cleanup=[Diagnostics.Stopwatch]::StartNew()
            while($job.ActiveCount -gt 0 -and $cleanup.Elapsed.TotalSeconds -lt 10){Start-Sleep -Milliseconds 50}
            $treeProven=$admitted -and $job.ActiveCount -eq 0
            foreach($instance in $owned){
                $remaining=[math]::Max(0,10000-[int]$cleanup.ElapsedMilliseconds)
                $exited=$instance.Wait($remaining)
                $identity=@($identities|Where-Object {$_.Id -eq $instance.Id -and $_.StartTimeUtcTicks -eq $instance.StartTimeUtcTicks})[0]
                $observations.Add([pscustomobject]@{Id=$instance.Id;StartTimeUtcTicks=$instance.StartTimeUtcTicks;Kind=$identity.Kind;Exited=$exited;ExitCode=if($exited){$instance.ExitCode}else{$null}})
            }
            $retainedProven=$observations.Count -gt 0 -and @($observations|Where-Object {-not $_.Exited}).Count -eq 0
            if($stdout -and $stderr){
                $pipesDrained=Wait-DocViewPipeDrain -Tasks @($stdout,$stderr)
                if($pipesDrained){
                    [IO.File]::WriteAllText((Join-Path $ArtifactDirectory 'launcher.stdout.txt'),$stdout.GetAwaiter().GetResult())
                    [IO.File]::WriteAllText((Join-Path $ArtifactDirectory 'launcher.stderr.txt'),$stderr.GetAwaiter().GetResult())
                }
            }
        }catch{if(-not $failure){$failure=$_}}
        finally{
            Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'owned-exit-observations.json') ([pscustomobject]@{
                OwnExitProven=$retainedProven -and $treeProven -and $pipesDrained -and -not $failure;
                WholeTreeProven=$treeProven;RetainedSubsetProven=$retainedProven;PipesDrained=$pipesDrained;ForcedCleanup=$forced;
                IdentityComplete=(-not $failure);Processes=@($observations.ToArray());UnretainedDepartures=@($departed.ToArray())})
            foreach($instance in $owned){$instance.Dispose()}
            if($launcher){$launcher.Dispose()};$job.Dispose()
        }
    }
    $outcome=[pscustomobject]@{Success=$normal -and $nativeExit -eq 0 -and -not $forced -and -not $failure -and $retainedProven -and $treeProven -and $pipesDrained;
        NativeExitCode=$nativeExit;NormalExit=$normal;ForcedCleanup=$forced;DeadlineSeconds=$DeadlineSeconds;
        WholeTreeProven=$treeProven;RetainedSubsetProven=$retainedProven;PipesDrained=$pipesDrained;ObservedOwnProcesses=$observations.Count;
        FailureType=if($failure){$failure.Exception.GetType().Name}else{$null}}
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'harness-result.json') $outcome
    if($failure){throw $failure}
    if(-not $outcome.Success){throw 'Owned process scenario did not finish normally'}
    $outcome
}
