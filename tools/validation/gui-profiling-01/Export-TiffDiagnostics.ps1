[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$SeriesDirectory)
$ErrorActionPreference='Stop'
[Threading.Thread]::CurrentThread.CurrentCulture=[Globalization.CultureInfo]::InvariantCulture
$runs=Get-Content (Join-Path $SeriesDirectory 'runs.json') -Raw -Encoding UTF8|ConvertFrom-Json
$rows=New-Object 'Collections.Generic.List[object]'
foreach($run in $runs){
    $ownerPath=Join-Path $run.Output 'owned-process.json';if(!(Test-Path $ownerPath)){continue}
    $owner=Get-Content $ownerPath -Raw -Encoding UTF8|ConvertFrom-Json
    $events=@();$joins=@{};$seen=@{}
    foreach($file in Get-ChildItem (Join-Path $run.Output 'Logs') -Recurse -Filter '*.jsonl' -ErrorAction SilentlyContinue){
        foreach($line in [IO.File]::ReadLines($file.FullName)){
            try{$entry=$line|ConvertFrom-Json}catch{continue};$p=$entry.Properties
            if($p.ProcessId -ne $owner.Id){continue}
            if($p.EventId.Id -eq 2104){$workerGuid=[guid]::Empty;if([guid]::TryParse([string]$p.WorkerOperationId,[ref]$workerGuid)){$joins[$workerGuid.ToString('D')]=[string]$p.OperationId}}
            if($p.EventId.Id -in @(2105,2106,2107)){$events+=,$p}
        }
    }
    foreach($p in $events){
        $command=[guid]::Empty
        if(![guid]::TryParse([string]$p.CommandId,[ref]$command) -or $command -eq [guid]::Empty){continue}
        $event=[int]$p.EventId.Id
        $stage=if($event -eq 2106){'DirectSelectedApi'}elseif($event -eq 2107){'CaptureSummary'}else{[string]$p.Stage}
        if($stage -notmatch '^[A-Za-z0-9_.-]{1,100}$' -or ($event -ne 2107 -and $p.Provider -notin @('Managed','Native','Deflate'))){continue}
        $key=([string]$command)+'/'+$event+'/'+$stage+'/'+$p.StartTick+'/'+$p.DurationTicks
        if($seen.ContainsKey($key)){continue};$seen[$key]=$true
        $frequency=if($null -ne $p.Frequency){[long]$p.Frequency}else{0}
        $duration=if($null -ne $p.DurationTicks){[long]$p.DurationTicks}else{0}
        $ms=if($frequency -gt 0 -and $duration -ge 0){1000.0*$duration/$frequency}else{$null}
        $rows.Add([pscustomobject]@{Iteration=$run.Iteration;Event=$event;ParentOperationId=$joins[[string]$command];WorkerCommandId=[string]$command;RequestJoinEstablished=$joins.ContainsKey([string]$command);Provider=$(if($p.Provider -in @('Managed','Native','Deflate')){$p.Provider}else{'UNKNOWN'});Stage=$stage;StartTick=$p.StartTick;DurationTicks=$p.DurationTicks;Frequency=$frequency;Milliseconds=$ms;Count=$p.Count;DroppedCount=$p.DroppedCount;Mode=$(if($p.Mode -match '^[A-Za-z0-9_.-]{1,120}$'){$p.Mode}else{'UNKNOWN'});Scope='Selected TIFF boundaries until snapshot, including callbacks; not whole GUI action, codec CPU or contiguous union span';WholeActionLibraryShare='UNKNOWN'})
    }
}
$rows|Sort-Object Milliseconds -Descending|Export-Csv (Join-Path $SeriesDirectory 'selected-tiff-diagnostics.csv') -NoTypeInformation -Encoding UTF8
[pscustomobject]@{Rows=$rows.Count;RequestJoins=@($rows|Where-Object RequestJoinEstablished).Count;WholeActionCoverage='UNKNOWN';CrossProcessClockValidatedForSubtraction=$false;PureImageLibraryShare='UNKNOWN';UnionStagesAreContiguousSpans=$false}|ConvertTo-Json|Set-Content (Join-Path $SeriesDirectory 'selected-tiff-diagnostics-quality.json') -Encoding UTF8
