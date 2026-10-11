[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$PackageDirectory,[string]$EvidenceDirectory=(Join-Path $env:LOCALAPPDATA 'DocView\QualityEvidence'),[string]$RunnerExecutable=(Join-Path $PSScriptRoot 'Runner/Runner.exe'),[string]$OracleExecutable=(Join-Path $PSScriptRoot 'Oracle/Oracle.exe'),[string]$FixtureDirectory=(Join-Path $PSScriptRoot 'fixtures'))
$ErrorActionPreference='Stop'
if(Test-Path (Join-Path $PSScriptRoot 'toolkit-manifest.json')){
 $toolkit=Get-Content (Join-Path $PSScriptRoot 'toolkit-manifest.json') -Raw -Encoding UTF8|ConvertFrom-Json
 foreach($file in $toolkit.Files){$target=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot $file.Path));if(!$target.StartsWith($PSScriptRoot.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Toolkit inventory escapes root'};if(!(Test-Path -LiteralPath $target) -or (Get-FileHash $target).Hash -ne $file.Sha256){throw 'Toolkit inventory hash mismatch'}}
}
$culture=[Globalization.CultureInfo]::InvariantCulture
[Threading.Thread]::CurrentThread.CurrentCulture=$culture
foreach($path in @($RunnerExecutable,$OracleExecutable,$FixtureDirectory)){if(!(Test-Path -LiteralPath $path)){throw 'Explicit validation executable/fixture path absent; no stale fallback'}}
$series=Join-Path ([IO.Path]::GetFullPath($EvidenceDirectory)) ('DocView-Quality03-'+[guid]::NewGuid().ToString('N'));$null=[IO.Directory]::CreateDirectory($series)
$manifestPath=Join-Path $PackageDirectory 'package-manifest.json';$manifest=Get-Content $manifestPath -Raw -Encoding UTF8|ConvertFrom-Json
foreach($file in $manifest.Files){$target=[IO.Path]::GetFullPath((Join-Path $PackageDirectory $file.Path));if(!$target.StartsWith([IO.Path]::GetFullPath($PackageDirectory).TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Package inventory escapes root'};if(!(Test-Path -LiteralPath $target) -or (Get-FileHash $target).Hash -ne $file.Sha256){throw 'Package inventory hash mismatch'}}
[pscustomobject]@{Kind='SMALL_ANALYTICAL_CORRECTNESS_AND_PROCESS_COLD_REQUEST_OBSERVATIONS_NOT_GUI_BASELINE';PackageSource=$manifest.SourceCommit;PackageTree=$manifest.SourceTree;PackageManifestSha256=(Get-FileHash $manifestPath).Hash;WorkerSha256=(Get-FileHash (Join-Path $PackageDirectory 'ImagingWorker/DocView.Imaging.Worker.exe')).Hash;RuntimeBackend='UNKNOWN_UNTIL_ACTUAL_IDENTITY_PROTOCOL';RunnerSha256=(Get-FileHash $RunnerExecutable).Hash;RunnerAssemblySha256=(Get-FileHash (Join-Path (Split-Path $RunnerExecutable) 'Runner.dll')).Hash;OracleSha256=(Get-FileHash $OracleExecutable).Hash;Tolerance='Absolute channel error <=0.500001, nearest-byte rounding';RunsPerCase=3;OsCacheReset=$false;TimingScope='Before Start-Process through actual owned exit; inclusive launch IPC return and shutdown, not pure codec';IndependentReference='Owned exact integer pixel overlap oracle; production downsampler never called in oracle'}|ConvertTo-Json|Set-Content (Join-Path $series 'series.json') -Encoding UTF8
function Invoke-OwnedFinite([string]$executable,[string[]]$arguments,[string]$stderrPath){
 $clock=[Diagnostics.Stopwatch]::StartNew();$p=Start-Process -FilePath $executable -WindowStyle Hidden -PassThru -ArgumentList $arguments -RedirectStandardError $stderrPath -RedirectStandardOutput ($stderrPath+'.stdout');$null=$p.Handle;$start=$p.StartTime.ToUniversalTime().Ticks
 try{if(!$p.WaitForExit(60000)){if(!$p.HasExited -and $p.StartTime.ToUniversalTime().Ticks -eq $start){$p.Kill();$null=$p.WaitForExit(5000)};throw 'Owned validation invocation deadline'};if($null -eq $p.ExitCode -or $p.ExitCode -ne 0){throw ('Owned validation invocation failed; ExitCode='+$p.ExitCode)};return $clock.Elapsed.TotalMilliseconds}finally{if(!$p.HasExited -and $p.StartTime.ToUniversalTime().Ticks -eq $start){$p.Kill();$null=$p.WaitForExit(5000)};$p.Dispose()}
}
$observations=New-Object 'Collections.Generic.List[object]'
foreach($fixture in Get-ChildItem -LiteralPath $FixtureDirectory -Filter '*.json' -File|Where-Object Name -ne 'fixtures.json'){
 $facts=Get-Content $fixture.FullName -Raw -Encoding UTF8|ConvertFrom-Json;$source=[IO.Path]::ChangeExtension($fixture.FullName,'.tif')
 if((Get-FileHash $source).Hash -ne $facts.TiffSha256){throw 'Analytical fixture integrity mismatch'}
 foreach($size in @(@{Width=11;Height=7},@{Width=17;Height=5},@{Width=33;Height=19})){
  foreach($iteration in 1..3){
   $key=$fixture.BaseName+'-'+$size.Width+'x'+$size.Height+'-'+$iteration;$frame=Join-Path $series ($key+'-frame-private.json');$comparison=Join-Path $series ($key+'-comparison.json');$outcome='OBSERVED';$elapsed=$null;$metric=$null;$frameFacts=$null;$reason=''
   try{
    $elapsed=Invoke-OwnedFinite $RunnerExecutable @('--content-probe',('"'+$PackageDirectory+'"'),('"'+$source+'"'),'1','TIF',('"'+$frame+'"'),[string]$size.Width,[string]$size.Height) (Join-Path $series ($key+'-stderr-private.txt'))
    $null=Invoke-OwnedFinite $OracleExecutable @('--compare',('"'+$fixture.FullName+'"'),('"'+$frame+'"'),('"'+$comparison+'"')) (Join-Path $series ($key+'-oracle-stderr.txt'))
    $metric=Get-Content $comparison -Raw -Encoding UTF8|ConvertFrom-Json
    $frameFacts=Get-Content $frame -Raw -Encoding UTF8|ConvertFrom-Json
   }catch{$outcome='ERROR';$reason=$_.Exception.GetType().Name+':'+$_.Exception.Message}
   $accounting=$frameFacts.OwnedResources.JobAccounting;$workerSamples=@($frameFacts.OwnedResources.Processes|Where-Object Name -eq 'DocView.Imaging.Worker')
   $observations.Add([pscustomobject]@{Case=$fixture.BaseName;RequestedWidth=$size.Width;RequestedHeight=$size.Height;ActualWidth=$metric.Width;ActualHeight=$metric.Height;Iteration=$iteration;Outcome=$outcome;ObservedProcessColdMilliseconds=$elapsed;MatchesAreaOracle=$metric.MatchesAreaOracle;MeanIntensityError=$metric.MeanAbsoluteIntensityError;MaximumIntensityError=$metric.MaximumIntensityError;ChannelsOutsideTolerance=$metric.ChannelsOutsideRoundingTolerance;ReferenceContrast=$metric.ReferenceContrast;ActualContrast=$metric.ActualContrast;KnownThinLineRetained=$metric.KnownThinLineRetained;NonopaquePixels=$metric.NonopaquePixels;OwnJobCpuMilliseconds=$(if($accounting.Available){$accounting.CpuMilliseconds}else{$null});OwnJobPeakCommittedBytes=$(if($accounting.Available){$accounting.PeakJobCommittedBytes}else{$null});OwnJobProcessCount=$(if($accounting.Available){$accounting.TotalProcesses}else{$null});ObservedWorkerPeakWorkingSetBytes=$(if($workerSamples.Count){($workerSamples|Measure-Object PeakWorkingSetBytes -Maximum).Maximum}else{$null});ObservedWorkerPeakHandles=$(if($workerSamples.Count){($workerSamples|Measure-Object PeakHandles -Maximum).Maximum}else{$null});ResourceScope='Own job CPU includes startup/runtime/console; commit is not working set; sampled peaks can miss short-lived work; not codec CPU';Reason=$reason})
   $observations|Export-Csv (Join-Path $series 'observations.csv') -NoTypeInformation -Encoding UTF8
  }
 }
}
$means=foreach($group in $observations|Group-Object Case,RequestedWidth,RequestedHeight){$rows=@($group.Group|Sort-Object Iteration);$complete=$rows.Count -eq 3 -and @($rows|Where-Object Outcome -ne OBSERVED).Count -eq 0;[pscustomobject]@{Case=$rows[0].Case;RequestedWidth=$rows[0].RequestedWidth;RequestedHeight=$rows[0].RequestedHeight;Run1=$rows[0].ObservedProcessColdMilliseconds;Run2=$rows[1].ObservedProcessColdMilliseconds;Run3=$rows[2].ObservedProcessColdMilliseconds;ObservedArithmeticMeanMs=$(if($complete){($rows|Measure-Object ObservedProcessColdMilliseconds -Average).Average}else{$null});AllThreeMatchAreaOracle=($complete -and @($rows|Where-Object {!$_.MatchesAreaOracle}).Count -eq 0);Outcomes=($rows.Outcome -join ';');Scope='Individual cold worker requests; not three full GUI routes; OS cache unchanged; not pure library duration'}}
$means|Export-Csv (Join-Path $series 'means.csv') -NoTypeInformation -Encoding UTF8
$series
