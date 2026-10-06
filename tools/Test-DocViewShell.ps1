<#
.SYNOPSIS
Checks startup, named UI elements, window-only capture and normal close of the new shell.
.DESCRIPTION
This is a development-shell smoke check, not archive behavior or legacy visual parity.
Only the process launched by this script is controlled. Screenshots go outside Git.
#>
[CmdletBinding()]
param(
    [string]$ScreenshotPath = (Join-Path ([IO.Path]::GetTempPath()) ('docview-shell-' + [guid]::NewGuid().ToString('N') + '.png')),
    [ValidateSet('Debug','Release')][string]$Configuration='Debug'
)
$ErrorActionPreference = 'Stop'
$executable = Join-Path $PSScriptRoot "..\src\DocView.Presentation.Wpf\bin\$Configuration\net10.0-windows\DocView.Presentation.Wpf.exe"
if (-not (Test-Path -LiteralPath $executable)) { throw 'Build the solution first.' }
$startInfo = [Diagnostics.ProcessStartInfo]::new([IO.Path]::GetFullPath($executable))
$startInfo.UseShellExecute = $false
$process = [Diagnostics.Process]::Start($startInfo)
try {
    $timer = [Diagnostics.Stopwatch]::StartNew()
    do {
        $process.Refresh()
        if ($process.HasExited) { throw 'Shell exited before opening its main window.' }
        if ($process.MainWindowHandle -ne [IntPtr]::Zero) { break }
        Start-Sleep -Milliseconds 50
    } while ($timer.Elapsed.TotalSeconds -lt 10)
    if ($process.MainWindowHandle -eq [IntPtr]::Zero) { throw 'Main window startup timed out.' }
    $controls = & "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action inspect -ProcessId $process.Id
    if (@($controls.Controls | Where-Object AutomationId -eq 'DocView.MainWindow').Count -ne 1) { throw 'Main window automation identity missing.' }
    if (@($controls.Controls | Where-Object AutomationId -eq 'Archive.Status').Count -ne 1) { throw 'Archive status is missing.' }
    $capture = & "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -OutputPath $ScreenshotPath
    $null = & "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action close -ProcessId $process.Id -WindowHandle ([long]$process.MainWindowHandle)
    if (-not $process.WaitForExit(5000)) { throw 'Shell did not close normally.' }
    if ($process.ExitCode -ne 0) { throw ('Unexpected shell exit code: ' + $process.ExitCode) }
    [pscustomobject]@{ Scenario = 'Clean WPF shell startup and shutdown'; Success = $true; Screenshot = $capture.File; Checks = @('startup','named-controls','window-screenshot','normal-close'); UnexpectedDialogs = @() }
}
finally {
    if (-not $process.HasExited) { $process.Kill(); $null = $process.WaitForExit(5000) }
    $process.Dispose()
}
