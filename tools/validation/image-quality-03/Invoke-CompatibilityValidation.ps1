[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$PackageDirectory,[Parameter(Mandatory=$true)][string]$FixtureDirectory,[Parameter(Mandatory=$true)][string]$RunnerExecutable,[Parameter(Mandatory=$true)][string]$OracleExecutable,[Parameter(Mandatory=$true)][string]$EvidenceDirectory)
$ErrorActionPreference='Stop'
$series=Join-Path ([IO.Path]::GetFullPath($EvidenceDirectory)) ('Compatibility-'+[guid]::NewGuid().ToString('N'));$null=[IO.Directory]::CreateDirectory($series)
$manifestPath=Join-Path $PackageDirectory 'package-manifest.json';$manifest=Get-Content $manifestPath -Raw -Encoding UTF8|ConvertFrom-Json
foreach($file in $manifest.Files){$target=[IO.Path]::GetFullPath((Join-Path $PackageDirectory $file.Path));if(!$target.StartsWith([IO.Path]::GetFullPath($PackageDirectory).TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase) -or !(Test-Path -LiteralPath $target) -or (Get-FileHash $target).Hash -ne $file.Sha256){throw 'Package inventory integrity failure'}}
[pscustomobject]@{Module='SmallCompatibility';PackageSource=$manifest.SourceCommit;PackageTree=$manifest.SourceTree;ManifestSha256=(Get-FileHash $manifestPath).Hash;WorkerSha256=(Get-FileHash (Join-Path $PackageDirectory 'ImagingWorker/DocView.Imaging.Worker.exe')).Hash;RunnerSha256=(Get-FileHash $RunnerExecutable).Hash;OracleSha256=(Get-FileHash $OracleExecutable).Hash;RunsPerCase=3;Scope='Small worker correctness; not displayed WPF, archive authorization or pure library performance';Tolerance='Declared per fixture before execution';ActualBackendProtocol='Not supplied by content probe; immutable worker hash recorded'}|ConvertTo-Json|Set-Content (Join-Path $series 'series.json') -Encoding UTF8
function Invoke-Finite([string]$exe,[string[]]$arguments,[string]$log){
 $timer=[Diagnostics.Stopwatch]::StartNew();$p=Start-Process -FilePath $exe -WindowStyle Hidden -PassThru -ArgumentList $arguments -RedirectStandardOutput ($log+'.stdout') -RedirectStandardError ($log+'.stderr');$null=$p.Handle;$start=$p.StartTime.ToUniversalTime().Ticks
 try{if(!$p.WaitForExit(60000)){throw 'Owned probe deadline'};if($p.ExitCode -ne 0){throw ('Owned probe exit '+$p.ExitCode)};return $timer.Elapsed.TotalMilliseconds}finally{if(!$p.HasExited -and $p.StartTime.ToUniversalTime().Ticks -eq $start){$p.Kill();if(!$p.WaitForExit(5000)){throw 'Owned probe cleanup unconfirmed'}};$p.Dispose()}
}
$rows=New-Object 'Collections.Generic.List[object]'
foreach($case in (Get-Content (Join-Path $FixtureDirectory 'compatibility-fixtures.json') -Raw -Encoding UTF8|ConvertFrom-Json)){
 $facts=Get-Content $case.Fixture -Raw -Encoding UTF8|ConvertFrom-Json
 if((Get-FileHash $case.Path).Hash -ne $facts.SourceSha256){throw 'Fixture integrity failure'}
 foreach($ratio in @(1,3)){
  if($case.Format -eq 'PDF' -and $ratio -eq 3){continue}
  $w=[int]($case.Width/$ratio);$h=[int]($case.Height/$ratio)
  foreach($iteration in 1..3){
   $key=$facts.Name+'-'+$ratio+'-'+$iteration;$frame=Join-Path $series ($key+'-frame-private.json');$receipt=Join-Path $series ($key+'-comparison.json');$elapsed=$null;$metric=$null;$errorText='';$outcome='ERROR'
   try{$elapsed=Invoke-Finite $RunnerExecutable @('--content-probe',('"'+$PackageDirectory+'"'),('"'+$case.Path+'"'),'1',$case.Format,('"'+$frame+'"'),[string]$w,[string]$h) (Join-Path $series $key);$null=Invoke-Finite $OracleExecutable @('--compare-compatibility',('"'+$case.Fixture+'"'),('"'+$frame+'"'),('"'+$receipt+'"')) (Join-Path $series ($key+'-oracle'));$metric=Get-Content $receipt -Raw|ConvertFrom-Json;$outcome=if($metric.Matches){'PASS'}else{'FAIL'}}catch{$errorText=$_.Exception.GetType().Name+': '+$_.Exception.Message}
   $rows.Add([pscustomobject]@{Case=$facts.Name;Ratio=$ratio;Iteration=$iteration;Outcome=$outcome;ObservedProcessColdMilliseconds=$elapsed;MaximumError=$metric.MaximumError;FailedChannels=$metric.FailedChannels;AlphaErrors=$metric.AlphaErrors;Reason=$errorText})
   $rows|Export-Csv (Join-Path $series 'observations.csv') -NoTypeInformation -Encoding UTF8
  }
 }
 if((Get-FileHash $case.Path).Hash -ne $facts.SourceSha256){throw 'Fixture changed during probe'}
}
$means=foreach($group in $rows|Group-Object Case,Ratio){$items=@($group.Group|Sort-Object Iteration);$pass=$items.Count -eq 3 -and @($items|Where-Object Outcome -ne PASS).Count -eq 0;[pscustomobject]@{Case=$items[0].Case;Ratio=$items[0].Ratio;Outcomes=$items.Outcome -join ';';MeanMilliseconds=$(if($pass){($items|Measure-Object ObservedProcessColdMilliseconds -Average).Average}else{$null});Scope='Inclusive cold worker request; not codec-only or GUI'}}
$means|Export-Csv (Join-Path $series 'means.csv') -NoTypeInformation -Encoding UTF8
$series
