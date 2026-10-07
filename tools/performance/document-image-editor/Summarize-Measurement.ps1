<# .SYNOPSIS Converts private numeric operation/ownership receipts to reviewable audit CSV and JSON. #>
[CmdletBinding()]
param([Parameter(Mandatory)][string[]]$RunDirectory,[Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference='Stop'
[Threading.Thread]::CurrentThread.CurrentCulture=[Globalization.CultureInfo]::InvariantCulture
$rows=[Collections.Generic.List[object]]::new();$runs=[Collections.Generic.List[object]]::new()
foreach($root in $RunDirectory){
    foreach($file in Get-ChildItem -LiteralPath $root -Filter '*-operations.jsonl'){
        $mode=$file.Name.Replace('-operations.jsonl','')
        $receiptPath=Join-Path $root ($mode+'-supervisor.json');$leasePath=Join-Path $root ('lease-'+$mode+'/lease-release.json')
        if(-not(Test-Path -LiteralPath $receiptPath)){continue}
        $supervisor=Get-Content -LiteralPath $receiptPath -Raw -Encoding UTF8|ConvertFrom-Json
        $lease=Get-Content -LiteralPath $leasePath -Raw -Encoding UTF8|ConvertFrom-Json
        $complete=$supervisor.Success -and $lease.Success
        $environmentPath=Join-Path $root ($mode+'-environment.json');$runtimePath=Join-Path $root ($mode+'-runtime.json')
        $environment=if(Test-Path -LiteralPath $environmentPath){Get-Content -LiteralPath $environmentPath -Raw -Encoding UTF8|ConvertFrom-Json}else{$null}
        $runtime=if(Test-Path -LiteralPath $runtimePath){Get-Content -LiteralPath $runtimePath -Raw -Encoding UTF8|ConvertFrom-Json}else{$null}
        $operations=@(Get-Content -LiteralPath $file.FullName -Encoding UTF8 | ForEach-Object {$_|ConvertFrom-Json})
        foreach($group in $operations|Where-Object {$null -ne $_.WallMs}|Group-Object Corpus,Scenario){
            $valid=@($group.Group|Where-Object {$_.Outcome -in @('PASS','EXPECTED_REFUSAL')});$times=@($valid.WallMs|Sort-Object);$count=$times.Count
            $median=if($count -eq 0){$null}elseif($count%2){$times[[int][Math]::Floor($count/2)]}else{($times[$count/2-1]+$times[$count/2])/2}
            $rows.Add([pscustomobject]@{Run=[IO.Path]::GetFileName($root);Mode=$mode;EnvironmentKey=$environment.EnvironmentKey;TotalVisibleMemoryKiB=$environment.TotalVisibleMemoryKiB;Corpus=$group.Group[0].Corpus;Scenario=$group.Group[0].Scenario;
                N=$group.Count;PassN=@($group.Group|Where-Object Outcome -eq 'PASS').Count;TimedValidN=$count;FailN=@($group.Group|Where-Object Outcome -eq 'FAIL').Count;ExpectedRefusalN=@($group.Group|Where-Object Outcome -eq 'EXPECTED_REFUSAL').Count;
                MedianMs=$median;P95Ms=if($count-ge 20){$times[[int][Math]::Ceiling($count*.95)-1]}else{$null};MaxMs=if($count){$times[-1]}else{$null};
                MeanDecodeMs=($valid.DecodeMs|Measure-Object -Average).Average;MeanParentCpuMs=($valid.ParentCpuMs|Measure-Object -Average).Average;
                MeanWorkerCpuMs=(@($valid|Where-Object {$_.WorkerMetricsAvailableCount -gt 0}).WorkerCpuMs|Measure-Object -Average).Average;MeanParentAllocatedBytes=($valid.ParentAllocatedBytes|Measure-Object -Average).Average;
                MaxRetainedBytes=($valid.ParentRetainedBytes|Measure-Object -Maximum).Maximum;WorkerExits=($group.Group.WorkerExitCount|Measure-Object -Sum).Sum;
                WorkerMetricsAvailableCount=($group.Group.WorkerMetricsAvailableCount|Measure-Object -Sum).Sum;
                MeanGc0=($valid.Gc0|Measure-Object -Average).Average;MeanGc1=($valid.Gc1|Measure-Object -Average).Average;MeanGc2=($valid.Gc2|Measure-Object -Average).Average;
                LastGcLohMaxBytes=($valid.LastGcLohBytes|Measure-Object -Maximum).Maximum;
                MaxExitedWorkerPeakCommitBytes=(@($group.Group|Where-Object {$_.WorkerMetricsAvailableCount -gt 0}).MaxSingleExitedWorkerPeakCommitBytes|Measure-Object -Maximum).Maximum;
                RunComplete=$complete;EligibleForPerformanceComparison=$complete;
                Outcome=if(@($group.Group|Where-Object Outcome -eq 'FAIL').Count){'FAIL'}elseif(@($group.Group|Where-Object Outcome -eq 'PASS').Count){'PASS'}else{'EXPECTED_REFUSAL'};
                Unit='milliseconds,bytes,count';P95Method='nearest rank; only valid N>=20';Scope='all parent threads; exited-worker counters; decode wall'} )
        }
        $sampleRows=@($supervisor.Samples)
        $metrics=@($sampleRows|ForEach-Object{
            $parent=@($_.Processes|Where-Object Parent);$workers=@($_.Processes|Where-Object {-not $_.Parent})
            [pscustomobject]@{ParentPrivate=($parent.PrivateBytes|Measure-Object -Sum).Sum;ParentWorkingSet=($parent.WorkingSetBytes|Measure-Object -Sum).Sum;
                WorkerPrivate=($workers.PrivateBytes|Measure-Object -Sum).Sum;WorkerWorkingSet=($workers.WorkingSetBytes|Measure-Object -Sum).Sum;
                TreePrivate=($_.Processes.PrivateBytes|Measure-Object -Sum).Sum;TreeWorkingSet=($_.Processes.WorkingSetBytes|Measure-Object -Sum).Sum;
                TreeHandles=($_.Processes.Handles|Measure-Object -Sum).Sum;TreeThreads=($_.Processes.Threads|Measure-Object -Sum).Sum;Workers=$workers.Count}
        })
        $runs.Add([pscustomobject]@{Run=[IO.Path]::GetFileName($root);Mode=$mode;Environment=$environment;Runtime=$runtime;MeasurementSuccess=$supervisor.Success;FailureType=$supervisor.FailureType;ActualExit=$supervisor.ActualExit;NormalExit=$supervisor.NormalExit;
            NativeExitCode=$supervisor.NativeExitCode;ForcedCleanup=$supervisor.ForcedCleanup;RemainingOwnedProcesses=$supervisor.RemainingOwnedProcesses;
            LeaseReturned=$lease.MutexReturned;LeaseSuccess=$lease.Success;GuardGitBlob=$lease.GuardGitBlob;FreePhysicalMemoryKiB=$lease.FreePhysicalMemoryKiB;
            FreeDiskBytes=$lease.FreeDiskBytes;SampleCount=$sampleRows.Count;SampleIntervalMs=25;
            MaxSampledParentPrivateBytes=($metrics.ParentPrivate|Measure-Object -Maximum).Maximum;MaxSampledWorkerSumPrivateBytes=($metrics.WorkerPrivate|Measure-Object -Maximum).Maximum;
            MaxSampledTreePrivateBytes=($metrics.TreePrivate|Measure-Object -Maximum).Maximum;MaxSampledParentWorkingSetBytes=($metrics.ParentWorkingSet|Measure-Object -Maximum).Maximum;
            MaxSampledWorkerSumWorkingSetBytes=($metrics.WorkerWorkingSet|Measure-Object -Maximum).Maximum;MaxSampledTreeWorkingSetBytes=($metrics.TreeWorkingSet|Measure-Object -Maximum).Maximum;
            MaxSampledTreeHandles=($metrics.TreeHandles|Measure-Object -Maximum).Maximum;MaxSampledTreeThreads=($metrics.TreeThreads|Measure-Object -Maximum).Maximum;
            MaxSimultaneousWorkers=($metrics.Workers|Measure-Object -Maximum).Maximum;JobTotals=$supervisor.JobTotals;
            Diagnostics=@($operations|Where-Object {$null -eq $_.WallMs});Failures=@($operations|Where-Object Outcome -eq 'FAIL'|Select-Object Corpus,Scenario,Iteration,WallMs,FailureType,MaxSingleExitedWorkerPeakCommitBytes)})
    }
}
$null=New-Item -ItemType Directory -Path $OutputDirectory -Force
$rows|Export-Csv -LiteralPath (Join-Path $OutputDirectory 'baseline.csv') -Encoding UTF8 -NoTypeInformation
ConvertTo-Json -InputObject @($runs) -Depth 10|Set-Content -LiteralPath (Join-Path $OutputDirectory 'runs.json') -Encoding UTF8
