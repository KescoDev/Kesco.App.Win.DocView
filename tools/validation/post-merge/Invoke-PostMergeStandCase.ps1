<#
.SYNOPSIS
Finite external lease and owned-process harness for post-merge SQL/GUI runners.
.DESCRIPTION
Exact product merge only, with the separately recorded authorized validation guard overlay.
Fresh fail-closed inventory after acquire; actual retained process instances include launcher
and observed descendants. No ACL/product/fixture setup changes.
Read-only fixture admission precedes SQL tests. Artifacts and raw diagnostics stay in TEMP.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Repository,[Parameter(Mandatory)][string]$ArtifactDirectory,
    [ValidateSet('FullTests','CombinedGui','ImageFullLocal','ImageFullUnc','ImageLostSave','ImageLostDelete','ProcessChurn')][string]$Case='FullTests',
    [switch]$ScenarioWorker)
$ErrorActionPreference='Stop'
$repositoryRoot=[IO.Path]::GetFullPath($Repository)
$artifact=[IO.Path]::GetFullPath($ArtifactDirectory)
if((git -C $repositoryRoot rev-parse HEAD) -ne '00a1dec5a33d4965c636c0ff0abdc625ad71341b'){throw 'Exact MERGE-VAL-02 source required'}
if(-not $artifact.StartsWith([IO.Path]::GetTempPath(),[StringComparison]::OrdinalIgnoreCase) -or $artifact.Contains('"') -or $repositoryRoot.Contains('"')){throw 'Private TEMP and literal paths required'}
$null=New-Item -ItemType Directory -Path $artifact -Force
$tools=Join-Path $repositoryRoot 'tools'
. (Join-Path $tools 'Write-DocViewUiScenarioState.ps1')
. (Join-Path $tools 'validation/workspace-composition/StandLeaseGuard.ps1')
. (Join-Path $PSScriptRoot 'OwnedProcessIdentity.ps1')
if($ScenarioWorker){
    try{
        if($Case -eq 'ProcessChurn'){
            $children=[Collections.Generic.List[Diagnostics.Process]]::new()
            try{
                for($batch=0;$batch -lt 3;$batch++){
                    for($index=0;$index -lt 12;$index++){
                        $childInfo=[Diagnostics.ProcessStartInfo]::new((Join-Path $PSHOME 'powershell.exe'),'-NoProfile -NonInteractive -Command "Start-Sleep -Milliseconds 250; exit 0"')
                        $childInfo.UseShellExecute=$false;$childInfo.CreateNoWindow=$true
                        $child=[Diagnostics.Process]::Start($childInfo);$null=$child.Handle;$children.Add($child)
                    }
                    foreach($child in $children){if(-not $child.WaitForExit(10000) -or $child.ExitCode -ne 0){throw 'Churn child did not exit normally'}}
                }
                Write-DocViewScenarioJson (Join-Path $artifact 'process-churn-result.json') ([pscustomobject]@{Success=$true;Children=$children.Count;NormalExit=$true})
            }finally{foreach($child in $children){if(-not $child.HasExited){$child.Kill();$null=$child.WaitForExit(5000)};$child.Dispose()}}
        }elseif($Case -eq 'FullTests'){
            & (Join-Path $tools 'validation/combined/Invoke-CombinedTests.ps1') -ArtifactDirectory $artifact -RunName mval02-full -DeadlineSeconds 1860
        }elseif($Case -eq 'CombinedGui'){
            & (Join-Path $tools 'validation/combined/Invoke-CombinedGui.ps1') -ArtifactDirectory $artifact -Only @('ui-self-test','shell','archive-sql','archive-sql-notifications','NativeContent','EditorConflict','SaveRecovery')
        }else{
            $mode=if($Case -eq 'ImageLostSave'){'LostSave'}elseif($Case -eq 'ImageLostDelete'){'LostDelete'}else{'Full'}
            $imageResult=& (Join-Path $tools 'validation/image-workflow/Test-DocViewImageWorkflow.ps1') -ArtifactDirectory (Join-Path $artifact 'scenario') -Case $mode -Unc:($Case -eq 'ImageFullUnc')
            $imageResult
            $record=Get-Content -LiteralPath (Join-Path $artifact 'scenario/result.json') -Raw -Encoding UTF8|ConvertFrom-Json
            if($record.Success -ne $true -or $record.NativeExitCode -ne 0){throw 'Image success and native exit unproven'}
        }
        if($LASTEXITCODE -ne 0){throw 'Existing runner reported nonzero exit'}
        exit 0
    }catch{
        Write-DocViewScenarioJson (Join-Path $artifact 'harness-worker-failure.json') ([pscustomobject]@{FailureType=$_.Exception.GetType().Name;Case=$Case})
        exit 1
    }
}
function Read-SyntheticStand{
    Add-Type -AssemblyName System.Data
    $connection=[Data.SqlClient.SqlConnection]::new('Server=localhost;Database=Документы;Integrated Security=true;Encrypt=true;TrustServerCertificate=true;Connect Timeout=5')
    try{
        $connection.Open();$command=$connection.CreateCommand();$command.CommandTimeout=10
        $command.CommandText=@'
SELECT
 CASE WHEN CAST(SERVERPROPERTY('Edition') AS nvarchar(128)) LIKE '%Developer%'
 AND (SELECT COUNT(*) FROM dbo.Документы)=140
 AND NOT EXISTS(SELECT 1 FROM dbo.Документы WHERE Описание NOT LIKE N'DOCVIEW-TEST-v1:%')
 AND EXISTS(SELECT 1 FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID() AND Login='docview.test.operator' AND Примечания=N'DOCVIEW-TEST-v1')
 AND NOT EXISTS(SELECT 1 FROM dbo.РегистрацияРассылки) THEN 1 ELSE 0 END;
'@
        $valid=[int]$command.ExecuteScalar() -eq 1
        if(-not $valid){throw 'Existing synthetic SQL fixture unavailable'}
        $source='C:\docView_migration\TestArchive\v1\0000\00000001.pdf'
        [pscustomobject]@{SqlSyntheticGuard=$true;OriginalPdfSha256=(Get-FileHash -LiteralPath $source).Hash;SetupRun=$false;SchemaChecksRun=$false;Utc=[DateTime]::UtcNow.ToString('o')}
    }finally{$connection.Dispose()}
}
$imageCase=$Case -like 'Image*'
$mutex=[Threading.Mutex]::new($false,$(if($imageCase){'Local\DocView.AgentAB.StandLease'}else{'Global\DocView.AgentAB.StandLease'}))
$desktopMutex=if($Case -eq 'CombinedGui'){[Threading.Mutex]::new($false,'Local\DocView.AgentAB.StandLease')}else{$null}
$inventories=[Collections.Generic.List[object]]::new()
$scriptPath=$PSCommandPath
try{
    $acquire={
        $held=$false
        try{$held=$mutex.WaitOne(0)}catch [Threading.AbandonedMutexException]{$held=$true}
        if($held -and $desktopMutex){
            try{$desktopHeld=$desktopMutex.WaitOne(0)}catch [Threading.AbandonedMutexException]{$desktopHeld=$true}
            catch{$mutex.ReleaseMutex();throw}
            if(-not $desktopHeld){$mutex.ReleaseMutex();$held=$false}
        }
        [pscustomobject]@{Held=$held}
    }
    $inventory={$facts=@(Get-DocViewStandProcessFacts -GuiSessionOnly:($Case -like 'Image*'));$inventories.Add([pscustomobject]@{Utc=[DateTime]::UtcNow.ToString('o');RelevantProcesses=$facts});Write-DocViewScenarioJson (Join-Path $artifact 'process-inventory.json') @($inventories.ToArray());$facts}
    $run={param($name)
        $caseDirectory=Join-Path $artifact $name
        $null=New-Item -ItemType Directory -Path $caseDirectory -Force
        $sqlCase=$name -in @('FullTests','CombinedGui')
        $before=$null
        if($sqlCase){$before=Read-SyntheticStand;Write-DocViewScenarioJson (Join-Path $caseDirectory 'stand-before.json') $before}
        $owned=[Collections.Generic.List[Diagnostics.Process]]::new()
        $identities=[Collections.Generic.List[object]]::new()
        $observations=[Collections.Generic.List[object]]::new()
        $transientExits=[Collections.Generic.List[object]]::new()
        function Register([Diagnostics.Process]$instance,[string]$kind,$snapshot=$null){
            # Typed getters preserve native getter failures instead of PowerShell's null adaptation.
            $owned.Add($instance)
            try{
                if(-not $snapshot){$snapshot=[DocViewValidation.OwnedProcessIdentity]::Read($instance)}
                $identities.Add([pscustomobject]@{Id=$snapshot.Id;StartTimeUtcTicks=$snapshot.StartTimeUtcTicks;Executable=$snapshot.Executable;Kind=$kind})
            }catch{
                if(-not $instance.PSBase.HasExited){throw}
                $transientExits.Add([pscustomobject]@{Id=$instance.Id;Kind=$kind;ActualExited=$true;Reason='ExitedBeforeIdentityCapture'})
                $null=$owned.Remove($instance);$instance.Dispose()
                Write-DocViewScenarioJson (Join-Path $caseDirectory 'transient-child-exits.json') @($transientExits.ToArray())
                return
            }
            Write-DocViewScenarioJson (Join-Path $caseDirectory 'owned-runtime-identities.json') @($identities.ToArray())
        }
        function Observe-Descendants{
            $rows=@(Get-CimInstance Win32_Process -Property ProcessId,ParentProcessId,CreationDate -OperationTimeoutSec 5 -ErrorAction Stop)
            $knownIds=@($identities.Id)
            do{
                $added=$false
                foreach($row in $rows){
                    if($row.ParentProcessId -notin $knownIds -or $row.ProcessId -in $knownIds){continue}
                    $parent=@($owned | Where-Object {$_.Id -eq $row.ParentProcessId -and -not $_.HasExited})
                    if(-not $parent.Count){continue}
                    try{$instance=[Diagnostics.Process]::GetProcessById([int]$row.ProcessId)}catch [ArgumentException]{continue}
                    try{
                        $snapshot=[DocViewValidation.OwnedProcessIdentity]::Read($instance)
                        $parentIdentity=@($identities | Where-Object Id -eq $row.ParentProcessId)[0]
                        if($snapshot.StartTimeUtcTicks -lt $parentIdentity.StartTimeUtcTicks){$instance.Dispose();continue}
                        Register $instance 'Descendant' $snapshot;$knownIds+= $row.ProcessId;$added=$true
                    }catch{
                        $nativeFailure=$_.Exception.InnerException
                        Write-DocViewScenarioJson (Join-Path $caseDirectory 'identity-read-failure.json') ([pscustomobject]@{
                            FailureType=$_.Exception.GetType().Name;NativeFailureType=if($nativeFailure){$nativeFailure.GetType().Name}else{$null};
                            NativeErrorCode=if($nativeFailure -is [ComponentModel.Win32Exception]){$nativeFailure.NativeErrorCode}else{$null};
                            NativeGetter=if($nativeFailure -and $nativeFailure.StackTrace -match 'MainModule|GetModuleInfos'){'Module'}elseif($nativeFailure -and $nativeFailure.StackTrace -match 'StartTime'){'StartTime'}else{'KernelIdentity'};
                            ActualExited=$instance.PSBase.HasExited})
                        if(-not $instance.PSBase.HasExited){throw};$instance.Dispose()
                    }
                }
            }while($added)
        }
        $deadline=if($name -eq 'FullTests'){1980}elseif($name -eq 'CombinedGui'){3000}elseif($name -eq 'ProcessChurn'){90}else{720}
        $start=[Diagnostics.ProcessStartInfo]::new((Join-Path $PSHOME 'powershell.exe'),('-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "'+$scriptPath+'" -ScenarioWorker -Repository "'+$repositoryRoot+'" -ArtifactDirectory "'+$caseDirectory+'" -Case '+$name))
        $start.WorkingDirectory=$repositoryRoot;$start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
        $launcher=$null;$normal=$false;$nativeExit=$null;$stdout=$null;$stderr=$null;$forcedCleanup=$false
        $watch=[Diagnostics.Stopwatch]::StartNew();$heartbeat=0
        try{
            $launcher=[Diagnostics.Process]::Start($start);Register $launcher 'Launcher'
            $stdout=$launcher.StandardOutput.ReadToEndAsync();$stderr=$launcher.StandardError.ReadToEndAsync()
            while(-not $launcher.WaitForExit(1000)){
                Observe-Descendants
                if($watch.Elapsed.TotalSeconds -gt $deadline){throw 'Owned stand case deadline exceeded'}
                if($watch.Elapsed.TotalSeconds -gt $heartbeat+30){$heartbeat=[int]$watch.Elapsed.TotalSeconds;Write-Host ($name+' running '+$heartbeat+'s')}
            }
            $normal=$true;$nativeExit=$launcher.ExitCode
        }finally{
            foreach($instance in $owned){
                if(-not $instance.HasExited -and -not $instance.WaitForExit(5000)){
                    $forcedCleanup=$true
                    try{$instance.Kill()}catch{Write-DocViewScenarioJson (Join-Path $caseDirectory ('cleanup-failure-'+$instance.Id+'.json')) ([pscustomobject]@{FailureType=$_.Exception.GetType().Name})}
                }
                $kind=@($identities | Where-Object Id -eq $instance.Id)[0].Kind
                $observations.Add((Get-DocViewOwnedExitObservation -Owned $instance -Kind $kind))
            }
            if($stdout -and $launcher.HasExited){[IO.File]::WriteAllText((Join-Path $caseDirectory 'launcher.stdout.txt'),$stdout.GetAwaiter().GetResult());[IO.File]::WriteAllText((Join-Path $caseDirectory 'launcher.stderr.txt'),$stderr.GetAwaiter().GetResult())}
            $proven=@($observations | Where-Object {-not $_.Exited}).Count -eq 0 -and $observations.Count -gt 0
            Write-DocViewScenarioJson (Join-Path $caseDirectory 'owned-exit-observations.json') ([pscustomobject]@{OwnExitProven=$proven;Processes=@($observations.ToArray())})
            foreach($instance in $owned){$instance.Dispose()}
        }
        if($sqlCase){$after=Read-SyntheticStand;Write-DocViewScenarioJson (Join-Path $caseDirectory 'stand-after.json') $after;if($after.OriginalPdfSha256 -ne $before.OriginalPdfSha256){throw 'Original fixture source changed'}}
        $outcome=[pscustomobject]@{Success=$normal -and $nativeExit -eq 0 -and -not $forcedCleanup -and $proven;NativeExitCode=$nativeExit;NormalExit=$normal;ForcedCleanup=$forcedCleanup;DeadlineSeconds=$deadline;ObservedOwnProcesses=$observations.Count;Case=$name}
        Write-DocViewScenarioJson (Join-Path $caseDirectory 'harness-result.json') $outcome
        if(-not $outcome.Success){throw 'Existing stand runner failed; first evidence retained'}
        $outcome
    }
    $proof={param($name) Test-DocViewOwnedCaseExit -CaseDirectory (Join-Path $artifact $name)}
    $null=Invoke-DocViewStandLeaseBatch -Cases @($Case) -Acquire $acquire -Release {try{if($desktopMutex){$desktopMutex.ReleaseMutex()}}finally{$mutex.ReleaseMutex()}} -GetLiveProcesses $inventory -RunCase $run -ProveOwnExit $proof -WriteReceipt {param($receipt) Write-DocViewScenarioJson (Join-Path $artifact 'lease-batch-receipt.json') $receipt}
}finally{$mutex.Dispose();if($desktopMutex){$desktopMutex.Dispose()}}
