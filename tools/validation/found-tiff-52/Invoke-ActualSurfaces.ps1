param(
    [ValidateSet('Managed','Native')][string]$Backend = 'Managed',
    [Parameter(Mandatory=$true)][string]$OutputDirectory,
    [string]$WorkerPath,
    [int]$TimeoutSeconds = 300,
    [switch]$EditorRetryOnly
)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
if (-not $WorkerPath) { $WorkerPath = Join-Path $repo "src/DocView.Imaging.Worker/bin/tiff/$Backend/Release/net10.0/win-x64/DocView.Imaging.Worker.exe" }
$WorkerPath = (Resolve-Path -LiteralPath $WorkerPath).Path
$probe = Join-Path $PSScriptRoot "Probe/bin/tiff/$Backend/Release/net10.0-windows/Probe.exe"
if (-not (Test-Path -LiteralPath $probe)) { throw 'Build Probe with DocViewSkipPublishedWorkers=true first.' }
$null = New-Item -ItemType Directory -Path $OutputDirectory -Force
$OutputDirectory = (Resolve-Path -LiteralPath $OutputDirectory).Path
$info = New-Object System.Diagnostics.ProcessStartInfo
$info.FileName = $probe
$info.Arguments = '"' + $WorkerPath + '" "' + $OutputDirectory + '" ' + $Backend
if ($EditorRetryOnly) { $info.Arguments += ' --editor-retry-only' }
$info.UseShellExecute = $false
$info.CreateNoWindow = $true
$info.RedirectStandardOutput = $true
$info.RedirectStandardError = $true
$process = New-Object System.Diagnostics.Process
$process.StartInfo = $info
$started = $false
$ownedChildren = @{}
try {
    $started = $process.Start()
    $ownedStart = $process.StartTime
    $ownedSession = $process.SessionId
    $stdout = $process.StandardOutput.ReadToEndAsync()
    $stderr = $process.StandardError.ReadToEndAsync()
    $end = [DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
    while (-not $process.WaitForExit(1000)) {
        # Capture only direct children while the live Process object proves this parent's identity.
        Get-CimInstance Win32_Process -Filter "ParentProcessId=$($process.Id)" | ForEach-Object {
            if (-not $process.HasExited -and $_.SessionId -eq $ownedSession -and $_.CreationDate -ge $ownedStart) {
                $ownedChildren[$_.ProcessId] = $_.CreationDate
            }
        }
        if ([DateTime]::UtcNow -ge $end) { throw 'Owned B52 surface probe timed out.' }
    }
    [IO.File]::WriteAllText((Join-Path $OutputDirectory 'stdout.txt'), $stdout.GetAwaiter().GetResult())
    [IO.File]::WriteAllText((Join-Path $OutputDirectory 'stderr.txt'), $stderr.GetAwaiter().GetResult())
    if ($process.ExitCode -ne 0) { throw "Owned probe failed: $($process.ExitCode). See proof.json." }
    $receipt = Get-Content -LiteralPath (Join-Path $OutputDirectory 'proof.json') -Raw | ConvertFrom-Json
    if (-not $receipt.Passed) { throw 'Actual surface receipt failed.' }
    Write-Output "ACTUAL_SURFACES_PASS $Backend"
}
finally {
    if ($started -and -not $process.HasExited) { $process.Kill(); $process.WaitForExit() }
    $process.Dispose()
    foreach ($child in $ownedChildren.Keys) {
        $current = Get-CimInstance Win32_Process -Filter "ProcessId=$child"
        if ($current -and $current.CreationDate -eq $ownedChildren[$child]) {
            $result = Invoke-CimMethod -InputObject $current -MethodName Terminate
            if ($result.ReturnValue -ne 0) { throw "Owned child cleanup failed: PID $child" }
            for ($attempt = 0; $attempt -lt 50; $attempt++) {
                $remaining = Get-CimInstance Win32_Process -Filter "ProcessId=$child"
                if (-not $remaining -or $remaining.CreationDate -ne $ownedChildren[$child]) { break }
                Start-Sleep -Milliseconds 100
            }
            if ($remaining -and $remaining.CreationDate -eq $ownedChildren[$child]) { throw "Owned child still alive: PID $child" }
        }
    }
    Write-Output 'STAND_RELEASED: owned probe exited; captured own PID/starttime children verified finished.'
}
