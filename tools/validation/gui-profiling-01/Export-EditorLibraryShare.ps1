[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$SeriesDirectory)
$ErrorActionPreference='Stop'
$expectedRuns=3;$seriesPath=Join-Path $SeriesDirectory 'series.json';if(Test-Path $seriesPath){$expectedRuns=[int](Get-Content $seriesPath -Raw -Encoding UTF8|ConvertFrom-Json).Runs}
[Threading.Thread]::CurrentThread.CurrentCulture=[Globalization.CultureInfo]::InvariantCulture
$runs=Get-Content (Join-Path $SeriesDirectory 'runs.json') -Raw -Encoding UTF8|ConvertFrom-Json
$rows=@()
foreach($run in $runs){
    $stepPath=Join-Path $run.Output 'steps.json'
    if(!(Test-Path $stepPath)){continue}
    $steps=Get-Content $stepPath -Raw -Encoding UTF8|ConvertFrom-Json
    $capturePath=Join-Path $run.Output 'codec-intervals.json'
    $capture=if(Test-Path $capturePath){Get-Content $capturePath -Raw -Encoding UTF8|ConvertFrom-Json}else{$null}
    foreach($step in $steps){
        if($step.Action -notmatch '^(editor-|last-page$|middle-page$|first-page$|page-|zoom|rotate|thumbnails-|thumbnail-grid|viewport)'){continue}
        $known=$false;$libraryMs=$null;$remainingMs=$null;$share=$null;$reason='UNKNOWN_PURE_LIBRARY_SPANS_NOT_CAPTURED';$libraries=@()
        if($null -ne $capture){
            # Only an explicitly complete, same-QPC-clock operation is admissible.
            $matches=@($capture.Operations|Where-Object { $_.Action -eq $step.Action -and $_.Document -eq $step.Document -and [long]$_.StartTicks -eq [long]$step.StartTicks })
            if($capture.Contract -eq 'DOCVIEW-CODEC-INTERVALS-v1' -and $capture.Clock -eq 'WindowsQPC' -and [long]$capture.Frequency -gt 0 -and [long]$step.DurationTicks -gt 0 -and [long]$capture.Frequency -eq [long]$step.Frequency -and $matches.Count -eq 1 -and $matches[0].Complete -eq $true -and $null -ne $matches[0].DroppedEvents -and [long]$matches[0].DroppedEvents -eq 0 -and $null -ne $matches[0].Spans){
                $operation=$matches[0];$end=[long]$step.StartTicks+[long]$step.DurationTicks;$valid=$true;$intervals=@()
                foreach($span in $operation.Spans){
                    if($span.Library -notmatch '^(PDFium|LibTiff\.NET|Core|OtherImageLibrary)$' -or $null -eq $span.StartTicks -or $null -eq $span.EndTicks -or [long]$span.EndTicks -lt [long]$span.StartTicks -or $span.Outcome -ne 'Success'){$valid=$false;break}
                    $left=[Math]::Max([long]$step.StartTicks,[long]$span.StartTicks);$right=[Math]::Min($end,[long]$span.EndTicks)
                    if($right -gt $left){$intervals+=[pscustomobject]@{Start=$left;End=$right};$libraries+=$span.Library}
                }
                if($valid -and $step.Outcome -eq 'PASS'){
                    # Union prevents double counting nested calls and parallel workers.
                    [long]$covered=0;[long]$left=0;[long]$right=0;$active=$false
                    foreach($interval in $intervals|Sort-Object Start,End){
                        if(!$active){$left=$interval.Start;$right=$interval.End;$active=$true}
                        elseif($interval.Start -le $right){$right=[Math]::Max($right,$interval.End)}
                        else{$covered+=$right-$left;$left=$interval.Start;$right=$interval.End}
                    }
                    if($active){$covered+=$right-$left}
                    $libraryMs=1000.0*$covered/[double]$step.Frequency
                    $wallMs=1000.0*[long]$step.DurationTicks/[double]$step.Frequency
                    $remainingMs=[Math]::Max(0,$wallMs-$libraryMs)
                    if($wallMs -gt 0){$share=100.0*$libraryMs/$wallMs}
                    $known=$true;$reason='MEASURED_LIBRARY_ACTIVITY_UNION_NOT_CPU_OR_CRITICAL_PATH'
                }else{$reason='UNKNOWN_FAILED_OPERATION_OR_INVALID_SPAN'}
            }else{$reason='UNKNOWN_INCOMPLETE_OR_INCOMPATIBLE_CAPTURE'}
        }
        $rows+=[pscustomobject]@{Iteration=$run.Iteration;Action=$step.Action;Document=$step.Document;Outcome=$step.Outcome;WallMilliseconds=$step.Milliseconds;LibraryActivityMilliseconds=$libraryMs;LibraryActivityPercent=$share;RemainingWallMilliseconds=$remainingMs;Libraries=(@($libraries|Sort-Object -Unique)-join '/');Measured=$known;Interpretation=$reason}
    }
}
$rows|Export-Csv (Join-Path $SeriesDirectory 'editor-library-share.csv') -NoTypeInformation -Encoding UTF8
$means=@()
foreach($group in $rows|Group-Object Action,Document){
    $items=@($group.Group);$complete=$expectedRuns -ge 3 -and $items.Count -eq $expectedRuns -and @($items.Iteration|Sort-Object -Unique).Count -eq $expectedRuns -and @($items|Where-Object { !$_.Measured -or $_.Outcome -ne 'PASS' }).Count -eq 0
    $means+=[pscustomobject]@{Action=$items[0].Action;Document=$items[0].Document;ComparableAllRuns=$complete;MeanWallMilliseconds=$(if($complete){($items|Measure-Object WallMilliseconds -Average).Average}else{$null});MeanLibraryActivityMilliseconds=$(if($complete){($items|Measure-Object LibraryActivityMilliseconds -Average).Average}else{$null});MeanLibraryActivityPercent=$(if($complete){($items|Measure-Object LibraryActivityPercent -Average).Average}else{$null});MeanRemainingWallMilliseconds=$(if($complete){($items|Measure-Object RemainingWallMilliseconds -Average).Average}else{$null});Interpretation='Remaining time includes application/WPF/SQL/SMB/IPC/queue/observer work; not WPF CPU'}
}
$means|Export-Csv (Join-Path $SeriesDirectory 'editor-library-share-means.csv') -NoTypeInformation -Encoding UTF8
