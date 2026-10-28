param(
    [Parameter(Mandatory)][string] $RequestFile,
    [ValidateRange(5,28)][int] $DeadlineSeconds = 28
)
$ErrorActionPreference = 'Stop'
# Root must coordinate the visible desktop and target ownership before invoking this wrapper.
# This wrapper owns ONLY the driver, never closes or kills the target application.
$requestPath = [IO.Path]::GetFullPath($RequestFile)
if ($requestPath -notmatch '^C:\\Dev\\StandRecovery-[^\\]+\\' -or $requestPath.Contains('"')) { throw 'Absolute root-owned QA request required.' }
$request = Get-Content -LiteralPath $requestPath -Raw | ConvertFrom-Json
$output = [IO.Path]::GetFullPath($request.OutputDirectory)
if ($output -notmatch '^C:\\Dev\\StandRecovery-[^\\]+\\' -or (Test-Path -LiteralPath $output)) { throw 'New root-owned QA output required.' }
$exe = Join-Path $PSScriptRoot 'bin/tiff/Native/Release/net10.0-windows/InteractionDriver.exe'
if (-not (Test-Path -LiteralPath $exe)) { throw 'Build the pinned Native Release driver first.' }
$start = [Diagnostics.ProcessStartInfo]::new($exe)
$start.ArgumentList.Add($requestPath)
$start.UseShellExecute = $false
$start.CreateNoWindow = $true
$start.RedirectStandardOutput = $true
$start.RedirectStandardError = $true
$driver = [Diagnostics.Process]::new()
$driver.StartInfo = $start
$timedOut = $false
try {
    $null = $driver.Start()
    $ownedPid = $driver.Id
    $stdout = $driver.StandardOutput.ReadToEndAsync()
    $stderr = $driver.StandardError.ReadToEndAsync()
    if (-not $driver.WaitForExit($DeadlineSeconds * 1000)) {
        $timedOut = $true
        $driver.Kill($true)
        if (-not $driver.WaitForExit(1000)) { throw 'Owned driver failed to exit after deadline; target untouched.' }
    }
    [IO.Directory]::CreateDirectory($output) | Out-Null
    [IO.File]::WriteAllText((Join-Path $output 'stdout.txt'), $stdout.GetAwaiter().GetResult())
    [IO.File]::WriteAllText((Join-Path $output 'stderr.txt'), $stderr.GetAwaiter().GetResult())
    [ordered]@{
        SchemaVersion = 1; DriverPid = $ownedPid; DeadlineSeconds = $DeadlineSeconds; TimedOut = $timedOut
        ExitCode = $driver.ExitCode; RequestFile = $requestPath; TargetCleanupByDriverSupervisor = $false
        Status = $(if ($timedOut) { 'TIMED_OUT_INCOMPLETE' } elseif ($driver.ExitCode -eq 0) { 'OBSERVED_REQUIRES_REVIEW' } else { 'FAILED_OR_PARTIAL' })
    } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $output 'driver-supervisor.json') -Encoding utf8
    if ($timedOut -or $driver.ExitCode -ne 0) { throw 'Interaction driver incomplete; inspect retained evidence. No behavioral PASS inferred.' }
} finally { $driver.Dispose() }
