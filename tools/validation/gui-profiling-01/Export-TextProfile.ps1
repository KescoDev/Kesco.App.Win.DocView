[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$SeriesDirectory)
$ErrorActionPreference='Stop'
$expectedRuns=3;$seriesPath=Join-Path $SeriesDirectory 'series.json';if(Test-Path $seriesPath){$expectedRuns=[int](Get-Content $seriesPath -Raw -Encoding UTF8|ConvertFrom-Json).Runs}
[Threading.Thread]::CurrentThread.CurrentCulture=[Globalization.CultureInfo]::InvariantCulture
Add-Type -AssemblyName System.Web.Extensions
$jsonParser=New-Object Web.Script.Serialization.JavaScriptSerializer
$jsonParser.MaxJsonLength=16777216
$runs=Get-Content (Join-Path $SeriesDirectory 'runs.json') -Raw -Encoding UTF8|ConvertFrom-Json
$calls=New-Object 'Collections.Generic.List[object]';$quality=@();$responses=New-Object 'Collections.Generic.List[object]'
foreach($run in $runs){
    $seen=@{};$bad=0;$lines=0
    foreach($file in Get-ChildItem (Join-Path $run.Output 'Logs') -Recurse -Filter '*.jsonl' -ErrorAction SilentlyContinue){
        foreach($line in [IO.File]::ReadLines($file.FullName)){
            $lines++
            try{$entry=$jsonParser.DeserializeObject($line)}catch{$bad++;continue}
            $p=$entry.Properties
            if($p.EventId.Id -notin @(3100,3101) -or $p.Outcome -eq 'Active' -or $null -eq $p.ElapsedMs){continue}
            $sql=$p.EventId.Id -eq 3101
            $identity=if($sql){$p.CommandId}else{$p.OperationId}
            $stage=if($sql){'SQL.Client'}else{$p.Stage}
            if([string]$p.Operation -notmatch '^[A-Za-z0-9_.\[\]-]{1,160}$' -or [string]$stage -notmatch '^[A-Za-z0-9_.\[\]-]{1,160}$'){continue}
            $key=([string]$p.ProcessId)+'/'+$identity+'/'+$stage
            if($seen.ContainsKey($key)){continue};$seen[$key]=$true
            $layer=if($sql -or $stage -match 'Database|Sql'){'SQL'}elseif($stage -match 'Decode|Encode|Transform|Raster'){'IMAGE_BOUNDARY'}elseif($stage -match 'File|Disk|Read|Copy|Publish|Directory'){'FILE_OR_SMB_BOUNDARY'}elseif($stage -match 'Worker|Ipc'){'IPC'}else{'APPLICATION'}
            # Strict allowlist: never export query text, parameters, path, caption or raw error.
            $calls.Add([pscustomobject]@{Iteration=$run.Iteration;Operation=$p.Operation;Stage=$stage;Layer=$layer;Outcome=$p.Outcome;Milliseconds=[double]$p.ElapsedMs;OperationId=$identity;ParentId=$(if($sql){$p.OperationId}else{$p.ParentId});ProcessId=$p.ProcessId;ThreadId=$p.ThreadId})
        }
    }
    $quality+=[pscustomobject]@{Iteration=$run.Iteration;Lines=$lines;Malformed=$bad;ObservedCalls=$seen.Count;LogCompleteness='UNKNOWN_DROPPED_COUNTER_NOT_CAPTURED'}
    $path=Join-Path $run.Output 'ui-response.json'
    if(Test-Path $path){$samples=Get-Content $path -Raw -Encoding UTF8|ConvertFrom-Json;foreach($sample in $samples){$responses.Add([pscustomobject]@{Iteration=$run.Iteration;StartTicks=$sample.StartTicks;Milliseconds=$sample.Milliseconds;Replied=$sample.Replied})}}
}
$calls|Sort-Object Milliseconds -Descending|Export-Csv (Join-Path $SeriesDirectory 'observed-calls.csv') -NoTypeInformation -Encoding UTF8
$responses|Export-Csv (Join-Path $SeriesDirectory 'ui-response.csv') -NoTypeInformation -Encoding UTF8
$quality|ConvertTo-Json -Depth 4|Set-Content (Join-Path $SeriesDirectory 'log-quality.json') -Encoding UTF8
$rows=@()
foreach($group in $calls|Group-Object Operation,Stage){
    $values=@();$counts=@();$valid=@()
    foreach($i in 1..$expectedRuns){$items=@($group.Group|Where-Object Iteration -eq $i);$counts+=$items.Count;$valid+=($items.Count -gt 0 -and @($items|Where-Object Outcome -ne 'Success').Count -eq 0);$values+=$(if($items.Count -gt 0){($items|Measure-Object Milliseconds -Sum).Sum}else{$null})}
    $complete=$expectedRuns -ge 3 -and @($valid|Where-Object { -not $_ }).Count -eq 0
    $seen5=$expectedRuns -ge 3 -and @($values|Where-Object {$null -eq $_}).Count -eq 0
    $rows+=[pscustomobject]@{Operation=$group.Group[0].Operation;Stage=$group.Group[0].Stage;Layer=$group.Group[0].Layer;Run1=$values[0];Run2=$values[1];Run3=$values[2];MeanTotalObservedMs=$(if($complete){($values|Measure-Object -Sum).Sum/$expectedRuns}else{$null});ObservedAttemptMeanTotalMs=$(if($seen5){($values|Measure-Object -Sum).Sum/$expectedRuns}else{$null});CallsPerRun=($counts -join '/');ComparableAllRuns=$complete;Outcomes=(@($group.Group.Outcome|Sort-Object -Unique)-join '/')}
}
$rows=@($rows|Sort-Object ObservedAttemptMeanTotalMs -Descending)
$rows|Export-Csv (Join-Path $SeriesDirectory 'operation-means.csv') -NoTypeInformation -Encoding UTF8
$report=@('# DocView configured-run text profile','','Operation times below are per-run totals of observed calls at EACH boundary. Nested/parallel boundaries overlap; do not sum rows. Missing telemetry is UNKNOWN, never zero. Image libraries are separate boundaries, not the principal async/UI audit.','','## UI actions','')
if(Test-Path (Join-Path $SeriesDirectory 'averages.csv')){$report+=((Import-Csv (Join-Path $SeriesDirectory 'averages.csv')|Sort-Object {[double]$_.ObservedMeanMilliseconds} -Descending|Format-Table Action,Document,Occurrence,Run1,Run2,Run3,MeanMilliseconds,ObservedMeanMilliseconds,Outcomes -AutoSize|Out-String -Width 300))}
$report+=@('','## Observed project calls (descending mean total ms)','',($rows|Format-Table Operation,Stage,Layer,Run1,Run2,Run3,MeanTotalObservedMs,ObservedAttemptMeanTotalMs,CallsPerRun,Outcomes -AutoSize|Out-String -Width 300),'','## Message-pump response','External WM_NULL sampled every 100ms, timeout 250ms. Includes probe scheduling/OS effects; not a render/input benchmark. Correlate ticks with action spans. SQL/SMB wait alone does not prove UI blocking.','')
foreach($run in $runs){$items=@($responses|Where-Object Iteration -eq $run.Iteration);$report+=('Run {0}: samples={1}, no response within 250ms={2}, observed max ms={3}' -f $run.Iteration,$items.Count,@($items|Where-Object {-not $_.Replied}).Count,($items|Measure-Object Milliseconds -Maximum).Maximum)}
$report+=@('','Coverage: only instrumented executed calls. Unexecuted methods, missing spans, dropped logs and queue wait without a span are not measured. SQL client time includes transport/provider/server work; it is not SQL server CPU. File boundary may include SMB, but does not isolate network RTT. Three-run means require observations and successful outcomes in every run. Failed calls remain in observed-calls.csv; incomplete means are blank. Raw logs stay private. No graphical report generated.')
$report+=@('ObservedMeanMilliseconds averages the duration of configured attempts INCLUDING failed/refused attempts; it is not a successful completion mean. MeanMilliseconds is the all-success completion mean. Never interpret an immediate refusal as a fast successful operation.')
$report+=@('','## Agent assessment and coordinator request','The following longest comparable UI operations warrant implementation review. Elapsed action time alone does not establish a Dispatcher block or a codec defect. Correlate their response samples, SQL/file call counts and source dependencies before attributing a cause.','')
if(Test-Path (Join-Path $SeriesDirectory 'averages.csv')){$report+=((Import-Csv (Join-Path $SeriesDirectory 'averages.csv')|Where-Object ComparableAllRuns -eq 'True'|Sort-Object {[double]$_.MeanMilliseconds} -Descending|Select-Object -First 12 Action,Document,MeanMilliseconds|Format-Table -AutoSize|Out-String -Width 180))}
$report+=@('Coordinator: please analyze the correctness of the implementation of these suspiciously long UI operations: independent versus dependent requests, N+1 SQL/SMB calls, cancellation propagation, obsolete queued work, Dispatcher continuations/layout, resource lifetime and redundant refreshes. Image-library timing must be considered separately. Source candidates and further coverage are described in async-review-method.md. Assign optimizations only after this analysis; this profile does not itself change product code.')
& (Join-Path $PSScriptRoot 'Export-EditorLibraryShare.ps1') -SeriesDirectory $SeriesDirectory
& (Join-Path $PSScriptRoot 'Export-ActionResponse.ps1') -SeriesDirectory $SeriesDirectory
& (Join-Path $PSScriptRoot 'Export-TiffRequestTimings.ps1') -SeriesDirectory $SeriesDirectory
$report+=@('','## Selected TIFF API measurements within worker requests','selected-tiff-request-timings.csv exposes the producer all-call union and its fraction of each worker snapshot, including I/O callbacks and instrumented zlib. This is not a whole GUI-action library share or exclusive CPU. The32-entry detail capture may drop intervals while the separately accumulated all-call union remains valid; both facts are reported. Missing/conflicting/invalid projections remain UNKNOWN. Requests can overlap, so their percentages or durations must not be summed as GUI wall time.')
$report+=@('','## Document Image Editor library activity share','See editor-library-share.csv (each attempt) and editor-library-share-means.csv (configured-run arithmetic means). Pure PDFium/LibTiff/Core intervals require DOCVIEW-CODEC-INTERVALS-v1, complete coverage and a common declared monotonic clock. Current WorkerRoundtrip is an inclusive IPC/file/library boundary and cannot supply this share. Missing captures produce blank percentages, not zero. Overlapping library intervals are unioned, never summed. The remaining wall time includes application, WPF, SQL, SMB, queues and observer work; it does not measure WPF CPU or prove critical-path attribution.')
$report|Set-Content (Join-Path $SeriesDirectory 'coordinator-report.txt') -Encoding UTF8
