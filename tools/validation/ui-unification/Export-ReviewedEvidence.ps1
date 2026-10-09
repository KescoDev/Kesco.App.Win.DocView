[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$target = Join-Path $root 'docs/ui-parity/unification-2026-10-08'
# Exact accepted capture runs; earlier paint-race experiments are intentionally excluded.
$runs = @(
 @('before','features','DocView-UiUnify-settled-before-features-110d6d262506462fa32596dce56b2be0'),
 @('before','scanner','DocView-UiUnify-settled-before-scanner-1d58ae3a070640c6ac42908ec4820f31'),
 @('before','dialogs','DocView-UiUnify-settled-before-dialogs-543692b8540e4cc9a863dff19188a85c'),
 @('after','features','DocView-UiUnify-features-5638f3d830f04db4bd6aadd886863d2a'),
 @('after','scanner','DocView-UiUnify-scanner-fa51d0184944494b97fded134bbbb8c6'),
 @('after','dialogs','DocView-UiUnify-dialogs-00b0b5cbbd9545f0938fd6f7e7739637')
)
# This list records human inspection, not an automatically inferred pass.
$inspected = @(
 'LookupWindow-0','LookupWindow-1','DocumentPropertyAuditWindow-3','DocumentColumnsWindow-6',
 'DocumentWorkWindow-9','WorkBatchWindow-12','SharedFolderMembershipWindow-15',
 'MailingListWindow-18','MailingListEditorWindow-21','MailingListEditorWindow-22',
 'MessageSendWindow-24','MessageSendWindow-25','SignatureEmployeeChoiceWindow-27',
 'DocumentSignatureRemovalWindow-29','DocumentStampChoiceWindow-31',
 'SearchQueryReviewWindow-34','SearchQueryReviewWindow-35',
 'MailComposeWindow-0','MailHistoryWindow-4','MailHistoryWindow-5','PrintWindow-6','PrintWindow-7',
 'IncomingFilesWindow-8','IncomingFilesWindow-9','FaxWindow-10','FaxWindow-12','FaxWindow-13',
 'ScannerWindow-0','ScannerWindow-1'
)
$evidence = @(foreach($run in $runs) {
 $directory = Join-Path $env:TEMP $run[2]
 $supervisor = Get-Content (Join-Path $directory 'supervisor-result.json') -Raw | ConvertFrom-Json
 $release = Get-Content (Join-Path $directory 'invocation-release.json') -Raw | ConvertFrom-Json
 if(!$supervisor.Success -or !$supervisor.ActualExit -or $supervisor.ForcedCleanup -or !$release.MutexReturned) { throw 'Run did not close normally.' }
 $captures = Get-Content (Join-Path $directory 'visual-captures.json') -Raw | ConvertFrom-Json
 foreach($capture in $captures) {
   $native = $capture.NativeImage
   if((Get-FileHash (Join-Path $directory $native.File) -Algorithm SHA256).Hash -ne $native.Sha256) { throw 'Image hash mismatch.' }
   $capture | Add-Member NoteProperty PersonallyInspected ($inspected -contains ($native.File -replace '-native.png$','')) -Force
 }
 [ordered]@{Phase=$run[0];Mode=$run[1];LocalArtifactDirectory=$directory;Supervisor=$supervisor;Release=$release;
   Runtime=(Get-Content (Join-Path $directory 'runtime-result.json') -Raw | ConvertFrom-Json);
   OwnedProcess=(Get-Content (Join-Path $directory 'owned-process.json') -Raw | ConvertFrom-Json);
   Captures=@($captures | ForEach-Object { $_ })}
})
$evidence | ConvertTo-Json -Depth 14 | Set-Content (Join-Path $target 'visual-evidence.json') -Encoding UTF8
$provenance = Get-Content (Join-Path $target 'provenance.json') -Raw | ConvertFrom-Json
$provenance.Language = 'ru-RU fixture; existing date bindings may use framework culture (see integration-request)'
$provenance.Dpi = 'Native 96 only; raster125/150/200 supplementary, not native acceptance'
$provenance.RuntimePair = 'Current-product before/after; legacy SOURCE_ONLY'
$provenance.SourceOnly = $false
$provenance | ConvertTo-Json -Depth 8 | Set-Content (Join-Path $target 'provenance.json') -Encoding UTF8
$paths = @(git -C $root -c core.safecrlf=false diff 533e5b7 --name-only -- src/DocView.Presentation.Wpf)
$paths += 'src/DocView.Presentation.Wpf/VisualConsistency/FeatureVisuals.cs'
@($paths | Sort-Object -Unique | ForEach-Object {
 [ordered]@{Path=$_;Sha256=(Get-FileHash (Join-Path $root $_) -Algorithm SHA256).Hash}
}) | ConvertTo-Json -Depth 4 | Set-Content (Join-Path $target 'product-hashes.json') -Encoding UTF8
[ordered]@{Runs=$evidence.Count;AfterCaptures=@($evidence | Where-Object Phase -eq 'after' | ForEach-Object {$_.Captures}).Count;
 PersonallyInspectedImages=@($evidence | ForEach-Object {$_.Captures} | Where-Object PersonallyInspected).Count} | ConvertTo-Json -Compress
