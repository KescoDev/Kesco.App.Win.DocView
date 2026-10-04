<#
.SYNOPSIS
Runs one window-scoped DocView UI automation operation with a process deadline.
.DESCRIPTION
Uses Windows UI Automation first, PrintWindow for PNG capture, and native input
only for explicit key/mouse actions. The C# driver restricts targets to executables
inside the development or legacy checkout. Request files are temporary; supplied
text is not echoed. Run in the interactive Windows test session.
#>
[CmdletBinding()]
param(
    [ValidateSet('list','inspect','screenshot','focus','invoke','toggle','select','close','set-text','key','move','click','drag','self-test')]
    [string]$Action = 'list',
    [int]$ProcessId,
    [long]$WindowHandle,
    [string]$AutomationId,
    [ValidateSet('Edit','ComboBox','Button','ListItem')][string]$ControlType,
    [string]$Name,
    [string]$Text,
    [string]$Key,
    [string]$OutputPath,
    [int]$X, [int]$Y, [int]$EndX, [int]$EndY,
    [ValidateRange(1,60)][int]$TimeoutSeconds = 20
)
$ErrorActionPreference = 'Stop'
$driver = Join-Path $PSScriptRoot 'DocView.UiAutomation\bin\Debug\net10.0-windows\DocView.UiAutomation.exe'
if (-not (Test-Path -LiteralPath $driver)) {
    throw 'Build tools/DocView.UiAutomation/DocView.UiAutomation.csproj with dotnet build first.'
}
$request = @{ Action = $Action; ProcessId = $ProcessId; WindowHandle = $WindowHandle; X = $X; Y = $Y; EndX = $EndX; EndY = $EndY }
foreach ($optional in @('AutomationId','ControlType','Name','Text','Key','OutputPath')) {
    if ($PSBoundParameters.ContainsKey($optional)) { $request[$optional] = $PSBoundParameters[$optional] }
}
if ($OutputPath) { $request.OutputPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputPath) }
$temporary = Join-Path ([IO.Path]::GetTempPath()) ('docview-ui-request-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $temporary
$requestFile = Join-Path $temporary 'request.json'
$stdout = Join-Path $temporary 'stdout.json'
$stderr = Join-Path $temporary 'stderr.json'
$worker = $null
try {
    [IO.File]::WriteAllText($requestFile, ($request | ConvertTo-Json), [Text.UTF8Encoding]::new($false))
    $worker = Start-Process -FilePath $driver -ArgumentList ('"' + $requestFile + '"') -WindowStyle Hidden -PassThru -RedirectStandardOutput $stdout -RedirectStandardError $stderr
    # Retain the native handle before a fast process exits (Windows PowerShell 5.1).
    $null = $worker.Handle
    if (-not $worker.WaitForExit($TimeoutSeconds * 1000)) {
        # Only this launcher-owned process tree is eligible for timeout termination.
        & taskkill.exe /PID $worker.Id /T /F | Out-Null
        $null = $worker.WaitForExit(2000)
        throw "UI automation exceeded $TimeoutSeconds seconds. Its owned process tree was terminated."
    }
    $worker.WaitForExit()
    if ($worker.ExitCode -ne 0) {
        $failure = [IO.File]::ReadAllText($stderr)
        throw "UI automation failed: $failure"
    }
    Get-Content -LiteralPath $stdout -Raw -Encoding UTF8 | ConvertFrom-Json
}
finally {
    if ($worker) {
        if (-not $worker.HasExited) { & taskkill.exe /PID $worker.Id /T /F | Out-Null; $null = $worker.WaitForExit(2000) }
        $worker.Dispose()
    }
    foreach ($temporaryFile in @($requestFile,$stdout,$stderr)) {
        if (Test-Path -LiteralPath $temporaryFile) {
            try { Remove-Item -LiteralPath $temporaryFile -ErrorAction Stop }
            catch [IO.IOException] { Write-Warning 'Owned UI diagnostic file is still in use; retaining it must not replace the operation result.' }
        }
    }
    if (@(Get-ChildItem -LiteralPath $temporary -Force).Count -eq 0) { Remove-Item -LiteralPath $temporary }
}
