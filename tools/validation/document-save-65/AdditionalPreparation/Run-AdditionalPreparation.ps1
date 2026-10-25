param(
    [Parameter(Mandatory)][string]$Source,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [Parameter(Mandatory)][string]$InventoryPath,
    [switch]$MissingPalette055Diagnostic
)
$ErrorActionPreference = 'Stop'
$repository = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$exe = Join-Path $PSScriptRoot 'bin/tiff/Native/Release/net10.0/AdditionalPreparation.exe'
$worker = Join-Path $repository 'src/DocView.Imaging.Worker/bin/tiff/Native/Release/net10.0/win-x64/DocView.Imaging.Worker.exe'
foreach ($path in @($Source,$OutputDirectory,$InventoryPath)) { if (![IO.Path]::IsPathFullyQualified($path)) { throw 'Absolute paths required.' } }
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Use a fresh output directory.' }
foreach ($path in @($exe,$worker,$Source,$InventoryPath)) { if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing required file: $path" } }
$start = [Diagnostics.ProcessStartInfo]::new($exe)
$start.UseShellExecute = $false; $start.CreateNoWindow = $true
$start.RedirectStandardOutput = $true; $start.RedirectStandardError = $true
foreach ($argument in @($worker,$Source,$OutputDirectory,$InventoryPath)) { $start.ArgumentList.Add($argument) }
if ($MissingPalette055Diagnostic) { $start.ArgumentList.Add('--missing-palette-055') }
$process = [Diagnostics.Process]::new(); $process.StartInfo = $start
try {
    $null = $process.Start(); $ownedPid = $process.Id
    $stdout = $process.StandardOutput.ReadToEndAsync(); $stderr = $process.StandardError.ReadToEndAsync()
    $timedOut = !$process.WaitForExit(90000)
    if ($timedOut) { $process.Kill($true); $process.WaitForExit() }
    [IO.Directory]::CreateDirectory($OutputDirectory) | Out-Null
    [IO.File]::WriteAllText((Join-Path $OutputDirectory 'stdout.txt'),$stdout.GetAwaiter().GetResult())
    [IO.File]::WriteAllText((Join-Path $OutputDirectory 'stderr.txt'),$stderr.GetAwaiter().GetResult())
    [ordered]@{Pid=$ownedPid;ExitCode=$process.ExitCode;TimedOut=$timedOut;DeadlineSeconds=90;KillScope='Only this owned process tree';Source=$Source} |
        ConvertTo-Json | Set-Content -LiteralPath (Join-Path $OutputDirectory 'supervisor.json')
    if ($timedOut -or $process.ExitCode -ne 0) { throw "Additional preparation case failed: $OutputDirectory" }
    $result = Get-Content -LiteralPath (Join-Path $OutputDirectory 'result.json') -Raw | ConvertFrom-Json
    if (!$result.Passed) { throw 'Invalid corpus receipt.' }
    [pscustomobject]@{Source=$Source;Passed=$result.Passed;Checks=$result.Checks.Count;ElapsedMs=$result.ElapsedMs}
}
finally { $process.Dispose() }
