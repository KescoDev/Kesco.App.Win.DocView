param(
 [Parameter(Mandatory)][string]$OutputDirectory,
 [ValidateSet('Synthetic','CorpusIntegration')][string]$Suite='Synthetic',
 [ValidateNotNullOrEmpty()][ValidateSet('Native','Managed')][string[]]$Backends=@('Native','Managed'),
 [string]$CorpusFixturePath
)
$ErrorActionPreference='Stop'
$fixtureSha='6240849D56ECF666C0F9B661037944E89FC7B5B8F8FDB0659D1FE617D4CACFBA'
if (![IO.Path]::IsPathFullyQualified($OutputDirectory) -or (Test-Path -LiteralPath $OutputDirectory)) { throw 'A new absolute evidence directory is required.' }
if ($Suite -eq 'CorpusIntegration') {
 if (!$CorpusFixturePath -or ![IO.Path]::IsPathFullyQualified($CorpusFixturePath) -or !(Test-Path -LiteralPath $CorpusFixturePath -PathType Leaf)) { throw 'CorpusIntegration requires an explicit existing absolute -CorpusFixturePath; absent fixtures are failures, never skipped.' }
 if ((Get-Item -LiteralPath $CorpusFixturePath).Length -gt 64MB -or (Get-FileHash -LiteralPath $CorpusFixturePath).Hash -ne $fixtureSha) { throw 'CorpusIntegration requires the documented exact 00011555.TIF SHA256, at most64MiB.' }
} elseif ($CorpusFixturePath) { throw 'Synthetic does not accept a corpus fixture.' }
$jobs=if ($Suite -eq 'Synthetic') {
 @(@{Project='DensityTests/DensityTests.csproj';Filter='FullyQualifiedName~TiffDensityTests|FullyQualifiedName~TiffPaletteAdmissionTests';Expected=70},
   @{Project='MetadataTests/MetadataTests.csproj';Filter='FullyQualifiedName~YcbcrMetadataTests';Expected=21},
   @{Project='GrayJpegTests/GrayJpegTests.csproj';Filter='FullyQualifiedName~GrayJpegCompatibilityTests';Expected=15})
} else { @(@{Project='CorpusIntegrationTests/CorpusIntegrationTests.csproj';Filter='Category=C65CorpusIntegration';Expected=1}) }
$null=New-Item -ItemType Directory -Path $OutputDirectory
$results=@()
try {
 foreach ($backend in $Backends | Select-Object -Unique) { foreach ($job in $jobs) {
  $name=([IO.Path]::GetFileNameWithoutExtension($job.Project))+'-'+$backend
  $directory=Join-Path $OutputDirectory $name; $null=New-Item -ItemType Directory -Path $directory
  $start=[Diagnostics.ProcessStartInfo]::new('dotnet'); $start.UseShellExecute=$false; $start.CreateNoWindow=$true
  $start.RedirectStandardOutput=$true; $start.RedirectStandardError=$true
  $start.Environment['PSModulePath']=Join-Path $env:WINDIR 'System32/WindowsPowerShell/v1.0/Modules'
  if ($Suite -eq 'CorpusIntegration') { $start.Environment['DOCVIEW_C65_YCBCR_FIXTURE']=$CorpusFixturePath }
  else { $null=$start.Environment.Remove('DOCVIEW_C65_YCBCR_FIXTURE') }
  $arguments=@('test',(Join-Path $PSScriptRoot $job.Project),'-c','Release',('-p:DocViewTiffBackend='+$backend),'-p:DocViewSkipPublishedWorkers=true',
   '--filter',$job.Filter,'--logger','trx;LogFileName=results.trx','--results-directory',$directory,'--verbosity','quiet')
  foreach ($argument in $arguments) { $start.ArgumentList.Add($argument) }
  $process=[Diagnostics.Process]::new(); $process.StartInfo=$start
  try {
   $null=$process.Start(); $pidOwned=$process.Id
   $stdout=$process.StandardOutput.ReadToEndAsync(); $stderr=$process.StandardError.ReadToEndAsync()
   $timedOut=!$process.WaitForExit(180000)
   if ($timedOut) { $process.Kill($true); $process.WaitForExit() }
   [IO.File]::WriteAllText((Join-Path $directory 'stdout.txt'),$stdout.GetAwaiter().GetResult())
   [IO.File]::WriteAllText((Join-Path $directory 'stderr.txt'),$stderr.GetAwaiter().GetResult())
   $record=[ordered]@{Suite=$Suite;Backend=$backend;Project=$job.Project;Filter=$job.Filter;Arguments=$arguments;Pid=$pidOwned;TimedOut=$timedOut;ExitCode=$process.ExitCode;DeadlineSeconds=180;Sql=$false;Gui=$false;WorkerBuild=$false}
   $record|ConvertTo-Json -Depth 5|Set-Content -LiteralPath (Join-Path $directory 'supervisor.json') -Encoding utf8
   if ($timedOut -or $process.ExitCode -ne 0) { throw "Targeted TIFF regression job failed: $directory" }
   [xml]$trx=Get-Content -LiteralPath (Join-Path $directory 'results.trx') -Raw
   $counts=$trx.TestRun.ResultSummary.Counters
   if ([int]$counts.total -ne $job.Expected -or [int]$counts.passed -ne $job.Expected -or [int]$counts.failed -ne 0 -or [int]$counts.notExecuted -ne 0) { throw "Missing, skipped or unexpected cases in $directory; expected $($job.Expected)." }
   $results+= [ordered]@{Backend=$backend;Project=$job.Project;Passed=[int]$counts.passed;Failed=[int]$counts.failed;Skipped=[int]$counts.notExecuted;Trx=(Join-Path $directory 'results.trx')}
  } finally { $process.Dispose() }
 } }
 if ($Suite -eq 'CorpusIntegration' -and (Get-FileHash -LiteralPath $CorpusFixturePath).Hash -ne $fixtureSha) { throw 'Corpus fixture changed during integration tests.' }
 [ordered]@{Suite=$Suite;Passed=$true;CorpusRequired=($Suite -eq 'CorpusIntegration');CorpusFixturePath=$CorpusFixturePath;CorpusSha256=$(if ($Suite -eq 'CorpusIntegration') {$fixtureSha} else {$null});Jobs=$results} |
  ConvertTo-Json -Depth 7|Set-Content -LiteralPath (Join-Path $OutputDirectory 'summary.json') -Encoding utf8
 $results|ForEach-Object { [pscustomobject]$_ }|Format-Table Backend,Project,Passed,Failed,Skipped
} catch {
 [ordered]@{Suite=$Suite;Passed=$false;Failure=$_.Exception.Message;CompletedJobs=$results}|ConvertTo-Json -Depth 7|Set-Content -LiteralPath (Join-Path $OutputDirectory 'failure.json') -Encoding utf8
 throw
}
