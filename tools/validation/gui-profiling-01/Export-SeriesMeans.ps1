[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$SeriesDirectory)
$ErrorActionPreference='Stop'
[Threading.Thread]::CurrentThread.CurrentCulture=[Globalization.CultureInfo]::InvariantCulture
$runs=Get-Content (Join-Path $SeriesDirectory 'runs.json') -Raw -Encoding UTF8|ConvertFrom-Json
$steps=New-Object 'Collections.Generic.List[object]'
foreach($run in $runs){
    $path=Join-Path $run.Output 'steps.json';if(!(Test-Path $path)){continue}
    $items=Get-Content $path -Raw -Encoding UTF8|ConvertFrom-Json
    $occurrences=@{}
    foreach($step in $items){$key=$step.Action+'/'+$step.Document;if(!$occurrences.ContainsKey($key)){$occurrences[$key]=0};$occurrences[$key]++;$steps.Add([pscustomobject]@{Iteration=$run.Iteration;Action=$step.Action;Document=$step.Document;Occurrence=$occurrences[$key];Outcome=$step.Outcome;Milliseconds=$step.Milliseconds;StartTicks=$step.StartTicks;DurationTicks=$step.DurationTicks;Frequency=$step.Frequency;Expected=$step.Expected})}
}
$steps|Export-Csv (Join-Path $SeriesDirectory 'steps.csv') -NoTypeInformation -Encoding UTF8
$means=@()
foreach($group in $steps|Group-Object Action,Document,Occurrence){
    $items=@($group.Group|Sort-Object Iteration)
    $five=$items.Count -eq 5 -and @($items.Iteration|Sort-Object -Unique).Count -eq 5
    $success=$five -and @($items|Where-Object Outcome -ne PASS).Count -eq 0
    $means+=[pscustomobject]@{Action=$items[0].Action;Document=$items[0].Document;Occurrence=$items[0].Occurrence;Run1=($items|Where-Object Iteration -eq 1).Milliseconds;Run2=($items|Where-Object Iteration -eq 2).Milliseconds;Run3=($items|Where-Object Iteration -eq 3).Milliseconds;Run4=($items|Where-Object Iteration -eq 4).Milliseconds;Run5=($items|Where-Object Iteration -eq 5).Milliseconds;MeanMilliseconds=$(if($success){($items|Measure-Object Milliseconds -Average).Average}else{$null});ObservedMeanMilliseconds=$(if($five){($items|Measure-Object Milliseconds -Average).Average}else{$null});Comparable5of5=$success;Outcomes=($items.Outcome-join ';')}
}
$means|Sort-Object {[double]$_.ObservedMeanMilliseconds} -Descending|Export-Csv (Join-Path $SeriesDirectory 'averages.csv') -NoTypeInformation -Encoding UTF8
