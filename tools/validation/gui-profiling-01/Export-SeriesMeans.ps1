[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$SeriesDirectory)
$ErrorActionPreference='Stop'
$expectedRuns=3;$seriesPath=Join-Path $SeriesDirectory 'series.json';if(Test-Path $seriesPath){$expectedRuns=[int](Get-Content $seriesPath -Raw -Encoding UTF8|ConvertFrom-Json).Runs}
[Threading.Thread]::CurrentThread.CurrentCulture=[Globalization.CultureInfo]::InvariantCulture
$runs=Get-Content (Join-Path $SeriesDirectory 'runs.json') -Raw -Encoding UTF8|ConvertFrom-Json
$steps=New-Object 'Collections.Generic.List[object]'
foreach($run in $runs){
    $path=Join-Path $run.Output 'steps.json';$items=@();if(Test-Path $path){$items=Get-Content $path -Raw -Encoding UTF8|ConvertFrom-Json;$items=@($items)}
    $comparable=$true;$resultPath=Join-Path $run.Output 'result.json'
    if(Test-Path $resultPath){$result=Get-Content $resultPath -Raw -Encoding UTF8|ConvertFrom-Json;if($result.PSObject.Properties.Name -contains 'Comparable'){$comparable=[bool]$result.Comparable}}
    $manifestPath=Join-Path $run.Output 'expected-actions.json'
    if(Test-Path $manifestPath){
        $expected=Get-Content $manifestPath -Raw -Encoding UTF8|ConvertFrom-Json;$remaining=New-Object 'Collections.Generic.List[object]';foreach($item in $items){$remaining.Add($item)}
        foreach($planned in $expected){$match=$remaining|Where-Object {$_.Action -eq $planned.Action -and $_.Document -eq $planned.Document}|Select-Object -First 1;if($null -ne $match){$null=$remaining.Remove($match)}else{$items+= [pscustomobject]@{Action=$planned.Action;Document=$planned.Document;Outcome='MISSING';Milliseconds=$null;StartTicks=$null;DurationTicks=$null;Frequency=$null;Expected='Manifest step not observed'}}}
    }
    $occurrences=@{}
    foreach($step in $items){$key=$step.Action+'/'+$step.Document;if(!$occurrences.ContainsKey($key)){$occurrences[$key]=0};$occurrences[$key]++;$steps.Add([pscustomobject]@{Iteration=$run.Iteration;Action=$step.Action;Document=$step.Document;Occurrence=$occurrences[$key];Outcome=$step.Outcome;Milliseconds=$step.Milliseconds;StartTicks=$step.StartTicks;DurationTicks=$step.DurationTicks;Frequency=$step.Frequency;Expected=$step.Expected;RunComparable=$comparable})}
}
$steps|Export-Csv (Join-Path $SeriesDirectory 'steps.csv') -NoTypeInformation -Encoding UTF8
$means=@()
foreach($group in $steps|Group-Object Action,Document,Occurrence){
    $items=@($group.Group|Sort-Object Iteration)
    $three=$expectedRuns -ge 3 -and $items.Count -eq $expectedRuns -and @($items.Iteration|Sort-Object -Unique).Count -eq $expectedRuns
    $observed=$three -and @($items|Where-Object {$null -eq $_.Milliseconds -or $_.Outcome -eq 'MISSING'}).Count -eq 0
    $success=$observed -and @($items|Where-Object {$_.Outcome -ne 'PASS' -or !$_.RunComparable}).Count -eq 0
    $means+=[pscustomobject]@{Action=$items[0].Action;Document=$items[0].Document;Occurrence=$items[0].Occurrence;Run1=($items|Where-Object Iteration -eq 1).Milliseconds;Run2=($items|Where-Object Iteration -eq 2).Milliseconds;Run3=($items|Where-Object Iteration -eq 3).Milliseconds;MeanMilliseconds=$(if($success){($items|Measure-Object Milliseconds -Average).Average}else{$null});ObservedMeanMilliseconds=$(if($observed){($items|Measure-Object Milliseconds -Average).Average}else{$null});ComparableAllRuns=$success;Outcomes=($items.Outcome-join ';')}
}
$means|Sort-Object {[double]$_.ObservedMeanMilliseconds} -Descending|Export-Csv (Join-Path $SeriesDirectory 'averages.csv') -NoTypeInformation -Encoding UTF8
