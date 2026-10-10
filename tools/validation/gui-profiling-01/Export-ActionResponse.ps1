[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$SeriesDirectory)
$ErrorActionPreference='Stop'
[Threading.Thread]::CurrentThread.CurrentCulture=[Globalization.CultureInfo]::InvariantCulture
$runs=Get-Content (Join-Path $SeriesDirectory 'runs.json') -Raw -Encoding UTF8|ConvertFrom-Json
$rows=New-Object 'Collections.Generic.List[object]'
foreach($run in $runs){
    if(!(Test-Path (Join-Path $run.Output 'steps.json')) -or !(Test-Path (Join-Path $run.Output 'ui-response.json'))){continue}
    $steps=Get-Content (Join-Path $run.Output 'steps.json') -Raw -Encoding UTF8|ConvertFrom-Json
    $samples=Get-Content (Join-Path $run.Output 'ui-response.json') -Raw -Encoding UTF8|ConvertFrom-Json
    $samples=@($samples|Sort-Object StartTicks);$cursor=0
    foreach($step in $steps|Sort-Object StartTicks){
        [long]$end=[long]$step.StartTicks+[long]$step.DurationTicks
        while($cursor -lt $samples.Count -and [long]$samples[$cursor].StartTicks -lt [long]$step.StartTicks){$cursor++}
        $items=@();$index=$cursor
        while($index -lt $samples.Count -and [long]$samples[$index].StartTicks -lt $end){$items+=$samples[$index];$index++}
        $rows.Add([pscustomobject]@{Iteration=$run.Iteration;Action=$step.Action;Document=$step.Document;Outcome=$step.Outcome;WallMilliseconds=$step.Milliseconds;Samples=$items.Count;NoReplyWithin250ms=@($items|Where-Object {!$_.Replied}).Count;MaxObservedResponseMs=$(if($items.Count){($items|Measure-Object Milliseconds -Maximum).Maximum}else{$null});MeanObservedResponseMs=$(if($items.Count){($items|Measure-Object Milliseconds -Average).Average}else{$null});Interpretation='Same-run monotonic correlation; WM_NULL includes OS/probe scheduling; not pixel/input/Dispatcher CPU'})
        $cursor=$index
    }
}
$rows|Export-Csv (Join-Path $SeriesDirectory 'action-ui-response.csv') -NoTypeInformation -Encoding UTF8
