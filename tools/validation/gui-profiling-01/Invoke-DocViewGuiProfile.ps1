[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$PackageDirectory,
    [string]$EvidenceDirectory=(Join-Path $env:LOCALAPPDATA 'DocView\ProfilingEvidence'),
    [string]$CorpusInventory,
    [string]$RouteConfiguration,
    [string]$ExistingIncomingFile,
    [string]$RunnerExecutable,
    [string]$SourceIntegrityManifest,
    [switch]$Pilot,
    [int]$RunDeadlineSeconds=300
)
$ErrorActionPreference='Stop'
[Threading.Thread]::CurrentThread.CurrentCulture=[Globalization.CultureInfo]::InvariantCulture
$automationManifest=Join-Path $PSScriptRoot 'automation-manifest.json'
if(Test-Path $automationManifest){
    $automation=Get-Content -LiteralPath $automationManifest -Raw -Encoding UTF8|ConvertFrom-Json
    foreach($file in $automation.Files){
        $path=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot $file.Path))
        if(!$path.StartsWith($PSScriptRoot.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Automation manifest path escapes bundle'}
        if(!(Test-Path -LiteralPath $path) -or (Get-FileHash -LiteralPath $path).Hash -ne $file.Sha256){throw 'Automation bundle integrity mismatch'}
    }
}
$integrityFiles=@()
if($SourceIntegrityManifest){
    $integrityFiles=Get-Content -LiteralPath $SourceIntegrityManifest -Raw -Encoding UTF8|ConvertFrom-Json
    foreach($file in $integrityFiles){if((Get-FileHash -LiteralPath $file.Path -Algorithm SHA256).Hash -ne $file.Sha256){throw 'Source integrity preflight failed'}}
}
$package=[IO.Path]::GetFullPath($PackageDirectory)
$incoming=$ExistingIncomingFile
if($CorpusInventory){
    $inventory=Get-Content -LiteralPath $CorpusInventory -Raw -Encoding UTF8|ConvertFrom-Json
    $thousand=@($inventory.Actual1000PageFiles)
    if($thousand.Count -lt 1 -or $thousand[0].ActualIfdPages -ne 1000){throw 'Actual existing 1000-page TIFF required; do not generate a substitute'}
    if((Get-FileHash -LiteralPath $thousand[0].Path -Algorithm SHA256).Hash -ne $thousand[0].Sha256){throw 'Corpus changed'}
    $incoming=$thousand[0].Path
}
if(-not $RouteConfiguration){if(-not $CorpusInventory){throw 'Specify a private domain RouteConfiguration; local fixture IDs are not domain IDs'};$RouteConfiguration=Join-Path $PSScriptRoot 'route.local.example.json'}
$RouteConfiguration=[IO.Path]::GetFullPath($RouteConfiguration)
$route=Get-Content -LiteralPath $RouteConfiguration -Raw -Encoding UTF8|ConvertFrom-Json
if(@($route.Documents).Count -lt 1){throw 'Route must contain existing authorized documents'}
foreach($document in $route.Documents){if($document.Id -le 0 -or $document.Pages -le 0){throw 'Invalid document ID/pages'} }
$incomingHash=if($incoming){(Get-FileHash -LiteralPath $incoming -Algorithm SHA256).Hash}else{$null}
$manifest=Get-Content -LiteralPath (Join-Path $package 'package-manifest.json') -Raw -Encoding UTF8|ConvertFrom-Json
foreach($file in $manifest.Files){
    $path=[IO.Path]::GetFullPath((Join-Path $package $file.Path))
    if(-not $path.StartsWith($package.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Manifest path escapes package'}
    if(-not (Test-Path -LiteralPath $path) -or (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $file.Sha256){throw ('Package integrity mismatch: '+$file.Path)}
}
$runner=$RunnerExecutable
if(-not $runner){$bundled=Join-Path $PSScriptRoot 'Runner/published/Runner.exe';if(Test-Path $bundled){$runner=$bundled}else{
    $runner=Join-Path $PSScriptRoot 'Runner/bin/Release/net10.0-windows/Runner.exe'
    dotnet build (Join-Path $PSScriptRoot 'Runner/Runner.csproj') -c Release --nologo
    if($LASTEXITCODE -ne 0){throw 'Runner build failed; use a self-contained automation bundle or .NET 10 SDK'}
}}
$runner=[IO.Path]::GetFullPath($runner)
if(-not (Test-Path -LiteralPath $runner)){throw 'Runner executable missing'}
$runnerAssembly=Join-Path ([IO.Path]::GetDirectoryName($runner)) 'Runner.dll'
$assemblyHash=(Get-FileHash -LiteralPath $runnerAssembly).Hash
$null=[IO.Directory]::CreateDirectory([IO.Path]::GetFullPath($EvidenceDirectory))
$series=Join-Path ([IO.Path]::GetFullPath($EvidenceDirectory)) ('DocView-GuiProfile-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $series|Out-Null
$series|Set-Content (Join-Path $env:TEMP 'DocView-GuiProfile-series-path.txt') -Encoding UTF8
$count=if($Pilot){1}else{5}
[pscustomobject]@{SeriesId=[IO.Path]::GetFileName($series);Kind=$(if($Pilot){'PILOT_NOT_BASELINE'}else{'FIVE_RUN_BASELINE'});Runs=$count;PackageSource=$manifest.SourceCommit;PackageTree=$manifest.SourceTree;ManifestHash=(Get-FileHash (Join-Path $package 'package-manifest.json')).Hash;RunnerHash=(Get-FileHash $runner).Hash;RunnerAssemblyHash=$assemblyHash;EntryScriptHash=(Get-FileHash $PSCommandPath).Hash;RouteHash=(Get-FileHash $RouteConfiguration).Hash;IncomingHash=$incomingHash;ExistingCorpusOnly=$true;OsCacheReset=$false;FullPageCache=$false;ConsoleObserver=$false;ResponsivenessProbe='WM_NULL every 100ms with 250ms timeout; external observer overhead'}|ConvertTo-Json -Depth 4|Set-Content (Join-Path $series 'series.json') -Encoding UTF8
$results=@()
foreach($iteration in 1..$count){
    $output=Join-Path $series ('run-'+$iteration);New-Item -ItemType Directory -Path $output|Out-Null
    $incomingArgument=if($incoming){$incoming}else{'--none--'}
    $arguments=@(('"'+$package+'"'),('"'+$output+'"'),('"'+$incomingArgument+'"'),[string]$iteration,('"'+$RouteConfiguration+'"'))
    $process=Start-Process -FilePath $runner -WindowStyle Hidden -PassThru -ArgumentList $arguments -RedirectStandardError (Join-Path $output 'runner-stderr-private.txt') -RedirectStandardOutput (Join-Path $output 'runner-stdout-private.txt')
    $null=$process.Handle
    $start=$process.StartTime.ToUniversalTime().Ticks;$timeout=$false
    [pscustomobject]@{Id=$process.Id;StartUtcTicks=$start;SessionId=$process.SessionId}|ConvertTo-Json|Set-Content (Join-Path $output 'supervisor-process.json') -Encoding UTF8
    try{
        if(-not $process.WaitForExit($RunDeadlineSeconds*1000)){
            $timeout=$true
            if(-not $process.HasExited -and $process.StartTime.ToUniversalTime().Ticks -eq $start){$process.Kill();$null=$process.WaitForExit(5000)}
        }
        $resultPath=Join-Path $output 'result.json'
        $result=if(Test-Path -LiteralPath $resultPath){Get-Content $resultPath -Raw -Encoding UTF8|ConvertFrom-Json}else{$null}
        $results+=[pscustomobject]@{Iteration=$iteration;ExitCode=$(if($process.HasExited){$process.ExitCode}else{$null});Timeout=$timeout;Result=$result;Output=$output}
    }finally{if(-not $process.HasExited -and $process.StartTime.ToUniversalTime().Ticks -eq $start){$process.Kill();$null=$process.WaitForExit(5000)};$process.Dispose()}
    $results|ConvertTo-Json -Depth 8|Set-Content (Join-Path $series 'runs.json') -Encoding UTF8
}
$allSteps=@()
foreach($run in $results){$stepPath=Join-Path $run.Output 'steps.json';if(Test-Path $stepPath){$steps=Get-Content $stepPath -Raw -Encoding UTF8|ConvertFrom-Json;foreach($step in $steps){$allSteps+=[pscustomobject]@{Iteration=$run.Iteration;Action=$step.Action;Document=$step.Document;Outcome=$step.Outcome;Issue=$step.Issue;Milliseconds=$step.Milliseconds;StartTicks=$step.StartTicks;DurationTicks=$step.DurationTicks;Frequency=$step.Frequency;Expected=$step.Expected}}}}
$allSteps|Export-Csv (Join-Path $series 'steps.csv') -NoTypeInformation -Encoding UTF8
$averages=@()
foreach($group in $allSteps|Group-Object Action,Document){
    $rows=@($group.Group|Sort-Object Iteration);$complete=$count -eq 5 -and $rows.Count -eq 5 -and @($rows.Iteration|Sort-Object -Unique).Count -eq 5 -and @($rows|Where-Object Outcome -ne 'PASS').Count -eq 0
    $averages+=[pscustomobject]@{Action=$rows[0].Action;Document=$rows[0].Document;Run1=($rows|Where-Object Iteration -eq 1).Milliseconds;Run2=($rows|Where-Object Iteration -eq 2).Milliseconds;Run3=($rows|Where-Object Iteration -eq 3).Milliseconds;Run4=($rows|Where-Object Iteration -eq 4).Milliseconds;Run5=($rows|Where-Object Iteration -eq 5).Milliseconds;MeanMilliseconds=$(if($complete){($rows|Measure-Object Milliseconds -Sum).Sum/5}else{$null});ObservedMeanMilliseconds=$(if($count -eq 5 -and $rows.Count -eq 5){($rows|Measure-Object Milliseconds -Sum).Sum/5}else{$null});Comparable5of5=$complete;Outcomes=($rows.Outcome -join ';')}
}
$averages|Export-Csv (Join-Path $series 'averages.csv') -NoTypeInformation -Encoding UTF8
$success=$count -eq 5 -and @($results|Where-Object {$_.Timeout -or -not $_.Result.Passed -or -not $_.Result.OwnedPrimaryExited}).Count -eq 0
$fullAttempts=$count -eq 5 -and @($results|Where-Object {$_.Timeout -or -not $_.Result -or -not $_.Result.CompletedRoute -or -not $_.Result.OwnedPrimaryExited}).Count -eq 0
[pscustomobject]@{Series=$series;Runs=$count;CompletedBaseline=$success;FiveFullAttempts=$fullAttempts;FullScenarioMeanMilliseconds=$(if($success){($results|ForEach-Object {$_.Result.ScenarioMilliseconds}|Measure-Object -Sum).Sum/5}else{$null});ObservedFullAttemptMeanMilliseconds=$(if($fullAttempts){($results|ForEach-Object {$_.Result.ScenarioMilliseconds}|Measure-Object -Sum).Sum/5}else{$null});FailuresRetained=$true;MissingMeasurements='Worker CPU/memory, pixel parity and internal pipeline spans need additive telemetry; not zero'}|ConvertTo-Json|Set-Content (Join-Path $series 'summary.json') -Encoding UTF8
Get-Content (Join-Path $series 'summary.json') -Encoding UTF8
if($incoming -and (Get-FileHash -LiteralPath $incoming -Algorithm SHA256).Hash -ne $incomingHash){throw 'Incoming source changed; retain series for investigation'}
if((Get-FileHash -LiteralPath $runnerAssembly).Hash -ne $assemblyHash){throw 'Runner assembly changed during series; reject comparison'}
foreach($file in $integrityFiles){if((Get-FileHash -LiteralPath $file.Path -Algorithm SHA256).Hash -ne $file.Sha256){throw 'Source integrity changed during series; retain evidence'}}
[pscustomobject]@{FilesChecked=@($integrityFiles).Count;BeforeAfterUnchanged=$true;Scope=$(if(@($integrityFiles).Count){'Explicit private source manifest'}else{'NOT_CONFIGURED'})}|ConvertTo-Json|Set-Content (Join-Path $series 'source-integrity.json') -Encoding UTF8
& (Join-Path $PSScriptRoot 'Export-SeriesMeans.ps1') -SeriesDirectory $series
& (Join-Path $PSScriptRoot 'Export-TextProfile.ps1') -SeriesDirectory $series

& (Join-Path $PSScriptRoot 'Export-RouteWall.ps1') -SeriesDirectory $series
