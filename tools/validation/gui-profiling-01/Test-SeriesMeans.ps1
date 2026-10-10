$ErrorActionPreference='Stop'
$root=Join-Path $env:TEMP ('DocView-SeriesMeansTest-'+[guid]::NewGuid().ToString('N'))
$null=[IO.Directory]::CreateDirectory($root);$runs=@()
foreach($i in 1..3){
    $run=Join-Path $root ('run-'+$i);$null=[IO.Directory]::CreateDirectory($run);$runs+=[pscustomobject]@{Iteration=$i;Output=$run}
    @([pscustomobject]@{Action='measured';Document='fixture';Outcome='PASS';Milliseconds=($i*1.25)},[pscustomobject]@{Action='failed';Document='fixture';Outcome=$(if($i -eq 3){'ERROR'}else{'PASS'});Milliseconds=($i*1.25)},[pscustomobject]@{Action='measured';Document='fixture';Outcome='PASS';Milliseconds=($i*2.5)})|ConvertTo-Json|Set-Content (Join-Path $run 'steps.json') -Encoding UTF8
}
$runs|ConvertTo-Json|Set-Content (Join-Path $root 'runs.json') -Encoding UTF8
[Threading.Thread]::CurrentThread.CurrentCulture=[Globalization.CultureInfo]::GetCultureInfo('ru-RU')
[pscustomobject]@{Runs=3}|ConvertTo-Json|Set-Content (Join-Path $root 'series.json') -Encoding UTF8
& (Join-Path $PSScriptRoot 'Export-SeriesMeans.ps1') -SeriesDirectory $root
$rows=Import-Csv (Join-Path $root 'averages.csv')
if(($rows|Where-Object {$_.Action -eq 'measured' -and $_.Occurrence -eq 1}).MeanMilliseconds -ne '2.5'){throw 'Invariant decimal / three arithmetic mean regression'}
if(($rows|Where-Object {$_.Action -eq 'measured' -and $_.Occurrence -eq 2}).MeanMilliseconds -ne '5'){throw 'Repeated route occurrence incorrectly combined or dropped'}
$failed=$rows|Where-Object Action -eq failed
if($failed.MeanMilliseconds -ne '' -or $failed.ObservedMeanMilliseconds -ne '2.5' -or $failed.Outcomes -ne 'PASS;PASS;ERROR'){throw 'Failed outcome hidden or converted to successful completion'}
'PASS: ru-RU input context, invariant decimals, three values, failed completion mean null with observed attempt mean retained'
# Missing third observation must not produce a mean from only two runs.
@($runs|Where-Object Iteration -lt 3)|ConvertTo-Json|Set-Content (Join-Path $root 'runs.json') -Encoding UTF8
& (Join-Path $PSScriptRoot 'Export-SeriesMeans.ps1') -SeriesDirectory $root
if(@(Import-Csv (Join-Path $root 'averages.csv')|Where-Object {$_.MeanMilliseconds -ne '' -or $_.ObservedMeanMilliseconds -ne ''}).Count){throw 'Missing third run produced partial mean'}
# One pilot is never an accepted baseline mean.
[pscustomobject]@{Runs=1}|ConvertTo-Json|Set-Content (Join-Path $root 'series.json') -Encoding UTF8
@($runs|Where-Object Iteration -eq 1)|ConvertTo-Json|Set-Content (Join-Path $root 'runs.json') -Encoding UTF8
& (Join-Path $PSScriptRoot 'Export-SeriesMeans.ps1') -SeriesDirectory $root
if(@(Import-Csv (Join-Path $root 'averages.csv')|Where-Object {$_.MeanMilliseconds -ne '' -or $_.ObservedMeanMilliseconds -ne ''}).Count){throw 'Pilot incorrectly reported baseline mean'}
'PASS: missing third run and one-run pilot means remain null'