param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('Save65','Save65Rendition','Save65CancelRace','Save65Keyboard')][string]$Suite = 'Save65',
    [ValidateSet('Native','Managed')][string]$Backend = 'Native'
)
$ErrorActionPreference = 'Stop'
$repository = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$output = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $output) { throw 'Use a new evidence directory; existing evidence is never overwritten.' }
$probe = Join-Path $PSScriptRoot "Probe/bin/tiff/$Backend/Release/net10.0-windows/A64.OutputProbe.exe"
$worker = Join-Path $repository "src/DocView.Imaging.Worker/bin/tiff/$Backend/Release/net10.0/win-x64/DocView.Imaging.Worker.exe"
foreach ($required in @($probe,$worker)) { if (!(Test-Path -LiteralPath $required -PathType Leaf)) { throw "Build the $Backend Release probe and worker first: $required" } }
$null = New-Item -ItemType Directory -Path $output
$start = [Diagnostics.ProcessStartInfo]::new($probe)
$start.UseShellExecute = $false; $start.CreateNoWindow = $true
$start.RedirectStandardOutput = $true; $start.RedirectStandardError = $true
foreach ($argument in @($output,$worker,'Legacy','1',$Suite)) { $start.ArgumentList.Add($argument) }
$process = [Diagnostics.Process]::new(); $process.StartInfo = $start
try {
    $null = $process.Start(); $ownedPid = $process.Id; $started = $process.StartTime.ToUniversalTime()
    $stdout = $process.StandardOutput.ReadToEndAsync(); $stderr = $process.StandardError.ReadToEndAsync()
    $timedOut = !$process.WaitForExit(180000)
    if ($timedOut) { $process.Kill($true); $process.WaitForExit() }
    [IO.File]::WriteAllText((Join-Path $output 'stdout.txt'),$stdout.GetAwaiter().GetResult())
    [IO.File]::WriteAllText((Join-Path $output 'stderr.txt'),$stderr.GetAwaiter().GetResult())
    [ordered]@{ Suite=$Suite; Backend=$Backend; Pid=$ownedPid; StartedUtc=$started; TimedOut=$timedOut; ExitCode=$process.ExitCode;
        Supervisor='180-second independent deadline; Kill(true) only this owned process tree' } |
        ConvertTo-Json | Set-Content -LiteralPath (Join-Path $output 'supervisor.json') -Encoding utf8
    if ($timedOut -or $process.ExitCode -ne 0) { throw "Owned $Suite probe failed; inspect $output" }
    $result = Get-Content -LiteralPath (Join-Path $output 'output64.json') -Raw | ConvertFrom-Json
    if (!$result.Passed -or $result.Checks.Count -lt 2 -or $result.ActiveCount -ne 0) { throw 'Invalid or incomplete probe receipt.' }
    [pscustomobject]@{ Suite=$Suite; Backend=$Backend; Passed=$result.Passed; Checks=$result.Checks.Count; ActiveCount=$result.ActiveCount }
}
finally { $process.Dispose() }
