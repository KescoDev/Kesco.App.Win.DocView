$ErrorActionPreference='Stop'
$root=Join-Path $env:TEMP ('DocView-ProfileAggregationTest-'+[guid]::NewGuid().ToString('N'))
$null=[IO.Directory]::CreateDirectory($root)
$runs=@()
foreach($i in 1..3){
    $run=Join-Path $root ('run-'+$i);$logs=Join-Path $run 'Logs';$null=[IO.Directory]::CreateDirectory($logs)
    $runs+=[pscustomobject]@{Iteration=$i;Output=$run}
    $events=@()
    foreach($outcome in @('Active','Success','Success')){
        $events+=([pscustomobject]@{Properties=[pscustomobject]@{EventId=@{Id=3100};Operation='Test.Parent';Stage='Application';Outcome=$outcome;ElapsedMs=$i*10;OperationId='parent';ProcessId=1;SafeCommand='DO_NOT_EXPORT_SECRET'}}|ConvertTo-Json -Depth 5 -Compress)
    }
    $events+=([pscustomobject]@{Properties=[pscustomobject]@{EventId=@{Id=3101};Operation='Test.Sql';Outcome='Success';ElapsedMs=$i;CommandId='child';OperationId='parent';ProcessId=1;ParameterValues='DO_NOT_EXPORT_SECRET'}}|ConvertTo-Json -Depth 5 -Compress)
    if($i -ne 3){$events+=([pscustomobject]@{Properties=[pscustomobject]@{EventId=@{Id=3100};Operation='Test.Incomplete';Stage='Application';Outcome='Success';ElapsedMs=100;OperationId='incomplete';ProcessId=1}}|ConvertTo-Json -Depth 5 -Compress)}
    $events|Set-Content (Join-Path $logs 'docview-test.jsonl') -Encoding UTF8
}
$runs|ConvertTo-Json|Set-Content (Join-Path $root 'runs.json') -Encoding UTF8
[pscustomobject]@{Runs=3}|ConvertTo-Json|Set-Content (Join-Path $root 'series.json') -Encoding UTF8
& (Join-Path $PSScriptRoot 'Export-TextProfile.ps1') -SeriesDirectory $root
$means=Import-Csv (Join-Path $root 'operation-means.csv')
if([double]($means|Where-Object Operation -eq 'Test.Parent').MeanTotalObservedMs -ne 20){throw 'Duplicate/active observations or arithmetic mean regression'}
if([double]($means|Where-Object Operation -eq 'Test.Sql').MeanTotalObservedMs -ne 2){throw 'Nested SQL was incorrectly summed with parent'}
if(($means|Where-Object Operation -eq 'Test.Incomplete').MeanTotalObservedMs -ne ''){throw 'Missing third observation replaced with zero or partial mean'}
if((Get-Content (Join-Path $root 'observed-calls.csv') -Raw) -match 'DO_NOT_EXPORT_SECRET'){throw 'Private SQL fields escaped allowlist'}
'PASS: three-run arithmetic mean, active/duplicate filtering, independent nested boundaries, missing-run null and private-field exclusion'
# Keep this tiny receipt for review; no recursive cleanup or foreign paths.
