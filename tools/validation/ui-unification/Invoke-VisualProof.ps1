[CmdletBinding()]
param([ValidateSet('features', 'scanner', 'dialogs','search','people','catalog','folders','metadata','panes','features-keyboard','scanner-keyboard','dialogs-keyboard')][string]$Mode = 'features', [ValidateSet(96,120,144,192)][int]$ExpectedDpi=96, [switch]$VerifyNames)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$probe = Join-Path $PSScriptRoot 'Probe/bin/Release/net10.0-windows/win-x64/DocView.UiUnification.Probe.exe'
$supervisor = Join-Path $PSScriptRoot 'Supervisor/bin/Release/net10.0/win-x64/DocView.UiUnification.Supervisor.exe'
if (-not (Test-Path -LiteralPath $probe) -or -not (Test-Path -LiteralPath $supervisor)) { throw 'Build the Probe and Supervisor Release projects first.' }
$output = Join-Path ([IO.Path]::GetTempPath()) ('DocView-UiUnify-' + $Mode + '-' + [guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($output) | Out-Null
$modeArgument = $Mode + '@' + $ExpectedDpi
if($VerifyNames){$modeArgument += '@names'}
$process = Start-Process -FilePath $supervisor -WorkingDirectory $root -WindowStyle Hidden -PassThru -ArgumentList @(('"' + $probe + '"'), ('"' + $output + '"'), $modeArgument)
try {
    # Retain this exact process handle; no WMI/CommandLine inventory or foreign PID adoption.
    $null = $process.Handle
    if (-not $process.WaitForExit(115000)) { $process.Kill(); $process.WaitForExit(5000) | Out-Null; throw 'Owned supervisor deadline exceeded.' }
    $receipt = Get-Content -LiteralPath (Join-Path $output 'supervisor-result.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $release = Get-Content -LiteralPath (Join-Path $output 'invocation-release.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    if (-not $receipt.Success -or -not $release.MutexReturned -or $release.SharedAdmission) { throw ('Visual proof failed; evidence: ' + $output) }
    [pscustomobject]@{ Mode = $Mode; Success = $receipt.Success; ActualExit = $receipt.ActualExit; MutexReturned = $release.MutexReturned; Output = $output }
}
finally { $process.Dispose() }
