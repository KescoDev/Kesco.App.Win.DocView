#requires -Version 5.1
<#
.SYNOPSIS
Exports only approved numerical/safe-code probe fields to the assigned feature documentation directory.
.DESCRIPTION
Profiles, cookies, dumps, process IDs, raw exceptions and page content are never copied. Inventory CSV must
come from Inventory.ps1 (path/length/category/hash only), not traces or document data.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][ValidatePattern('^[a-z0-9-]{1,20}$')][string]$Prefix)
$ErrorActionPreference = 'Stop'
$docs = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../docs/features/browser-engine-evaluation'))
$names = @("$Prefix-three-cold", "$Prefix-three-warm", "$Prefix-absent", "$Prefix-init-failure", "$Prefix-cancel", "$Prefix-owner-close", "$Prefix-hang")
foreach ($index in 1..3) { $names += "$Prefix-cold-$index"; $names += "$Prefix-warm-$index" }
$records = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '.local/runs') -Directory | Where-Object { $_.Name -cin $names } | ForEach-Object {
    $supervisor = Get-Content -LiteralPath (Join-Path $_.FullName 'supervisor.json') -Raw | ConvertFrom-Json
    $file = Join-Path $_.FullName 'result.json'
    $harness = if (Test-Path -LiteralPath $file) { Get-Content -LiteralPath $file -Raw | ConvertFrom-Json } else { $null }
    [pscustomobject]@{ Run=$_.Name; Scenario=$supervisor.scenario; Views=$supervisor.views;
      Outcome=$(if ($harness) { $harness.outcome } elseif ($supervisor.deadline -and $supervisor.clean) { 'ExpectedDeadlineCleanup' } else { 'MissingReport' });
      EnvironmentMs=$harness.environmentMs; FirstStaticLoadedMs=$harness.firstStaticLoadedMs; LoadedAndSavedMs=$harness.loadedAndSavedMs;
      HarnessElapsedMs=$harness.elapsedMs; SupervisorElapsedMs=$supervisor.elapsedMs; PeakWorkingBytes=$supervisor.peakWorkingBytes;
      PeakPrivateBytes=$supervisor.peakPrivateBytes; MaxProcesses=$supervisor.maxProcesses; Samples=$supervisor.samples;
      LoopbackTcpRowSamples=$supervisor.loopbackTcpRowSamples; NonLoopbackTcpRowSamples=$supervisor.nonLoopbackTcpRowSamples;
      ChildExit=$supervisor.childExit; Deadline=$supervisor.deadline; Clean=$supervisor.clean; OwnerReleased=$harness.ownerReleased;
      PendingNavigationObserved=$harness.pendingNavigationObserved; KeyboardInput=$harness.keyboardInput; KeyboardBlocker=$harness.keyboardBlocker;
      DpiX=$harness.dpiX; Saves=$harness.saves; Accepted=$harness.accepted; Runtime=$harness.runtime }
})
if ($records.Count -ne 13) { throw 'Expected complete thirteen-case matrix.' }
foreach ($record in $records) {
    foreach ($property in $record.PSObject.Properties) {
        if ($property.Value -is [IFormattable]) { $property.Value = $property.Value.ToString($null, [Globalization.CultureInfo]::InvariantCulture) }
    }
}
$records | Sort-Object Run | Export-Csv -LiteralPath (Join-Path $docs 'probe-results.csv') -NoTypeInformation -Encoding UTF8
foreach ($item in @(@{ Label='publication-final'; Target='inventory-publication.csv' }, @{ Label='webview-final'; Target='inventory-webview.csv' }, @{ Label='cef-final'; Target='inventory-cef.csv' })) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot ('.local/inventory-' + $item.Label + '/files.csv')) -Destination (Join-Path $docs $item.Target)
}
Write-Output ('Exported ' + $records.Count + ' sanitized probe records and three inventories.')
