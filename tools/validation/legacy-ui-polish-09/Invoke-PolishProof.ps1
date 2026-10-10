[CmdletBinding()]
param(
    [ValidateSet('priority','features','editor','save','shell','extras','web','content','forms','search','people','catalog','folders','metadata','panes','dialogs')][string]$Mode = 'priority',
    [ValidateSet('before','after')][string]$Phase = 'after',
    [ValidateSet(96,120,144,192)][int]$ExpectedDpi = 96,
    [ValidateSet('ru','en','et')][string]$Language = 'ru'
)
$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$probe = Join-Path $PSScriptRoot 'Probe/bin/Release/net10.0-windows/win-x64/DocView.LegacyUiPolish.Probe.exe'
$supervisor = Join-Path $repoRoot 'tools/validation/ui-unification/Supervisor/bin/Release/net10.0/win-x64/DocView.UiUnification.Supervisor.exe'
$output = Join-Path ([IO.Path]::GetTempPath()) ('DocView-Polish09-' + $Phase + '-' + $Mode + '-' + [guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($output) | Out-Null
$sourceState = [ordered]@{ Head=(git -C $repoRoot rev-parse HEAD); Tree=(git -C $repoRoot rev-parse 'HEAD^{tree}'); ProductDirtyFiles=@(git -C $repoRoot diff --name-only -- src); Mode=$Mode; Phase=$Phase; Language=$Language; ExpectedDpi=$ExpectedDpi }
$sourceState | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $output 'source-state.json') -Encoding UTF8
$modeArgument = $Mode
if ($Phase -eq 'before') { $modeArgument += '-before' }
$modeArgument += '@' + $ExpectedDpi + '@' + $Language
$process = Start-Process -FilePath $supervisor -WorkingDirectory $repoRoot -WindowStyle Hidden -PassThru -ArgumentList @(('"' + $probe + '"'), ('"' + $output + '"'), $modeArgument)
try {
    $null = $process.Handle
    if (-not $process.WaitForExit(115000)) { $process.Kill(); $process.WaitForExit(5000) | Out-Null; throw ('Owned supervisor deadline: ' + $output) }
    $receipt = Get-Content -LiteralPath (Join-Path $output 'supervisor-result.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $release = Get-Content -LiteralPath (Join-Path $output 'invocation-release.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    if (-not $receipt.Success -or -not $receipt.ActualExit -or -not $release.MutexReturned -or $release.SharedAdmission) { throw ('Proof failed; evidence: ' + $output) }
    [pscustomobject]@{ Mode=$Mode; Phase=$Phase; Language=$Language; Success=$receipt.Success; ActualExit=$receipt.ActualExit; MutexReturned=$release.MutexReturned; Output=$output }
}
finally { $process.Dispose() }
