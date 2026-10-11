$ErrorActionPreference='Stop'
$root=Join-Path $env:TEMP ('DocView-LibraryShareTest-'+[guid]::NewGuid().ToString('N'))
$null=[IO.Directory]::CreateDirectory($root);$runs=@()
foreach($i in 1..3){
    $run=Join-Path $root ('run-'+$i);$null=[IO.Directory]::CreateDirectory($run)
    $runs+=[pscustomobject]@{Iteration=$i;Output=$run}
    @([pscustomobject]@{Action='editor-open';Document='fixture';Outcome='PASS';StartTicks=100;DurationTicks=($i*100);Frequency=1000;Milliseconds=($i*100)},[pscustomobject]@{Action='editor-return';Document='fixture';Outcome='PASS';StartTicks=200;DurationTicks=100;Frequency=1000;Milliseconds=100})|ConvertTo-Json|Set-Content (Join-Path $run 'steps.json') -Encoding UTF8
    # Clipping and union: [80,120]+[110,140]+nested [115,125]+[180,220]
    # intersects action [100,200] in 40+20=60 ticks, NOT 100+ ticks.
    $spans=@(@{Library='PDFium';StartTicks=80;EndTicks=120;Outcome='Success'},@{Library='LibTiff.NET';StartTicks=110;EndTicks=140;Outcome='Success'},@{Library='Core';StartTicks=115;EndTicks=125;Outcome='Success'},@{Library='Core';StartTicks=180;EndTicks=200;Outcome='Success'})
    @{Contract='DOCVIEW-CODEC-INTERVALS-v1';Clock='WindowsQPC';Frequency=1000;Operations=@(@{Action='editor-open';Document='fixture';StartTicks=100;Complete=$true;DroppedEvents=0;Spans=$spans})}|ConvertTo-Json -Depth 8|Set-Content (Join-Path $run 'codec-intervals.json') -Encoding UTF8
}
$runs|ConvertTo-Json|Set-Content (Join-Path $root 'runs.json') -Encoding UTF8
[pscustomobject]@{Runs=3}|ConvertTo-Json|Set-Content (Join-Path $root 'series.json') -Encoding UTF8
& (Join-Path $PSScriptRoot 'Export-EditorLibraryShare.ps1') -SeriesDirectory $root
$rows=Import-Csv (Join-Path $root 'editor-library-share.csv');$means=Import-Csv (Join-Path $root 'editor-library-share-means.csv')
foreach($row in $rows|Where-Object Action -eq 'editor-open'){if([double]$row.LibraryActivityMilliseconds -ne 60 -or [Math]::Abs([double]$row.LibraryActivityPercent-60/[double]$row.Iteration) -gt 0.00001 -or [double]$row.RemainingWallMilliseconds -ne (100*[double]$row.Iteration-60)){throw 'Interval union/clipping regression'}}
if([Math]::Abs([double]($means|Where-Object Action -eq 'editor-open').MeanLibraryActivityPercent-(110.0/3)) -gt 0.00001){throw 'Three-run arithmetic share mean regression (do not use ratio of means)'}
if(($means|Where-Object Action -eq 'editor-return').MeanLibraryActivityPercent -ne ''){throw 'Missing library spans incorrectly treated as zero'}
$capturePath=Join-Path $root 'run-3/codec-intervals.json';$capture=Get-Content $capturePath -Raw|ConvertFrom-Json;$capture.Operations[0].DroppedEvents=1;$capture|ConvertTo-Json -Depth 8|Set-Content $capturePath -Encoding UTF8
[pscustomobject]@{Runs=3}|ConvertTo-Json|Set-Content (Join-Path $root 'series.json') -Encoding UTF8
& (Join-Path $PSScriptRoot 'Export-EditorLibraryShare.ps1') -SeriesDirectory $root
$means=Import-Csv (Join-Path $root 'editor-library-share-means.csv')
if(($means|Where-Object Action -eq 'editor-open').MeanLibraryActivityPercent -ne ''){throw 'Incomplete capture incorrectly reported a three-run mean'}
'PASS: clipping, overlap/nesting union, three arithmetic means, missing and dropped-event gates'
