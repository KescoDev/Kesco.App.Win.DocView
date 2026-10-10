$ErrorActionPreference='Stop'
$root=Join-Path $env:TEMP ('DocView-SeriesMeansTest-'+[guid]::NewGuid().ToString('N'))
$null=[IO.Directory]::CreateDirectory($root);$runs=@()
foreach($i in 1..5){
    $run=Join-Path $root ('run-'+$i);$null=[IO.Directory]::CreateDirectory($run);$runs+=[pscustomobject]@{Iteration=$i;Output=$run}
    @([pscustomobject]@{Action='measured';Document='fixture';Outcome='PASS';Milliseconds=($i*1.25)},[pscustomobject]@{Action='failed';Document='fixture';Outcome=$(if($i -eq 3){'ERROR'}else{'PASS'});Milliseconds=($i*1.25)},[pscustomobject]@{Action='measured';Document='fixture';Outcome='PASS';Milliseconds=($i*2.5)})|ConvertTo-Json|Set-Content (Join-Path $run 'steps.json') -Encoding UTF8
}
$runs|ConvertTo-Json|Set-Content (Join-Path $root 'runs.json') -Encoding UTF8
[Threading.Thread]::CurrentThread.CurrentCulture=[Globalization.CultureInfo]::GetCultureInfo('ru-RU')
& (Join-Path $PSScriptRoot 'Export-SeriesMeans.ps1') -SeriesDirectory $root
$rows=Import-Csv (Join-Path $root 'averages.csv')
if(($rows|Where-Object {$_.Action -eq 'measured' -and $_.Occurrence -eq 1}).MeanMilliseconds -ne '3.75'){throw 'Invariant decimal / five arithmetic mean regression'}
if(($rows|Where-Object {$_.Action -eq 'measured' -and $_.Occurrence -eq 2}).MeanMilliseconds -ne '7.5'){throw 'Repeated route occurrence incorrectly combined or dropped'}
$failed=$rows|Where-Object Action -eq failed
if($failed.MeanMilliseconds -ne '' -or $failed.ObservedMeanMilliseconds -ne '3.75' -or $failed.Outcomes -ne 'PASS;PASS;ERROR;PASS;PASS'){throw 'Failed outcome hidden or converted to successful completion'}
'PASS: ru-RU input context, invariant decimals, five values, failed completion mean null with observed attempt mean retained'
