[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$EvidenceDirectory)
$ErrorActionPreference='Stop'
$root=Join-Path ([IO.Path]::GetFullPath($EvidenceDirectory)) ('TiffRequestControls-'+[guid]::NewGuid().ToString('N'))
$log=Join-Path $root 'run-1\Logs';$null=New-Item -ItemType Directory -Path $log -Force
$events=New-Object 'Collections.Generic.List[object]'
$ids=@{};$parent=[guid]::NewGuid().ToString()
function Stage($id,$name,$duration,$frequency=1000,$mode=''){
    if(!$mode){$mode=if($name -eq 'WorkerTotal'){'InclusiveIntervals'}else{'UnionSelectedApiIncludingIoCallbacksUntilSnapshot'}}
    $events.Add(@{Properties=@{EventId=@{Id=2105};ProcessId=1234;CommandId=$id;OperationId=$parent;Stage=$name;StartTick=1000;DurationTicks=$duration;Frequency=$frequency;Count=$(if($name -eq 'WorkerTotal'){1}else{4});Provider='Native';Mode=$mode}})
}
function Request($name,$union=40,$frequency=1000,$duplicate=$false,$conflict=$false,$drop=2){
    $id=[guid]::NewGuid().ToString();$ids[$name]=$id.Replace('-','')
    Stage $id WorkerTotal 100
    if($null -ne $union){Stage $id SelectedLibraryApiUnion $union $frequency}
    if($duplicate){Stage $id SelectedLibraryApiUnion $union $frequency}
    if($conflict){Stage $id SelectedLibraryApiUnion 41 $frequency}
    $events.Add(@{Properties=@{EventId=@{Id=2107};ProcessId=1234;CommandId=$id;OperationId=$parent;Count=4;DroppedCount=$drop;Matches=($drop -eq 0);Mode='SelectedTiffApiUntilSnapshotIncludingIoCallbacks.NotWholeAction'}})
}
Request valid
Request exact_duplicate 40 1000 $true
Request conflict 40 1000 $false $true
Request wrong_clock 40 2000
Request over_total 101
Request missing $null
Request fractional 40.5
Request inconsistent_capture 40 1000 $false $false 5
Request complete_details 40 1000 $false $false 0
Request missing_start
foreach($event in $events){if($event.Properties.CommandId.Replace('-','') -eq $ids.missing_start -and $event.Properties.Stage -eq 'WorkerTotal'){$event.Properties.Remove('StartTick')}}
$lines=@($events|ForEach-Object {$_|ConvertTo-Json -Depth 6 -Compress});$lines+='not-json'
[IO.File]::WriteAllLines((Join-Path $log 'controls.jsonl'),$lines,[Text.UTF8Encoding]::new($false))
@(@{Iteration=1;Output=(Join-Path $root 'run-1')})|ConvertTo-Json|Set-Content (Join-Path $root 'runs.json') -Encoding UTF8
& (Join-Path $PSScriptRoot 'Export-TiffRequestTimings.ps1') -SeriesDirectory $root
$rows=Import-Csv (Join-Path $root 'selected-tiff-request-timings.csv')
if(@($rows).Count -ne 10){throw 'Every request must retain one row'}
foreach($name in $ids.Keys){
    $row=@($rows|Where-Object CommandId -eq $ids[$name]);if($row.Count -ne 1){throw "Missing control $name"}
    $positive=$name -in @('valid','exact_duplicate','complete_details')
    if(($row[0].Measured -eq 'True') -ne $positive){throw "Wrong acceptance for $name : $($row[0].Reason)"}
    if($positive -and ([double]$row[0].SelectedApiUnionMilliseconds -ne 40 -or [double]$row[0].SelectedApiPercentOfWorkerSnapshot -ne 40)){throw "Wrong arithmetic $name"}
    if(!$positive -and $row[0].SelectedApiPercentOfWorkerSnapshot){throw "Unknown must not become zero/share for $name"}
}
$quality=Get-Content (Join-Path $root 'selected-tiff-request-quality.json') -Raw|ConvertFrom-Json
if($quality.MalformedLines -ne 1){throw 'Malformed log evidence lost'}
[pscustomobject]@{Passed=$true;Cases=10;MalformedControl=1;Scope='Synthetic parser/arithmetic controls, not product measurements';Evidence=$root}|ConvertTo-Json
