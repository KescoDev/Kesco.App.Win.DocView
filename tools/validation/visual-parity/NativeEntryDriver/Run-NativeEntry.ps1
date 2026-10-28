param([Parameter(Mandatory)][string]$RequestFile)
$ErrorActionPreference='Stop'
if(-not [IO.Path]::IsPathFullyQualified($RequestFile)){throw 'Absolute QA request required.'}
$requestPath=[IO.Path]::GetFullPath($RequestFile)
if($requestPath -notmatch '^C:\\Dev\\StandRecovery-[^\\]+\\'){throw 'Root-owned QA request required.'}
$request=Get-Content -LiteralPath $requestPath -Raw|ConvertFrom-Json
$output=[IO.Path]::GetFullPath($request.OutputDirectory)
if($output -notmatch '^C:\\Dev\\StandRecovery-[^\\]+\\' -or (Test-Path -LiteralPath $output)){throw 'Fresh QA output required.'}
$start=[Diagnostics.ProcessStartInfo]::new((Join-Path $PSScriptRoot 'bin/tiff/Native/Release/net10.0-windows/NativeEntryDriver.exe'))
$start.ArgumentList.Add($requestPath);$start.UseShellExecute=$false;$start.CreateNoWindow=$true
$driver=[Diagnostics.Process]::new();$driver.StartInfo=$start
try{
    $null=$driver.Start();$ownedPid=$driver.Id;$timeout=-not $driver.WaitForExit(28000)
    if($timeout){$driver.Kill($true);if(-not $driver.WaitForExit(1000)){throw 'Owned input driver failed to exit; native app untouched.'}}
    [IO.Directory]::CreateDirectory($output)|Out-Null
    [ordered]@{SchemaVersion=1;DriverPid=$ownedPid;TimedOut=$timeout;DeadlineSeconds=28;ExitCode=$driver.ExitCode;NativeApplicationKilled=$false;Status=$(if($timeout){'TIMED_OUT_INCOMPLETE'}elseif($driver.ExitCode -eq 3){'BLOCKED_NATIVE_EWS_UNCONFIGURED'}elseif($driver.ExitCode -eq 0){'OBSERVED_OR_DISPATCHED_REQUIRES_REVIEW'}else{'FAILED_OR_PARTIAL'})}|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $output 'driver-supervisor.json') -Encoding utf8
    if($timeout -or $driver.ExitCode -ne 0){throw 'Native entry driver incomplete/blocked; inspect receipts; no retry or foreign-owner fallback.'}
}finally{$driver.Dispose()}
