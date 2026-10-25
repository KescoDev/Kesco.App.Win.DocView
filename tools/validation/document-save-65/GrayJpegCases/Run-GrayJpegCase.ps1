param([Parameter(Mandatory)][string]$WorkerPin,[Parameter(Mandatory)][ValidateSet('actual','authored-good','authored-truncated')][string]$Case,[Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference='Stop'
foreach($path in @($WorkerPin,$OutputDirectory)){if(![IO.Path]::IsPathFullyQualified($path)){throw 'Absolute manifest/output required.'}}
if(Test-Path -LiteralPath $OutputDirectory){throw 'Fresh output directory required.'}
$exe=Join-Path $PSScriptRoot 'bin/tiff/Native/Release/net10.0/GrayJpegCases.exe'
$start=[Diagnostics.ProcessStartInfo]::new($exe);$start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
foreach($argument in @($WorkerPin,$Case,$OutputDirectory)){$start.ArgumentList.Add($argument)}
$process=[Diagnostics.Process]::new();$process.StartInfo=$start
try{$null=$process.Start();$owned=$process.Id;$stdout=$process.StandardOutput.ReadToEndAsync();$stderr=$process.StandardError.ReadToEndAsync();$timeout=!$process.WaitForExit(90000);if($timeout){$process.Kill($true);$process.WaitForExit()};[IO.Directory]::CreateDirectory($OutputDirectory)|Out-Null;[IO.File]::WriteAllText((Join-Path $OutputDirectory stdout.txt),$stdout.GetAwaiter().GetResult());[IO.File]::WriteAllText((Join-Path $OutputDirectory stderr.txt),$stderr.GetAwaiter().GetResult());[ordered]@{Pid=$owned;ExitCode=$process.ExitCode;TimedOut=$timeout;DeadlineSeconds=90;KillScope='Only owned diagnostic process tree';WorkerPin=$WorkerPin;Case=$Case;SqlCalls=0;ArchiveWrites=0}|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $OutputDirectory supervisor.json);if($timeout-or$process.ExitCode-ne 0){throw 'Gray JPEG IPC diagnostic failed; evidence retained.'}}finally{$process.Dispose()}
