[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$SeriesDirectory,[Parameter(Mandatory=$true)][string]$OutputDirectory)
$ErrorActionPreference='Stop'
& (Join-Path $PSScriptRoot 'Export-SeriesMeans.ps1') -SeriesDirectory $SeriesDirectory
$series=Get-Content (Join-Path $SeriesDirectory 'series.json') -Raw -Encoding UTF8|ConvertFrom-Json
$runs=Get-Content (Join-Path $SeriesDirectory 'runs.json') -Raw -Encoding UTF8|ConvertFrom-Json
$modules=@($runs|ForEach-Object {$_.Result.Module}|Where-Object {$_}|Select-Object -Unique)
$module=if($modules.Count -eq 1){$modules[0]}else{'UNKNOWN_HISTORICAL_OR_MIXED'}
$observations=@();$receipts=@()
foreach($run in $runs){
    $resultPath=Join-Path $run.Output 'result.json';$acceptancePath=Join-Path $run.Output 'acceptance.json'
    $result=if(Test-Path $resultPath){Get-Content $resultPath -Raw -Encoding UTF8|ConvertFrom-Json}else{$null}
    $acceptance=if(Test-Path $acceptancePath){Get-Content $acceptancePath -Raw -Encoding UTF8|ConvertFrom-Json}else{$null}
    $stepsPath=Join-Path $run.Output 'steps.json';$steps=@();if(Test-Path $stepsPath){$steps=Get-Content $stepsPath -Raw -Encoding UTF8|ConvertFrom-Json}
    $groups=@($steps|Group-Object Outcome|ForEach-Object {[pscustomobject]@{Outcome=$_.Name;Count=$_.Count}})
    $observations+=[pscustomobject]@{Iteration=$run.Iteration;Timeout=$run.Timeout;CompletedRoute=$result.CompletedRoute;Comparable=$result.Comparable;AllRequiredActionsPassed=$result.AllRequiredActionsPassed;Outcomes=$groups;Missing=@($acceptance.Missing);Failed=@($acceptance.Failed);Unexpected=@($acceptance.Unexpected)}
    foreach($name in @('steps.json','result.json','expected-actions.json','acceptance.json','owned-resources.json','owned-cleanup.json')){$path=Join-Path $run.Output $name;if(Test-Path $path){$receipts+=[pscustomobject]@{Iteration=$run.Iteration;Name=$name;Sha256=(Get-FileHash $path).Hash}}}
}
$averages=Import-Csv (Join-Path $SeriesDirectory 'averages.csv')
$accepted=$series.Runs -eq 3 -and @($observations).Count -eq 3 -and @($observations|Where-Object {$_.Timeout -or !$_.CompletedRoute -or !$_.Comparable -or !$_.AllRequiredActionsPassed}).Count -eq 0
$report=[pscustomobject]@{Schema='DOCVIEW-GUI-CORRECTION-REPORT-v1';Series=$series;Status=$(if($accepted){'THREE_COMPLETE_REQUIRED_ROUTES_PASSED'}else{'INCOMPLETE_OR_FAILED_RETAINED'});BackendComparison='NOT_ACCEPTED_WITHOUT_PINNED_PAIR_AND_CORRELATED_GUI_IDENTITY';Runs=$observations;RawReceipts=$receipts;AveragesCsvSha256=(Get-FileHash (Join-Path $SeriesDirectory 'averages.csv')).Hash;LibraryShare='UNKNOWN_UNLESS_COMPLETE_CORRELATED_INTERVAL_RECEIPTS';WallClock='Use gui-route-summary.json; supervisor duration is separate'}
$null=[IO.Directory]::CreateDirectory([IO.Path]::GetFullPath($OutputDirectory))
$report|Add-Member Module $module
$report|Add-Member GlobalFullScenarioAcceptance ($accepted -and $module -eq 'Full')
$report|ConvertTo-Json -Depth 12|Set-Content (Join-Path $OutputDirectory 'report.json') -Encoding UTF8
Copy-Item (Join-Path $SeriesDirectory 'averages.csv') (Join-Path $OutputDirectory 'averages.csv')
Copy-Item (Join-Path $SeriesDirectory 'steps.csv') (Join-Path $OutputDirectory 'steps.csv')
$lines=New-Object 'Collections.Generic.List[string]'
$lines.Add('# GUI correction profiling receipt')
$lines.Add('')
$lines.Add('Status: '+$report.Status+'. Backend comparison: '+$report.BackendComparison+'.')
$lines.Add('Declared module: '+$module+'. Its metrics do not replace missing required actions in the original full scenario.')
$lines.Add('Source: '+$series.PackageSource+'; tree: '+$series.PackageTree+'; runner assembly SHA256: '+$series.RunnerAssemblyHash+'.')
$lines.Add('')
foreach($run in $report.Runs){$counts=($run.Outcomes|ForEach-Object {$_.Outcome+'='+$_.Count}) -join ', ';$lines.Add('Run '+$run.Iteration+': '+$counts+'; missing='+$run.Missing.Count+'; comparable='+$run.Comparable+'; all required passed='+$run.AllRequiredActionsPassed+'.')}
$lines.Add('')
$lines.Add('Arithmetic means require three successful comparable observations. Missing durations are empty, not zero. Failed observations and raw outcomes remain in CSV. This report and both CSV files derive from the same immutable raw receipts; their hashes are in report.json.')
$lines.Add('')
$lines.Add('Please analyze the implementation correctness of suspiciously long UI operations below, separating runner errors, synchronous UI work, SQL/SMB latency and codec calls. Inclusive durations overlap and must not be summed; the remainder is not exclusive WPF time.')
$lines.Add('')
$lines.Add('| Action | Document | Outcomes | Successful mean ms | Observed mean ms |')
$lines.Add('|---|---|---|---:|---:|')
foreach($row in $averages){$lines.Add('| '+$row.Action+' | '+$row.Document+' | '+$row.Outcomes+' | '+$row.MeanMilliseconds+' | '+$row.ObservedMeanMilliseconds+' |')}
$lines|Set-Content (Join-Path $OutputDirectory 'report.md') -Encoding UTF8
$readBack=Get-Content (Join-Path $OutputDirectory 'report.json') -Raw -Encoding UTF8|ConvertFrom-Json
if((Get-FileHash (Join-Path $OutputDirectory 'averages.csv')).Hash -ne $readBack.AveragesCsvSha256){throw 'Report/CSV consistency check failed'}
$report.Status
