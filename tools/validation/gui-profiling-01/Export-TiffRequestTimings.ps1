[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$SeriesDirectory)
$ErrorActionPreference='Stop'
[Threading.Thread]::CurrentThread.CurrentCulture=[Globalization.CultureInfo]::InvariantCulture
Add-Type -AssemblyName System.Web.Extensions
$parser=New-Object Web.Script.Serialization.JavaScriptSerializer
$parser.MaxJsonLength=16777216
$runs=Get-Content (Join-Path $SeriesDirectory 'runs.json') -Raw -Encoding UTF8|ConvertFrom-Json
$rows=New-Object 'Collections.Generic.List[object]'
$quality=@()
function IsCounter($value){return ($null -ne $value -and $value -is [ValueType] -and $value -isnot [bool] -and [decimal]$value -ge 0 -and [decimal]$value -le [long]::MaxValue -and [decimal]$value%1 -eq 0)}
function AllCounters($values){foreach($value in $values){if(!(IsCounter $value)){return $false}};return $true}
foreach($run in $runs){
    $requests=@{};$malformed=0;$invalid=0;$collectors=@()
    $ownedPath=Join-Path $run.Output 'owned-process.json';$ownedProcess=$null
    if(Test-Path $ownedPath){$ownedProcess=(Get-Content $ownedPath -Raw -Encoding UTF8|ConvertFrom-Json).Id}
    foreach($file in Get-ChildItem (Join-Path $run.Output 'Logs') -Recurse -Filter '*.jsonl' -ErrorAction SilentlyContinue){
        foreach($line in [IO.File]::ReadLines($file.FullName)){
            try{$entry=$parser.DeserializeObject($line)}catch{$malformed++;continue}
            $p=$entry.Properties
            if($p.EventId.Id -eq 1090 -and $null -ne $ownedProcess -and $p.ProcessId -eq $ownedProcess){
                $collectors+= [pscustomobject]@{ProcessId=$p.ProcessId;DroppedCount=$p.DroppedCount;WriteFailureCount=$p.WriteFailureCount}
                continue
            }
            if($p.EventId.Id -notin @(2105,2107)){continue}
            $id=[guid]::Empty
            if(![guid]::TryParse([string]$p.CommandId,[ref]$id) -or !(IsCounter $p.ProcessId) -or $p.ProcessId -le 0 -or $p.ProcessId -gt [int]::MaxValue){$invalid++;continue}
            $key=([string]$p.ProcessId)+'/'+$id.ToString('N')
            if(!$requests.ContainsKey($key)){$requests[$key]=@{Id=$id.ToString('N');ProcessId=$p.ProcessId;Stages=@{};Capture=$null;Conflict=$false;Parent=$null}}
            $request=$requests[$key];$parent=[guid]::Empty
            if([guid]::TryParse([string]$p.OperationId,[ref]$parent)){$request.Parent=$parent.ToString('N')}
            if($p.EventId.Id -eq 2107){
                $capture=@{Count=$p.Count;Dropped=$p.DroppedCount;Complete=$p.Matches;Mode=$p.Mode}
                if($request.Capture -and (($request.Capture|ConvertTo-Json -Compress) -ne ($capture|ConvertTo-Json -Compress))){$request.Conflict=$true}
                $request.Capture=$capture;continue
            }
            if($p.Stage -notin @('SelectedLibraryApiUnion','WorkerTotal')){continue}
            $stage=@{Backend=$p.Provider;Start=$p.StartTick;Duration=$p.DurationTicks;Frequency=$p.Frequency;Calls=$p.Count;Mode=$p.Mode}
            if($request.Stages.ContainsKey($p.Stage) -and (($request.Stages[$p.Stage]|ConvertTo-Json -Compress) -ne ($stage|ConvertTo-Json -Compress))){$request.Conflict=$true}
            $request.Stages[$p.Stage]=$stage
        }
    }
    foreach($request in $requests.Values){
        $union=$request.Stages.SelectedLibraryApiUnion;$total=$request.Stages.WorkerTotal;$capture=$request.Capture
        $reason='MEASURED_SELECTED_API_UNION_WITHIN_WORKER_SNAPSHOT'
        if(!$union -or !$total){$reason='UNKNOWN_MISSING_AGGREGATE'}
        elseif($request.Conflict){$reason='UNKNOWN_CONFLICTING_PROJECTIONS'}
        elseif(!(AllCounters @($union.Start,$union.Duration,$union.Frequency,$union.Calls,$total.Start,$total.Duration,$total.Frequency,$total.Calls))){$reason='UNKNOWN_NONINTEGER_COUNTER'}
        elseif($union.Backend -notin @('Managed','Native') -or $union.Backend -ne $total.Backend -or
            $union.Mode -ne 'UnionSelectedApiIncludingIoCallbacksUntilSnapshot' -or $total.Mode -ne 'InclusiveIntervals' -or
            $null -eq $union.Frequency -or [long]$union.Frequency -le 0 -or $union.Frequency -ne $total.Frequency -or
            $null -eq $union.Duration -or [long]$union.Duration -lt 0 -or [long]$total.Duration -le 0 -or
            [long]$union.Duration -gt [long]$total.Duration -or [long]$union.Start -lt [long]$total.Start -or
            [long]$union.Duration -gt ([long]$total.Duration-([long]$union.Start-[long]$total.Start)) -or
            [long]$union.Start -gt ([long]$total.Start+[long]$total.Duration) -or [long]$union.Calls -lt 1 -or [long]$total.Calls -ne 1){$reason='UNKNOWN_INVALID_AGGREGATE_CONTRACT'}
        elseif(!$capture -or !(IsCounter $capture.Count) -or !(IsCounter $capture.Dropped) -or [long]$capture.Count -ne [long]$union.Calls -or
            [long]$capture.Dropped -lt 0 -or [long]$capture.Dropped -gt [long]$capture.Count -or
            $capture.Complete -isnot [bool] -or $capture.Complete -ne ([long]$capture.Dropped -eq 0) -or
            $capture.Mode -ne 'SelectedTiffApiUntilSnapshotIncludingIoCallbacks.NotWholeAction'){$reason='UNKNOWN_INVALID_CAPTURE_CONTRACT'}
        $known=$reason -eq 'MEASURED_SELECTED_API_UNION_WITHIN_WORKER_SNAPSHOT'
        $rows.Add([pscustomobject]@{Iteration=$run.Iteration;ProcessId=$request.ProcessId;CommandId=$request.Id;ParentOperationId=$request.Parent;Backend=$(if($total.Backend -in @('Managed','Native')){$total.Backend}else{'Unknown'});
            Measured=$known;SelectedApiUnionMilliseconds=$(if($known){1000.0*[long]$union.Duration/[long]$union.Frequency}else{$null});
            WorkerSnapshotMilliseconds=$(if($known){1000.0*[long]$total.Duration/[long]$total.Frequency}else{$null});
            SelectedApiPercentOfWorkerSnapshot=$(if($known){100.0*[long]$union.Duration/[long]$total.Duration}else{$null});
            SelectedApiCalls=$(if($known){$union.Calls}else{$null});DetailDropped=$(if(IsCounter $capture.Dropped){$capture.Dropped}else{$null});ProducerIndividualIntervalsComplete=$(if($capture.Complete -is [bool]){$capture.Complete}else{$null});Reason=$reason;
            Scope='Selected instrumented APIs including I/O callbacks and instrumented zlib. Until snapshot; not whole GUI action, pure libtiff CPU or exclusive WPF time.'})
    }
    $collectorStatus='UNKNOWN_NO_OWN_COLLECTOR_FINAL_COUNTER'
    if($collectors.Count -eq 1 -and (AllCounters @($collectors[0].DroppedCount,$collectors[0].WriteFailureCount))){$collectorStatus=if($collectors[0].DroppedCount -eq 0 -and $collectors[0].WriteFailureCount -eq 0){'OWN_COLLECTOR_REPORTED_ZERO_DROPPED_ZERO_WRITE_FAILURES'}else{'OWN_COLLECTOR_REPORTED_LOSS'}}
    $quality+=[pscustomobject]@{Iteration=$run.Iteration;Requests=$requests.Count;MalformedLines=$malformed;InvalidIdentities=$invalid;OwnCollectorStatus=$collectorStatus;OwnCollectorFinalCounters=$collectors;WholeProjectInstrumentationCompleteness='UNKNOWN_NOT_ALL_METHODS_INSTRUMENTED';AggregateContract='Union is measured independently of the bounded32 individual intervals; detail drops do not invalidate a valid all-call aggregate.'}
}
$rows|Sort-Object Iteration,SelectedApiUnionMilliseconds -Descending|Export-Csv (Join-Path $SeriesDirectory 'selected-tiff-request-timings.csv') -NoTypeInformation -Encoding UTF8
$quality|ConvertTo-Json -Depth 5|Set-Content (Join-Path $SeriesDirectory 'selected-tiff-request-quality.json') -Encoding UTF8
# Deliberately no whole-action percentage or cross-request time subtraction:
# requests may overlap, have different coverage and contain callback work.
