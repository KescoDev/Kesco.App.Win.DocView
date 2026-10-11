[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$PackageDirectory,
    [string]$EvidenceDirectory=(Join-Path $env:LOCALAPPDATA 'DocView\ProfilingEvidence'),
    [string]$CorpusInventory,
    [string]$RouteConfiguration,
    [string]$ExistingIncomingFile,
    [string]$RunnerExecutable,
    [string]$SourceIntegrityManifest,
    [ValidateSet('Unknown','Managed','Native')][string]$RequestedBackend='Unknown',
    [switch]$Pilot,
    [switch]$StopOnFailure,
    [ValidateRange(30,3600)][int]$RunDeadlineSeconds=900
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
$routeModule=if($route.Module){[string]$route.Module}else{'Full'}
if($routeModule -notin @('Full','CoreGui','PhysicalResize','OutputMenus','OutputGuards','GestureSequence','CloseLifecycle')){throw 'Unknown route module'}
if($routeModule -eq 'CloseLifecycle' -and $incoming){throw 'Close lifecycle diagnostic cannot include incoming route'}
if($routeModule -eq 'PhysicalResize' -and $incoming){throw 'Physical-only invocation cannot include an incoming route'}
if($routeModule -in @('OutputMenus','OutputGuards') -and $incoming){throw 'Output-only invocation cannot include an incoming route'}
if(@($route.Documents).Count -lt 1){throw 'Route must contain existing authorized documents'}
foreach($document in $route.Documents){if($document.Id -le 0 -or $document.Pages -le 0){throw 'Invalid document ID/pages'} }
$incomingHash=if($incoming){(Get-FileHash -LiteralPath $incoming -Algorithm SHA256).Hash}else{$null}
$manifest=Get-Content -LiteralPath (Join-Path $package 'package-manifest.json') -Raw -Encoding UTF8|ConvertFrom-Json
foreach($file in $manifest.Files){
    $path=[IO.Path]::GetFullPath((Join-Path $package $file.Path))
    if(-not $path.StartsWith($package.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Manifest path escapes package'}
    if(-not (Test-Path -LiteralPath $path) -or (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $file.Sha256){throw ('Package integrity mismatch: '+$file.Path)}
}
$selection=& (Join-Path $PSScriptRoot 'Resolve-ProfileRunner.ps1') -ToolDirectory $PSScriptRoot -EvidenceDirectory $EvidenceDirectory -RunnerExecutable $RunnerExecutable
$runner=$selection.Executable;$runnerAssembly=$selection.Assembly;$assemblyHash=$selection.AssemblyHash
$null=[IO.Directory]::CreateDirectory([IO.Path]::GetFullPath($EvidenceDirectory))
$series=Join-Path ([IO.Path]::GetFullPath($EvidenceDirectory)) ('DocView-GuiProfile-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $series|Out-Null
$backendSidecar=$package+'.tiff-manifest.json';$compiledBackend='Unknown';$backendManifest=$null
if(Test-Path -LiteralPath $backendSidecar){
    $backendManifest=Get-Content -LiteralPath $backendSidecar -Raw -Encoding UTF8|ConvertFrom-Json
    if($backendManifest.SourceCommit -ne $manifest.SourceCommit -or $backendManifest.SourceTree -ne $manifest.SourceTree){throw 'Backend/package source identity mismatch'}
    foreach($file in $backendManifest.Files){$target=[IO.Path]::GetFullPath((Join-Path $package $file.Path));if(!$target.StartsWith($package.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Backend manifest path escapes package'};if(!(Test-Path -LiteralPath $target) -or (Get-FileHash -LiteralPath $target).Hash -ne $file.Sha256){throw 'Backend package hash mismatch'}}
    $compiledBackend=$backendManifest.CompiledTiffBackend
    if($RequestedBackend -ne 'Unknown' -and ($compiledBackend -ne $RequestedBackend -or $backendManifest.RequestedTiffBackend -ne $RequestedBackend)){throw 'Requested/compiled backend mismatch'}
}
$probePath=Join-Path $series 'backend-identity-probe.json'
$backendProbe=Start-Process -FilePath $runner -WindowStyle Hidden -PassThru -ArgumentList @('--probe-backend',('"'+$package+'"'),('"'+$probePath+'"'))
$probeStart=$backendProbe.StartTime.ToUniversalTime().Ticks
try{if(!$backendProbe.WaitForExit(25000)){if(!$backendProbe.HasExited -and $backendProbe.StartTime.ToUniversalTime().Ticks -eq $probeStart){$backendProbe.Kill();$null=$backendProbe.WaitForExit(5000)}}}finally{$backendProbe.Dispose()}
$identity=if(Test-Path -LiteralPath $probePath){Get-Content -LiteralPath $probePath -Raw -Encoding UTF8|ConvertFrom-Json}else{$null}
[pscustomobject]@{Requested=$RequestedBackend;Compiled=$compiledBackend;ProbedActual=$identity.Actual;ProbeKnown=[bool]$identity.Known;ProbeMatchesCompiled=($identity.Known -and $identity.Actual -eq $compiledBackend);GuiCorrelatedIdentity='UNKNOWN_UNTIL_GUI_RECEIPTS';BackendComparisonEligible=$false;SidecarHash=$(if($backendManifest){(Get-FileHash -LiteralPath $backendSidecar).Hash}else{$null})}|ConvertTo-Json|Set-Content (Join-Path $series 'backend-admission.json') -Encoding UTF8
$series|Set-Content (Join-Path $env:TEMP 'DocView-GuiProfile-series-path.txt') -Encoding UTF8
$count=if($Pilot){1}else{3}
[pscustomobject]@{SeriesId=[IO.Path]::GetFileName($series);Kind=$(if($Pilot){'PILOT_NOT_BASELINE'}else{'THREE_RUN_BASELINE'});Runs=$count;PackageSource=$manifest.SourceCommit;PackageTree=$manifest.SourceTree;ManifestHash=(Get-FileHash (Join-Path $package 'package-manifest.json')).Hash;RunnerHash=(Get-FileHash $runner).Hash;RunnerAssemblyHash=$assemblyHash;EntryScriptHash=(Get-FileHash $PSCommandPath).Hash;RouteHash=(Get-FileHash $RouteConfiguration).Hash;IncomingHash=$incomingHash;ExistingCorpusOnly=$true;OsCacheReset=$false;FullPageCache=$false;ConsoleObserver=$false;OuterDeadlineSeconds=$RunDeadlineSeconds;RunnerSelection=$selection.Selection;ResponsivenessProbe='WM_NULL every 100ms with 250ms timeout; external observer overhead'}|ConvertTo-Json -Depth 4|Set-Content (Join-Path $series 'series.json') -Encoding UTF8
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
    if($StopOnFailure -and ($timeout -or -not $result -or -not $result.Passed -or -not $result.AllRequiredActionsPassed -or -not $result.Comparable -or -not $result.OwnedPrimaryExited)){break}
}
$success=$count -eq 3 -and @($results).Count -eq $count -and @($results|Where-Object {$_.Timeout -or -not $_.Result.Passed -or -not $_.Result.AllRequiredActionsPassed -or -not $_.Result.Comparable -or -not $_.Result.OwnedPrimaryExited}).Count -eq 0
$fullAttempts=$count -eq 3 -and @($results).Count -eq $count -and @($results|Where-Object {$_.Timeout -or -not $_.Result -or -not $_.Result.CompletedRoute -or -not $_.Result.OwnedPrimaryExited}).Count -eq 0
[pscustomobject]@{Runs=$count;CompletedBaseline=$success;AllFullAttempts=$fullAttempts;FullScenarioMeanMilliseconds=$(if($success){($results|ForEach-Object {$_.Result.ScenarioMilliseconds}|Measure-Object -Average).Average}else{$null});ObservedFullAttemptMeanMilliseconds=$(if($fullAttempts){($results|ForEach-Object {$_.Result.ScenarioMilliseconds}|Measure-Object -Average).Average}else{$null});FailuresRetained=$true}|ConvertTo-Json|Set-Content (Join-Path $series 'summary.json') -Encoding UTF8
if($incoming -and (Get-FileHash -LiteralPath $incoming -Algorithm SHA256).Hash -ne $incomingHash){throw 'Incoming source changed; retain series for investigation'}
if((Get-FileHash -LiteralPath $runnerAssembly).Hash -ne $assemblyHash){throw 'Runner assembly changed during series; reject comparison'}
foreach($file in $integrityFiles){if((Get-FileHash -LiteralPath $file.Path -Algorithm SHA256).Hash -ne $file.Sha256){throw 'Source integrity changed during series; retain evidence'}}
[pscustomobject]@{FilesChecked=@($integrityFiles).Count;BeforeAfterUnchanged=$true;Scope=$(if(@($integrityFiles).Count){'Explicit private source manifest'}else{'NOT_CONFIGURED'})}|ConvertTo-Json|Set-Content (Join-Path $series 'source-integrity.json') -Encoding UTF8
& (Join-Path $PSScriptRoot 'Export-SeriesMeans.ps1') -SeriesDirectory $series
& (Join-Path $PSScriptRoot 'Export-BackendIdentity.ps1') -SeriesDirectory $series
& (Join-Path $PSScriptRoot 'Export-TextProfile.ps1') -SeriesDirectory $series

& (Join-Path $PSScriptRoot 'Export-RouteWall.ps1') -SeriesDirectory $series

& (Join-Path $PSScriptRoot 'Confirm-OwnedCleanup.ps1') -SeriesDirectory $series
