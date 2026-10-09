[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$directory = Join-Path $root 'docs/ui-parity/unification-2026-10-08'
$items = @(Import-Csv (Join-Path $directory 'inventory.csv'))
$previous = @(Import-Csv (Join-Path $root 'docs/ui-parity/dialog-adaptation/assessment.csv'))
$changed = @(git -C $root -c core.safecrlf=false diff 533e5b7 --name-only -- src/DocView.Presentation.Wpf)
$notes = @{
 'DocumentLinkRoleWindow' = 'Source two role cards, bounded readonly scrolling; existing cancel default preserved.'
 'DocumentLinksWindow' = 'Source compact popup, semantic colors, bounded status and tree caption wrapping preserved.'
 'SimilarDocumentsWindow' = 'Source list/filter composition, paging and selected-row decisions preserved.'
 'DocumentPropertiesWindow' = 'Existing source font11, proportional fields, controller validation and readonly gates preserved.'
 'DocumentPropertyDecisionWindow' = 'Source confirmation typography; current response/default/cancel retained.'
 'DocumentRightsWindow' = 'Source employee/work columns; existing font11 and virtualized readonly grid retained.'
 'MessagePane' = 'Inherits owner dialog font; existing adaptive sender/body cells and virtualized pixel scrolling retained.'
 'MessageColumns' = 'Owner MessagePane retains responsive wrapped sender/body composition; employee text is content, not UI copy.'
 'SearchDocumentPickerWindow' = 'Source font11, summary/header, virtualized rows and borrowed preview; current ownership unchanged.'
 'DocumentSignaturesPane' = 'Inherits property/main owner typography; lazy collapsed creation and bounded scroll retained.'
}
$changedNotes = @{
 'PrintWindow' = 'Font11/system colors; full-width footer, scrollable settings, original logical input order; Russian enum display from DocPrintDialog.ru.resx.'
 'ScannerWindow' = 'Font11/system colors; settings scroll independently; capture/cancel/close remain outside scroll with field-first keyboard order.'
 'MailHistoryWindow' = 'Font11/system colors; proportional conversation/attachment/body rows prevent disappearance at minimum size.'
 'FaxWindow' = 'Font11/system colors; independent settings scroll and wrapped bounded table headings.'
 'IncomingFilesWindow' = 'Font11/system colors; wrapped headings and bounded minimum column width preserve horizontal access.'
 'SignatureEmployeeChoiceWindow' = 'Font11/system colors; long authorized substitute captions wrap on the existing command buttons.'
}
$legacy = @{
 'MailComposeWindow' = 'Kesco.Lib.Win.Document/Controls/CreateEmailControl.cs;Kesco.Lib.Win.Document/Controls/CreateEmailControl.ru.resx'
 'MailHistoryWindow' = 'Kesco.App.Win.DocView: Mails source context; no one-to-one standalone window; common dialog rules only'
 'PrintWindow' = 'Kesco.Lib.Win.Document/Dialogs/PrintDialogs/DocPrintDialog.Designer.cs;Kesco.Lib.Win.Document/Dialogs/PrintDialogs/DocPrintDialog.ru.resx'
 'ScannerWindow' = 'Legacy scanner/device-owned chooser; no identical application window; source common dialog typography'
 'IncomingFilesWindow' = 'Kesco.App.Win.DocView/Grids/Styles/ScanerStyle.cs;Kesco.App.Win.DocView/Grids/Styles/OuterScanerStyle.cs'
 'FaxWindow' = 'Kesco.App.Win.DocView/PropertiesDialogs/PropertiesFaxDialog.cs;Kesco.App.Win.DocView/FaxItem/FaxPropertyEdiorControl.Designer.cs'
 'DocumentPropertyAuditWindow' = 'Local readonly replacement for external employee profile; no identical legacy standalone card'
}
foreach ($item in $items) {
    if ($item.View -like 'embedded.*') { $item.Status = 'SOURCE_ONLY_OWNER_OR_OS'; continue }
    if ($item.Assigned -ne 'True') { $item.Status = 'B_RESERVED_SOURCE_INVENTORY'; $item.Decision = 'Read-only; existing product readiness is not asserted by this UI inventory.'; continue }
    $old = $previous | Where-Object View -eq $item.View | Select-Object -First 1
    if ($item.Path -in $changed) {
        $item.Status = 'CHANGED_NATIVE96_VISUAL_REVIEW'
        $item.Difference = 'Previously default WPF dialog typography; specific geometry differences listed in Decision.'
        $item.Decision = if ($changedNotes.ContainsKey($item.View)) { $changedNotes[$item.View] } else { 'Explicit existing LegacyParityVisuals.Dialog: source font11/system Control background; layout, handlers and bindings retained.' }
        $item.RuntimeEvidence = 'visual-review.json; visual-captures manifests; final before/after actual-window fixtures at native96; other scales are raster only'
    }
    elseif ($old) { $item.Status = 'VERIFIED_NO_CHANGE_SOURCE'; $item.Decision = $old.VisualDecision; $item.RuntimeEvidence = 'No fresh GUI claim; prior evidence retained as historical only.' }
    elseif ($notes.ContainsKey($item.View)) { $item.Status = 'VERIFIED_NO_CHANGE_SOURCE'; $item.Decision = $notes[$item.View]; $item.RuntimeEvidence = 'No fresh GUI claim; source comparison and prior metadata/workspace reports.' }
    else { throw ('Missing explicit review decision: ' + $item.View) }
    if ($legacy.ContainsKey($item.View)) { $item.LegacyReference = $legacy[$item.View] }
}
$items | Export-Csv (Join-Path $directory 'inventory.csv') -NoTypeInformation -Encoding UTF8
$messages = @(Import-Csv (Join-Path $directory 'messages.csv'))
foreach ($message in $messages) {
    $message.Classification = 'STATIC_UI_LITERAL'; $message.Decision = 'Existing meaning preserved; see message-contracts.csv for dynamic prompts and user-content boundary.'
    $message.Severity = if ($message.Kind -in @('Title','Header','Content','ToolTip')) { 'LABEL_OR_ACTION' } else { 'CONTEXTUAL_TEXT_SEE_CONTRACTS' }
}
$messages | Export-Csv (Join-Path $directory 'messages.csv') -NoTypeInformation -Encoding UTF8
$items | Group-Object Status | Select-Object Name, Count
