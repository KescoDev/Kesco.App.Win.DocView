param([Parameter(Mandatory)][string] $RequestFile)
$ErrorActionPreference = 'Stop'
$requestPath = [IO.Path]::GetFullPath($RequestFile)
if ($requestPath -notmatch '^C:\\Dev\\StandRecovery-[^\\]+\\' -or -not [IO.Path]::IsPathFullyQualified($RequestFile)) { throw 'Absolute root-owned QA request required.' }
$request = Get-Content -LiteralPath $requestPath -Raw | ConvertFrom-Json
$output = [IO.Path]::GetFullPath($request.OutputDirectory)
if ($output -notmatch '^C:\\Dev\\StandRecovery-[^\\]+\\' -or (Test-Path -LiteralPath $output)) { throw 'Fresh root-owned output required.' }
$exe = Join-Path $PSScriptRoot 'bin/tiff/Native/Release/net10.0-windows/OwnedFixtureRunner.exe'
if (-not (Test-Path -LiteralPath $exe)) { throw 'Build Native Release owned fixture runner first.' }
$start = [Diagnostics.ProcessStartInfo]::new($exe)
$start.ArgumentList.Add($requestPath)
$start.UseShellExecute = $false
$start.CreateNoWindow = $true
$start.WorkingDirectory = $PSScriptRoot
$runner = [Diagnostics.Process]::new()
$runner.StartInfo = $start
try {
    $null = $runner.Start()
    $runnerPid = $runner.Id
    $runnerStart = $runner.StartTime.ToUniversalTime().ToString('O')
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $ownerPath = Join-Path $output 'owner.json'
    $resultPath = Join-Path $output 'result.json'
    while ($watch.Elapsed.TotalSeconds -lt 10) {
        if (Test-Path -LiteralPath $ownerPath) {
            $owner = Get-Content -LiteralPath $ownerPath -Raw | ConvertFrom-Json
            if ($owner.RunnerPid -ne $runnerPid) { throw 'Runner owner identity mismatch.' }
            [pscustomobject]@{ SchemaVersion=1; RunnerPid=$runnerPid; RunnerStartedUtc=$runnerStart; OwnerFile=$ownerPath; ResultFile=$resultPath; FixturePid=$owner.Pid; ReturnedEarly=$true; TargetCleanup='Only assigned owned Job Object tree'; BehavioralAcceptance='OPEN' }
            return
        }
        if ($runner.HasExited) {
            if (Test-Path -LiteralPath $resultPath) { throw "Owned runner failed or completed before owner receipt was returned; inspect $resultPath" }
            throw "Owned runner exited before owner receipt, exit $($runner.ExitCode). Inspect request validation and fresh output."
        }
        Start-Sleep -Milliseconds 50
    }
    # Do not kill a runner that may be between CreateProcess and AssignProcessToJobObject.
    # It retains its own deadline and exact-handle startup cleanup; parent must observe the outcome.
    throw "No owner receipt within 10 seconds; runner $runnerPid remains responsible for startup/tree cleanup. Inspect $output and exact runner identity."
} finally { $runner.Dispose() }
