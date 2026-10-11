[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$SeriesDirectory)
$ErrorActionPreference='Stop'
$expectedRuns=3;$seriesPath=Join-Path $SeriesDirectory 'series.json';if(Test-Path $seriesPath){$expectedRuns=[int](Get-Content $seriesPath -Raw -Encoding UTF8|ConvertFrom-Json).Runs}
[Threading.Thread]::CurrentThread.CurrentCulture=[Globalization.CultureInfo]::InvariantCulture
$runs=Get-Content (Join-Path $SeriesDirectory 'runs.json') -Raw -Encoding UTF8|ConvertFrom-Json
$rows=@()
foreach($run in $runs){
    $steps=@();$stepPath=Join-Path $run.Output 'steps.json';if(Test-Path $stepPath){$steps=Get-Content $stepPath -Raw -Encoding UTF8|ConvertFrom-Json}
    $starts=@($steps|Where-Object Action -eq startup);$ends=@($steps|Where-Object Action -eq primary-close)
    $valid=$starts.Count -eq 1 -and $ends.Count -eq 1 -and $ends[0].Outcome -eq 'PASS' -and @($steps.Frequency|Sort-Object -Unique).Count -eq 1 -and [long]$starts[0].Frequency -gt 0 -and !$run.Timeout
    $milliseconds=if($valid){1000.0*([long]$ends[0].StartTicks+[long]$ends[0].DurationTicks-[long]$starts[0].StartTicks)/[double]$starts[0].Frequency}else{$null}
    $rows+=[pscustomobject]@{Iteration=$run.Iteration;GuiRouteCompleted=$valid;GuiRouteWallMilliseconds=$milliseconds;RunnerExitCode=$run.ExitCode;ResultReceiptPresent=$null -ne $run.Result;AllActionsPassed=@($steps|Where-Object Outcome -ne PASS).Count -eq 0;Definition='One declared same-run Stopwatch interval: startup.StartTicks to primary-close.EndTicks; excludes preflight and final collector cleanup, not a sum of steps'}
}
$rows|Export-Csv (Join-Path $SeriesDirectory 'full-gui-route.csv') -NoTypeInformation -Encoding UTF8
$three=$expectedRuns -ge 3 -and $rows.Count -eq $expectedRuns -and @($rows.Iteration|Sort-Object -Unique).Count -eq $expectedRuns -and @($rows|Where-Object {!$_.GuiRouteCompleted}).Count -eq 0
[pscustomobject]@{AllGuiRouteAttempts=$three;MeanGuiRouteWallMilliseconds=$(if($three){($rows|Measure-Object GuiRouteWallMilliseconds -Average).Average}else{$null});AllActionsPassed=$three -and @($rows|Where-Object {!$_.AllActionsPassed}).Count -eq 0;MissingResultReceipts=@($rows|Where-Object {!$_.ResultReceiptPresent}).Count;Definition='Same declared monotonic route interval in all three; original scenario receipts, collector failures and cleanup evidence remain separate'}|ConvertTo-Json|Set-Content (Join-Path $SeriesDirectory 'gui-route-summary.json') -Encoding UTF8
