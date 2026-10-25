param([Parameter(Mandatory)][string]$Source,[Parameter(Mandatory)][ValidateRange(0,1)][int]$QuarterTurns,[Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference='Stop'
foreach($path in @($Source,$OutputDirectory)){if(![IO.Path]::IsPathFullyQualified($path)){throw 'Absolute paths required.'}}
if(Test-Path -LiteralPath $OutputDirectory){throw 'Fresh owned output directory required.'}
$exe=Join-Path $PSScriptRoot 'bin/tiff/Native/Release/net10.0/MetadataCases.exe'
$start=[Diagnostics.ProcessStartInfo]::new($exe);$start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
foreach($argument in @($Source,$QuarterTurns.ToString(),$OutputDirectory)){$start.ArgumentList.Add($argument)}
$process=[Diagnostics.Process]::new();$process.StartInfo=$start
try{
 $null=$process.Start();$ownedPid=$process.Id;$stdout=$process.StandardOutput.ReadToEndAsync();$stderr=$process.StandardError.ReadToEndAsync()
 $timedOut=!$process.WaitForExit(90000)
 if($timedOut){$process.Kill($true);$process.WaitForExit()}
 [IO.Directory]::CreateDirectory($OutputDirectory)|Out-Null
 [IO.File]::WriteAllText((Join-Path $OutputDirectory 'stdout.txt'),$stdout.GetAwaiter().GetResult());[IO.File]::WriteAllText((Join-Path $OutputDirectory 'stderr.txt'),$stderr.GetAwaiter().GetResult())
 [ordered]@{Pid=$ownedPid;ExitCode=$process.ExitCode;TimedOut=$timedOut;DeadlineSeconds=90;KillScope='Only owned process tree';Source=$Source;QuarterTurns=$QuarterTurns}|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $OutputDirectory 'supervisor.json')
 if($timedOut-or $process.ExitCode-ne 0){throw "Direct native metadata case failed: $OutputDirectory"}
}finally{$process.Dispose()}
