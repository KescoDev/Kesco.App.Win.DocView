param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('Save65','Save65Rendition','Save65CancelRace','Save65Keyboard','Save65NativePrinted','Save65NativeVerify','Save65NativeNewPdf','Save65NativeEditor','Save65NativeEditorBaseline','Save65NativeNewPdfVerify','Save65NativePrintedRecovery','Save65NativeLocalNewImage','Save65NativeRemainderReview','Save65NativeRemainderResume','Save65NativeRemainderVerify','Save65NativeCorpus','Save65GuiEntryVerify','Save65GuiPartVerify','Save65GuiFragmentVerify','Save65NativeRefusal','Save65NativeNewRaster','Save65NativeNewRasterVerify','Save65NativeRasterAuthor','Save65NativeCapabilityAuthor','Save65NativeCapability','Save65NativeCapabilityVerify')][string]$Suite = 'Save65',
    [ValidateSet('Native','Managed')][string]$Backend = 'Native',
    [string]$ManifestPath,
    [string]$WorkerPath
)
$ErrorActionPreference = 'Stop'
$repository = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$output = [IO.Path]::GetFullPath($OutputDirectory)
$nativeFixture = $Suite -in @('Save65NativePrinted','Save65NativeVerify','Save65NativeNewPdf','Save65NativeEditor','Save65NativeEditorBaseline','Save65NativeNewPdfVerify','Save65NativePrintedRecovery','Save65NativeLocalNewImage','Save65NativeRemainderReview','Save65NativeRemainderResume','Save65NativeRemainderVerify','Save65NativeCorpus','Save65GuiEntryVerify','Save65GuiPartVerify','Save65GuiFragmentVerify','Save65NativeRefusal','Save65NativeNewRaster','Save65NativeNewRasterVerify','Save65NativeRasterAuthor','Save65NativeCapabilityAuthor','Save65NativeCapability','Save65NativeCapabilityVerify')
if ($nativeFixture) {
    if ($Backend -ne 'Native' -or !$ManifestPath -or ![IO.Path]::IsPathFullyQualified($ManifestPath) -or
        !(Test-Path -LiteralPath $ManifestPath -PathType Leaf)) { throw 'Native fixture suites require Native and an explicit existing absolute manifest.' }
    $manifestBytes = (Get-Item -LiteralPath $ManifestPath).Length
    $manifestLimit = if ($Suite -eq 'Save65NativeEditor') { 131072 } else { 16384 }
    if ($manifestBytes -le 0 -or $manifestBytes -gt $manifestLimit) { throw 'Native manifest exceeds the bounded admission size.' }
}
elseif ($ManifestPath) { throw 'A manifest is accepted only by an explicit native fixture suite.' }
if (Test-Path -LiteralPath $output) { throw 'Use a new evidence directory; existing evidence is never overwritten.' }
$probe = Join-Path $PSScriptRoot "Probe/bin/tiff/$Backend/Release/net10.0-windows/A64.OutputProbe.exe"
$worker = Join-Path $repository "src/DocView.Imaging.Worker/bin/tiff/$Backend/Release/net10.0/win-x64/DocView.Imaging.Worker.exe"
$capabilitySuite = $Suite -in @('Save65NativeCapabilityAuthor','Save65NativeCapability','Save65NativeCapabilityVerify')
if ($capabilitySuite) {
    if (!$WorkerPath -or ![IO.Path]::IsPathFullyQualified($WorkerPath)) { throw 'Capability suites require explicit private -WorkerPath bound by their manifest.' }
    $worker = [IO.Path]::GetFullPath($WorkerPath)
} elseif ($WorkerPath) { throw 'WorkerPath is accepted only by the new explicit capability suites; older suite binding is unchanged.' }
foreach ($required in @($probe,$worker)) { if (!(Test-Path -LiteralPath $required -PathType Leaf)) { throw "Build the $Backend Release probe and worker first: $required" } }
$null = New-Item -ItemType Directory -Path $output
$start = [Diagnostics.ProcessStartInfo]::new($probe)
$start.UseShellExecute = $false; $start.CreateNoWindow = $true
$start.RedirectStandardOutput = $true; $start.RedirectStandardError = $true
foreach ($argument in @($output,$worker,'Legacy','1',$Suite)) { $start.ArgumentList.Add($argument) }
if ($nativeFixture) { $start.ArgumentList.Add($ManifestPath) }
$process = [Diagnostics.Process]::new(); $process.StartInfo = $start
$deadlineSeconds = if ($capabilitySuite) { 180 } elseif ($Suite -eq 'Save65NativeEditor') { 360 } elseif ($nativeFixture) { 240 } else { 180 }
try {
    $null = $process.Start(); $ownedPid = $process.Id; $started = $process.StartTime.ToUniversalTime()
    $stdout = $process.StandardOutput.ReadToEndAsync(); $stderr = $process.StandardError.ReadToEndAsync()
    $timedOut = !$process.WaitForExit($deadlineSeconds * 1000)
    if ($timedOut) { $process.Kill($true); $process.WaitForExit() }
    [IO.File]::WriteAllText((Join-Path $output 'stdout.txt'),$stdout.GetAwaiter().GetResult())
    [IO.File]::WriteAllText((Join-Path $output 'stderr.txt'),$stderr.GetAwaiter().GetResult())
    [ordered]@{ Suite=$Suite; Backend=$Backend; Pid=$ownedPid; StartedUtc=$started; TimedOut=$timedOut; ExitCode=$process.ExitCode;
        Supervisor="$deadlineSeconds-second independent deadline; Kill(true) only this owned process tree" } |
        ConvertTo-Json | Set-Content -LiteralPath (Join-Path $output 'supervisor.json') -Encoding utf8
    if ($timedOut -or $process.ExitCode -ne 0) { throw "Owned $Suite probe failed; inspect $output" }
    $result = Get-Content -LiteralPath (Join-Path $output 'output64.json') -Raw | ConvertFrom-Json
    if (!$result.Passed -or $result.Checks.Count -lt 2 -or $result.ActiveCount -ne 0) { throw 'Invalid or incomplete probe receipt.' }
    [pscustomobject]@{ Suite=$Suite; Backend=$Backend; Passed=$result.Passed; Checks=$result.Checks.Count; ActiveCount=$result.ActiveCount }
}
finally { $process.Dispose() }
