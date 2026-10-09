[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$target = Join-Path $root 'docs/ui-parity/unification-followup-2026-10-08'
[IO.Directory]::CreateDirectory($target) | Out-Null
$pinned = Get-Content (Join-Path $target 'pinned-runs.json') -Raw | ConvertFrom-Json
$runs = @($pinned.Runs | ForEach-Object { Split-Path $_.Output -Leaf })
$allCaptures = @()
$allKeys = @()
$receipts = @(foreach ($run in $runs) {
 $directory = Join-Path $env:TEMP $run
 $source = ($pinned.Runs | Where-Object {(Split-Path $_.Output -Leaf) -eq $run}).Source
 $supervisor = Get-Content (Join-Path $directory 'supervisor-result.json') -Raw | ConvertFrom-Json
 $release = Get-Content (Join-Path $directory 'invocation-release.json') -Raw | ConvertFrom-Json
 if (!$supervisor.Success -or !$supervisor.ActualExit -or $supervisor.ForcedCleanup -or !$release.MutexReturned -or $release.SharedAdmission) { throw 'Unsuccessful or unreleased invocation.' }
 $captures = Get-Content (Join-Path $directory 'visual-captures.json') -Raw | ConvertFrom-Json
 foreach ($capture in $captures) {
  $capture | Add-Member NoteProperty EvidenceDirectory $directory
  $capture | Add-Member NoteProperty Source $source
  $allCaptures += $capture
 }
 $keys = Get-Content (Join-Path $directory 'keyboard-evidence.json') -Raw | ConvertFrom-Json
 foreach ($key in $keys) {
  $key | Add-Member NoteProperty EvidenceDirectory $directory
  $key | Add-Member NoteProperty Source $source
  $allKeys += $key
 }
 $casesPath = Join-Path $directory 'cases.json'
 $cases = if (Test-Path $casesPath) { Get-Content $casesPath -Raw | ConvertFrom-Json } else { $null }
 $dialogPath = Join-Path $directory 'dialog-close.json'
 $dialogClose = if (Test-Path $dialogPath) { Get-Content $dialogPath -Raw | ConvertFrom-Json } else { $null }
 [ordered]@{ Directory=$directory; Source=$source; Supervisor=$supervisor; Release=$release; Cases=$cases;
  DialogClose=$dialogClose;
  CaptureManifestSha256=(Get-FileHash (Join-Path $directory 'visual-captures.json')).Hash;
  KeyboardManifestSha256=(Get-FileHash (Join-Path $directory 'keyboard-evidence.json')).Hash }
})
$receipts | ConvertTo-Json -Depth 12 | Set-Content (Join-Path $target 'runtime-receipts.json') -Encoding UTF8
$allKeys | ConvertTo-Json -Depth 10 | Set-Content (Join-Path $target 'keyboard-evidence.json') -Encoding UTF8
$allCaptures | ForEach-Object {
 [pscustomobject]@{View=$_.View; Source=$_.Source; Scenario=$_.Scenario; Size=$_.Size; Dpi=$_.NativeDpi; Awareness=$_.DpiAwareness;
 Width=$_.width; Height=$_.height; Directory=$_.EvidenceDirectory; File=$_.NativeImage.File; Sha256=$_.NativeImage.Sha256}
} | Export-Csv (Join-Path $target 'capture-index.csv') -NoTypeInformation -Encoding UTF8
$inventory = Import-Csv (Join-Path $root 'docs/ui-parity/unification-2026-10-08/inventory.csv')
$coverage = @(foreach ($row in $inventory | Where-Object {$_.Assigned -eq 'True'}) {
 $matches = @($allCaptures | Where-Object {$_.View -eq $row.View})
 if ($row.View -in @('MessagePane','MessageColumns')) { $matches = @($allCaptures | Where-Object {$_.Scenario -eq 'messages-True'}) }
 if ($row.View -eq 'DocumentSignaturesPane') { $matches = @($allCaptures | Where-Object {$_.Scenario -eq 'signatures-empty'}) }
 [pscustomobject]@{Path=$row.Path; View=$row.View; PreviousStatus=$row.Status;
 Status=$(if($matches.Count){'NEW_NATIVE96_RUNTIME'}else{'EMBEDDED_POPUP_NOT_EXERCISED'});
 Modes=(@($matches | ForEach-Object {$_.Scenario} | Select-Object -Unique) -join ';');
 Captures=(@($matches | ForEach-Object {Join-Path $_.EvidenceDirectory $_.NativeImage.File}) -join ';');
 Limits=$(if($matches.Count){'Synthetic ports; no production endpoints; screen reader not tested'}else{'Owner opened; this embedded popup/OS dialog was not invoked'})}
})
$coverage | Export-Csv (Join-Path $target 'coverage.csv') -NoTypeInformation -Encoding UTF8
$allKeys | ForEach-Object {
 [pscustomobject]@{View=$_.View; Source=$_.Source; Scenario=$_.Scenario; Native=$_.NativeKeys; Status=$_.NativeStatus;
 TabSteps=@($_.Routes | Where-Object {!$_.Reverse}).Count; ShiftTabSteps=@($_.Routes | Where-Object {$_.Reverse}).Count;
 Interactions=(@($_.Interactions | ForEach-Object {$_.Context+':'+$_.Key+'='+$_.Passed}) -join ';');
 MissingIdentifiedNames=@($_.Peers | Where-Object {$_.Id -and !$_.Id.StartsWith('PART_') -and !$_.Name}).Count;
 ScreenReader=$false; EvidenceDirectory=$_.EvidenceDirectory}
} | Export-Csv (Join-Path $target 'keyboard-accessibility.csv') -NoTypeInformation -Encoding UTF8
Write-Output ([pscustomobject]@{Runs=$receipts.Count; Captures=$allCaptures.Count; KeyboardStates=$allKeys.Count;
 NativeStates=@($allKeys | Where-Object {$_.NativeKeys}).Count})
