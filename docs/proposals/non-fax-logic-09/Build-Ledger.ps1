#requires -Version 5.1
# Rebuilds this assignment's derived ledger only. Does not edit canonical registries.
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
Set-Location -LiteralPath $root
$rows=[Collections.Generic.List[object]]::new()
function Add-Row($id,$legacy,$consumer,$status,$remaining,$owner,$evidence,$dependency){
    $rows.Add([pscustomobject][ordered]@{Id=$id;LegacySourceSymbol=$legacy;CurrentConsumerSymbol=$consumer;Status=$status;RemainingImplementation=$remaining;Owner=$owner;Evidence=$evidence;NextExactDependency=$dependency})
}
$old='docs/audits/agent-a-desktop-integration-2026-10-10/report.json; docs/audits/merge-only-08-2026-10-10/coordinator-acceptance.md (inherited scope; not rerun)'
$new='docs/audits/agent-a-logic-completion-2026-10-10/report.json (exact affected checks only)'
$main='src/DocView.Presentation.Wpf/MainWindow/'
$core='src/DocView.Presentation.Core/'
$cmd=@{}
function Map($names,$file,$symbol){foreach($name in $names.Split(',')){$cmd[$name]=@($file,$symbol)}}
Map 'ShowWeb' 'src/DocView.Presentation.Wpf/Content/DocumentContentSurface.Preferences.cs' 'DocumentContentSurface'
Map 'ShowMessage,SettingsMessages' ($main+'MainWindow.MessageSettings.cs') 'MainWindow'
Map 'Save,SaveToDB,AddImageCurrentDoc' ($main+'MainWindow.NativeSave.cs') 'OpenNativeSaveCoreAsync'
Map 'Print,PrintDoc' ($main+'MainWindow.Features.cs') 'OpenNativePrintAsync'
Map 'OpenFolder,GotoWorkFolder,GotoFind,GotoCatalog,Refresh,RefreshDocs,RefreshWorkFolders' ($core+'Archive/ArchiveWorkspaceViewModel.cs') 'ArchiveWorkspaceViewModel'
Map 'Zoom,ZoomIn,ZoomOut,ZoomSelection' ($core+'DocumentEditorViewModel/DocumentEditorViewModel.Display.cs') 'InitializeDisplayCommands'
Map 'Selection' 'src/DocView.Presentation.Wpf/DocumentEditor/DocumentEditorSurface.Menus.cs' 'ConfigureMenus'
Map 'SaveSelected,SavePart' 'src/DocView.Presentation.Wpf/DocumentSave/NativeDocumentSaveDesktop.cs' 'ShowSelectionAsync'
Map 'SaveSelectedAsStamp' ($core+'DocumentEditorViewModel/DocumentEditorViewModel.cs') 'DocumentEditorViewModel'
Map 'Columns' ($main+'MainWindow.Display.cs') 'OpenColumnsAsync'
Map 'ResetColumns' ($main+'MainWindow.NonFaxCommands.cs') 'ResetNativeDocumentColumnsAsync'
Map 'PageBack,PageForward' ($core+'PreviewViewModel/PreviewViewModel.cs') 'PreviewViewModel'
Map 'RotateCW,RotateCCW,DeletePart,PageMoveForward,PageMoveBack,Undo,Redo' ($core+'DocumentEditorViewModel/DocumentEditorViewModel.cs') 'DocumentEditorViewModel'
Map 'SendMessage,MarkReadMessages' ($main+'MainWindow.cs') 'MainWindow'
Map 'RefreshInfo,DocProperties,DocProperties_DBDoc' ($main+'MainWindow.Properties.cs') 'OpenPropertiesAsync'
Map 'SendEmail' ($main+'MainWindow.Features.cs') 'OpenNativeMailAsync'
Map 'SaveToDisk' ($main+'MainWindow.DiskOutput.cs') 'MainWindow'
Map 'Search,FindID' ($main+'MainWindow.Search.cs') 'MainWindow'
Map 'SettingsMailingLists' ($main+'MainWindow.cs') 'MainWindow'
Map 'SettingsDocumentLoad' ($main+'MainWindow.WorkflowSettings.cs') 'OpenWorkflowSettingsAsync'
Map 'SettingsGroupOrder,SettingsFilter' ($main+'MainWindow.Layout.cs') 'OpenCatalogPreferencesAsync'
Map 'SetMarkerTiffAnnotation,SetFrameTiffAnnotation,SetSimpleTextTiffAnnotation,SetTextWithBackgroundTiffAnnotation' 'src/DocView.Presentation.Wpf/DocumentEditor/DocumentEditorSurface.Menus.cs' 'ConfigureMenus'
Map 'ShowAllTiffAnnotations,HideAllTiffAnnotations,ShowCurrentUserTiffAnnotationsOnly' ($core+'DocumentEditorViewModel/EditorAnnotationGroupsViewModel.cs') 'EditorAnnotationGroupsViewModel'
Map 'SetStamp,SetDSP' 'src/DocView.Presentation.Wpf/DocumentEditor/DocumentEditingRuntime.Stamps.cs' 'DocumentEditingRuntime'
Map 'Links,LinkDoc,RefreshLinks' ($main+'MainWindow.Layout.cs') 'OpenLinksCoreAsync'
Map 'GotoScaner' ($main+'MainWindow.Features.cs') 'OpenExternalFoldersAsync'
Map 'NewWindow' ($main+'MainWindow.Documents.cs') 'OpenCurrentDocumentAsync'
Map 'Return' ($main+'MainWindow.NativeSave.cs') 'ReturnUdcAndOpenAsync'
Map 'Reprint' ($core+'Printing/PrintViewModel.cs') 'PrintViewModel'
Map 'SettingsFolder' ($main+'MainWindow.SharedFolders.cs') 'MainWindow'
Map 'AddDocData,AddEForm' ($main+'MainWindow.ElectronicForms.cs') 'OpenFormWorkflowAsync'
Map 'SelectPersonFolder' ($main+'MainWindow.DocumentMenu.cs') 'MainWindow'
Map 'DeleteDoc' ($main+'MainWindow.Features.cs') 'OpenNativeArchiveMutationAsync'
Map 'ScanCurrentDocument' ($main+'MainWindow.NonFaxCommands.cs') 'OpenNativeScannerAddAsync'
Map 'AddToWork,WorkPlaces,EndWork' ($main+'MainWindow.cs') 'MainWindow'
Map 'DeleteFromFound' ($core+'Search/SearchResultsViewModel.cs') 'SearchResultsViewModel'
Map 'Exit' ($main+'MainWindow.cs') 'OnClosing'
Map 'SettingsScaner' 'src/DocView.Presentation.Wpf/DocumentSave/NativeScannerDesktop.cs' 'NativeScannerDesktop'
Map 'Help' ($main+'MainWindow.NonFaxCommands.cs') 'OpenNativeHelpAsync'
$commandRows=Import-Csv docs/migration-command-map.csv
foreach($c in $commandRows){
    $legacy=$c.Source+'::'+$c.Handler+' [registration:'+ $c.Line+'; legacy cda8bc4]'
    if($c.Area -eq 'B18'){Add-Row ('CMD-'+$c.Command) $legacy 'Existing fax path frozen; no new review/proof' 'USER_DEFERRED_FAX' 'Fax paused by user' 'Deferred' '' 'New explicit fax assignment'; continue}
    if(-not $cmd.ContainsKey($c.Command)){throw ('UNMAPPED_COMMAND '+$c.Command)}
    $consumer=$cmd[$c.Command]; $path=Join-Path $root $consumer[0]
    if(-not (Test-Path -LiteralPath $path)){throw ('MISSING_CONSUMER_PATH '+$consumer[0])}
    if(-not (Get-Content -Raw -Encoding UTF8 -LiteralPath $path).Contains($consumer[1])){throw ('MISSING_SYMBOL '+$consumer[1])}
    $status='IMPLEMENTED_SCOPED'; $remaining='No new defect identified in mapped consumer; individual native/full legacy interaction acceptance not claimed'; $owner='A logic / B visual'; $dependency='Actual authorized operator/source fixture for full command acceptance'; $evidence=$old
    switch($c.Command){
        {$_ -in 'ZoomSelection','ResetColumns','Help','ScanCurrentDocument','SaveSelected'} {$status='IMPLEMENTATION_OPEN';$remaining='Scoped backend and affected checks passed; actual menu/view binding requires exact B handoff. Scanner current target must have an actual image.';$dependency='docs/handoffs/non-fax-logic-09/api-and-boundaries.md';$evidence=$new}
        'SavePart' {$status='IMPLEMENTATION_OPEN';$remaining='Portable stable subset capture exists. Native preparation has no remainder owner/review; ShowSelectionAsync refuses retained remainder before actor/access/discovery. This is a native P1 code gap, separate from UI and overwrite decision.';$owner='A native remainder composition / B existing views';$dependency='Native DocumentSaveRemainders retention/review/restart/cleanup contract and B chooser binding; ADR-0007 overwrite disabled';$evidence=$new}
        'SaveSelectedAsStamp' {$status='IMPLEMENTATION_OPEN';$consumer=@($consumer[0],'DocumentEditorViewModel (placement only; no catalog creation consumer)');$remaining='Legacy StampEditDialog creates an administrative catalog image plus rights/rules. Existing placement does not implement this command. Missing typed maintenance/cropped bitmap contract; do not substitute Download.';$owner='A backend contract / coordinator assignment';$dependency='Source-scoped stamp catalog image/rights/rules API and atomicity/refusal contract, then B owned dialog binding';$evidence='Legacy MainFormDialog.On_SaveSelectedAsStamp; Dialogs/StampEditDialog.cs; docs/features/document-stamps-assignment.md'}
        {$_ -in 'Save','SaveToDB'} {$status='DECISION_REQUIRED';$remaining='New-document/native new-rendition route exists; ordinary/previous printed in-place overwrite explicitly disabled';$dependency='ADR-0007 specific source overwrite decision; no automatic replacement';$evidence=$new}
        'Reprint' {$status='EXTERNAL_ACCEPTANCE_PENDING';$remaining='Explicit receipt-based BeginReprint and UDC return exist; legacy global ReprintArgs callback/driver contract is not proven equivalent';$dependency='Real permitted UDC driver/source callback fixture; original ReprintArgs parity review'}
        'PrintDoc' {$status='EXTERNAL_ACCEPTANCE_PENDING';$remaining='Actual image/imageless Report2005 entry exists; multi-form selection/source PrintDoc parity not proven. IPC PrintDocs remains its separate intentional no-op';$dependency='Permitted Report2005/form/printer fixture; HTML renderer remains MISSING_SPECIFIC_SOURCE'}
        'SettingsScaner' {$remaining='Legacy SelectScanner is intentionally empty. Existing actual scanner selection is separate; no new business action introduced';$dependency='None for source no-op; hardware acceptance only for separate scan action';$evidence='Legacy MainFormDialog.On_SettingsScaner / DocControl.SelectScanner; existing NativeScannerDesktop'}
    }
    Add-Row ('CMD-'+$c.Command) $legacy ($consumer -join '::') $status $remaining $owner $evidence $dependency
}
$areas=@{
 B01=@(($main+'MainWindow.LegacyLaunch.cs'),'MainWindow'); B02=@(($core+'Archive/ArchiveWorkspaceViewModel.cs'),'ArchiveWorkspaceViewModel');
 B03=@(($main+'MainWindow.cs'),'MainWindow'); B04=@(($core+'WorkHistoryViewModel/WorkHistoryViewModel.cs'),'WorkHistoryViewModel');
 B05=@(($core+'Folders/SharedFoldersViewModel.cs'),'SharedFoldersViewModel'); B06=@(($core+'Messages/MessageReadViewModel.cs'),'MessageReadViewModel');
 B07=@(($main+'MainWindow.MessageNotifications.cs'),'MainWindow'); B08=@(($core+'FoundSearchViewModel/FoundSearchViewModel.cs'),'FoundSearchViewModel');
 B09=@(($core+'CatalogViewModel/CatalogViewModel.cs'),'CatalogViewModel'); B10=@(($core+'PreviewViewModel/PreviewViewModel.cs'),'PreviewViewModel');
 B11=@(($core+'DocumentPropertiesViewModel/DocumentPropertiesViewModel.cs'),'DocumentPropertiesViewModel'); B12=@(($core+'DocumentEditorViewModel/DocumentEditorViewModel.cs'),'DocumentEditorViewModel');
 B13=@('src/DocView.Presentation.Wpf/DocumentSave/NativeDocumentSaveDesktop.cs','NativeDocumentSaveDesktop'); B14=@(($main+'MainWindow.DiskOutput.cs'),'MainWindow');
 B15=@('src/DocView.Presentation.Wpf/Mail/NativeMailDesktop.cs','NativeMailDesktop'); B16=@(($main+'MainWindow.Features.cs'),'OpenNativePrintAsync');
 B17=@('src/DocView.Presentation.Wpf/DocumentSave/NativeScannerDesktop.cs','NativeScannerDesktop'); B19=@(($main+'MainWindow.WorkflowSettings.cs'),'MainWindow')
}
foreach($p in (Import-Csv docs/migration-progress.csv | Where-Object {$_.Area -match '^B(0[1-9]|1[0-9])$'})){
    if($p.Area -eq 'B18'){Add-Row $p.Id 'Legacy fax scenario frozen' 'Existing fax implementation frozen' 'USER_DEFERRED_FAX' 'No new fax activity' 'Deferred' '' 'New explicit fax assignment';continue}
    $a=$areas[$p.Area];if(-not (Test-Path -LiteralPath $a[0])){throw ('MISSING_STAGE_CONSUMER '+$a[0])}
    $mapped=@($commandRows|Where-Object {$_.Area -eq $p.Area}|ForEach-Object {$_.Handler})
    $status='EXTERNAL_ACCEPTANCE_PENDING';$remaining='Mapped implementation exists; full stage native parity is not established by this affected assignment';$dep='Existing stage-specific permitted native/domain fixture; inherited gates retained'
    if($p.Area -in 'B12','B17','B19'){$status='IMPLEMENTATION_OPEN';$remaining='See command rows: exact B view binding and/or stamp maintenance/imageless scanner target contract remain';$dep='Exact handoff and remaining P2 rows; not a blanket external gate'}
    if($p.Id -eq 'B13.01'){$status='DECISION_REQUIRED';$remaining='Native NewDocument/CopyImage and exact capture ready; ordinary/previous printed/source-remainder overwrite disabled';$dep='ADR-0007 and B fragment/subset binding'}
    Add-Row $p.Id ('Kesco.App.Win.DocView/Forms/MainFormDialog.cs::MainFormDialog; handlers: '+($mapped -join ',')+'; scenario: '+$p.Scenario) ($a -join '::') $status $remaining 'A logic / B visual' ($old+'; '+$p.Evidence+'; '+$new) $dep
}
$findingMap=@{
 'BGA-001'=@('IMPLEMENTED_SCOPED',($main+'MainWindow.LegacyLaunch.cs::ConfigureLegacyLaunch'),'Bounded authenticated IPC/ready queue and source callbacks implemented','Permitted native OS/domain acceptance');
 'BGA-002'=@('IMPLEMENTED_SCOPED',($main+'MainWindow.cs::MainWindow'),'Original SQL message/read boundary and captured composer exist','Permitted native recipients/operator');
 'BGA-004'=@('IMPLEMENTATION_OPEN','Program.cs / DocumentEditorViewModel.CaptureArchiveOutputAsync / NativeDocumentSaveDesktop.ShowSelectionAsync','Exact pre-await capture fixed; fragment/subset backend ready; B view binding remains','B exact selection-output handoff');
 'BGA-005'=@('DECISION_REQUIRED','NativeDocumentSaveDesktop.ShowCopyAsync / ADR-0007','New-rendition copy implemented; source/previous printed overwrite disabled','ADR-0007 specific source contract');
 'BGA-006'=@('IMPLEMENTED_SCOPED','NativeArchiveMutationBoundary / NativeImageDeletionBoundary / DocumentSaveCoordinator.RecoverAsync','Original native deletes/merge, exact GUID and known-abort reason preserved','Permitted native archive refusal/unknown fixture');
 'BGA-007'=@('IMPLEMENTATION_OPEN','DocumentEditorViewModel.CaptureArchiveSelection / NativeDocumentSaveDesktop.ShowSelectionAsync','Portable stable subset/remainder capture ready; native preparation has no remainder owner/review and refuses before actor/access/discovery; overwrite decision separate','A native remainder retention/review/restart/cleanup composition; B existing chooser; ADR-0007 overwrite remains disabled');
 'BGA-008'=@('IMPLEMENTED_SCOPED','NativeDocumentSaveCompletion / DocumentSaveCoordinator completion continuation','Confirmed prefixes/identity/Unknown fence preserved; no optional replay','Permitted missing-group native fixture');
 'BGA-009'=@('IMPLEMENTED_SCOPED','NetworkDiskOutputPublisher / WindowsNetworkOutputTargetGuard','UNC support uses original authority/ack policy; unknown and unproven alias replacement refuse','Permitted network share identity fixture');
 'BGA-010'=@('IMPLEMENTED_SCOPED','PdfIncrementalMetadataAppender / ArchiveReleaseMetadataWriter','Earlier streaming/xref fixes present. Bounded metadata limits and explicit unsupported profiles retained','Specific unsupported PDF source before expanding contract');
 'BGA-013'=@('IMPLEMENTED_SCOPED',($main+'MainWindow.Features.cs::OpenExternalFoldersAsync'),'Source-derived SystemFolder/Scaner; Mails legacy enum is reserved, not a new workspace','Permitted source-derived physical directory');
 'BGA-014'=@('DECISION_REQUIRED','NativePrintDesktop / Report2005 producer and worker','Image/imageless Report2005 pipeline exists; HTML renderer has no specific accepted source','MISSING_SPECIFIC_SOURCE HTML renderer; real Report/printer USER_DEFERRED');
 'BGA-015'=@('IMPLEMENTATION_OPEN','NativeScannerDesktop.Create / Program.ScannerAdd','Existing image-backed target path ready; imageless current-document target still refused by existing identity contract','Typed native imageless acquisition target without invented image ID; B view binding');
 'BGA-016'=@('IMPLEMENTED_SCOPED',($main+'MainWindow.ElectronicForms.cs::OpenSavedFormHandoffAsync'),'Captured committed IDs/child handoff/optional failure without save replay exist','Permitted original electronic form endpoint');
 'BGA-017'=@('IMPLEMENTED_SCOPED','PagedSaveDirectoryViewModel / CatalogBrowser','Native paging (100) and captured lookup; earlier 1024 truncation removed','Permitted native type/person directory fixture');
 'BGA-018'=@('NOT_REPRODUCED',($main+'MainWindow.DocumentMenu.cs / ActualReadiness'),'Current owned actual demo Shared transitions/dialog read-close pass after UIA focus repair. Earlier failures preserved in base report. Original native symptom not reproduced','Original native Shared fixture; gui-follow-up report is scoped demo evidence');
 'BGA-019'=@('NOT_REPRODUCED','ProcessDocumentImageRenderer / ActualReadiness / ColdWorker','Exact cold-worker and current actual demo Catalog readiness pass. Original intermittent native cause not established','Original native cold-worker/catalog failure fixture');
 'BGA-020'=@('NOT_REPRODUCED',($main+'MainWindow.Display.cs / ActualReadiness'),'Current actual demo 96-DPI Catalog containment and maximize/restore pass. Full native DPI/HighContrast geometry is B visual ownership','B native matched-DPI/HighContrast window fixture')
}
$findings=(Get-Content -Raw -Encoding UTF8 docs/audits/b01-b18-gap-audit-2026-10-09/findings.json|ConvertFrom-Json).findings
foreach($f in $findings){
    if($f.id -in 'BGA-003','BGA-011','BGA-012','BGA-021'){Add-Row $f.id 'Historical fax finding frozen' 'Existing fax path frozen' 'USER_DEFERRED_FAX' 'Fax paused; no new proof' 'Deferred' '' 'New explicit fax assignment';continue}
    $v=$findingMap[$f.id];if(-not $v){throw ('UNMAPPED_FINDING '+$f.id)}
    $legacy=($f.legacySource|ForEach-Object {$_.path+'::'+$_.member}) -join '; '
    Add-Row $f.id $legacy $v[1] $v[0] $v[2] 'A logic / B visual where noted' ($old+'; '+$new) $v[3]
}
foreach($d in ($findings|Where-Object {$_.id -notin 'BGA-003','BGA-011','BGA-012','BGA-021'}|ForEach-Object {$_.relatedDivs}|Sort-Object -Unique)){
    $links=@($findings|Where-Object {$_.relatedDivs -contains $d -and $findingMap.ContainsKey($_.id)}|ForEach-Object {$_.id})
    $status=if($d -in 'ADR-0007','DIV-121','DIV-128','DIV-129','DIV-130','DIV-131'){'DECISION_REQUIRED'}else{'IMPLEMENTED_SCOPED'}
    Add-Row $d 'docs/legacy-divergences.md / existing decision source' ('See exact finding consumers: '+($links -join '; ')) $status 'Existing decision unchanged; linked findings retain their finer implementation/external gates. No new DIV claimed' 'Coordinator registry / A implementation' ($links -join '; ') 'Preserve existing decision; see linked rows for exact outstanding dependency'
}
foreach($c in (Import-Csv docs/migration-context-map.csv)){
    if($c.Context -in 'FaxIn','FaxOut'){Add-Row ('CTX-'+$c.Context) ($c.Source+'::'+$c.Context) 'Existing fax context frozen' 'USER_DEFERRED_FAX' 'No new fax activity' 'Deferred' '' 'New explicit fax assignment';continue}
    $v=switch($c.Context){'Scaner'{$findingMap['BGA-013'][1]};'SystemFolder'{$findingMap['BGA-013'][1]};'Mails'{'LegacyWorkspaceContext.Mails reserved source enum; NativeMailDesktop separate workflow'};default{($areas[$c.Areas.Split(';')[0]] -join '::')}}
    Add-Row ('CTX-'+$c.Context) ($c.Source+'::'+$c.Context+' [legacy cda8bc4]') $v 'IMPLEMENTED_SCOPED' 'Source/controlled scope only; fax excluded; command-specific gaps remain in command rows' 'A logic / B visual' ($old+'; '+$new) 'Permitted native context fixture; Mails reserved enum has no invented workspace'
}
Add-Row 'OPEN-STAMP-CATALOG' 'MainFormDialog.On_SaveSelectedAsStamp / Dialogs/StampEditDialog.cs::CheckNew: AddStamp, SetStampRights, SetStampRules' 'No native catalog maintenance consumer; placement only' 'IMPLEMENTATION_OPEN' 'Administrative crop-to-BMP/catalog create/update/rights/rules API and original partial-write outcome absent' 'A backend / coordinator contract' 'CMD-SaveSelectedAsStamp' 'Source-scoped maintenance contract; then B dialog and affected native refusal test'
Add-Row 'OPEN-SCAN-IMAGELESS' 'MainFormDialog.On_ScanCurrentDocument -> docControl.ScanNewCurrentDoc; UpdateCommand permits single DBDoc without image predicate' 'NativeDocumentSaveDesktop.CaptureAcquisitionTargetAsync / NativeAcquisitionTarget' 'IMPLEMENTATION_OPEN' 'Existing target identity requires actual image; unsigned imageless target cannot be captured safely by this contract' 'A backend / coordinator contract' 'BGA-015; CMD-ScanCurrentDocument' 'Typed property/content-only native target with actual document ID and fresh actor/rights/signature checks'
Add-Row 'OPEN-REPRINT-ARGS' 'MainFormDialog.On_Reprint / AppEnvironment.ReprintArgs' 'PrintViewModel.BeginReprint / native UDC return' 'EXTERNAL_ACCEPTANCE_PENDING' 'Receipt-based reprint does not itself prove global callback/driver parity; no guessed ReprintArgs payload' 'A native contract / USER_DEFERRED device' 'CMD-Reprint' 'Specific original UDC callback fixture; code gap, if reproduced, stays open'
Add-Row 'GUI-FOREGROUND' 'Original owned MainFormDialog interactive desktop' 'ActualRuntimeEdges.ActualReadinessAsync / root.SetFocus / exact window UIA lookup' 'IMPLEMENTED_SCOPED' 'Current runner foreground refusal resolved by owned UIA focus; 14 actual demo GUI checks pass. Original native symptom and B integrated routes remain separate' 'A probe' 'docs/audits/agent-a-logic-completion-2026-10-10/gui-follow-up.json; source 0757ef1863c58f40c009307789a3933f1e434f61' 'No activation gate remains in current demo run; preserve exact HWND, finite deadlines and own-process cleanup'
$dest=Join-Path $root 'docs/features/non-fax-logic-09/closure-ledger.csv'
$null=New-Item -ItemType Directory -Force -Path (Split-Path -Parent $dest)
$rows|Export-Csv -NoTypeInformation -Encoding UTF8 -LiteralPath $dest
$rows|Group-Object Status|Select-Object Name,Count
Write-Output ('Commands='+@($rows|Where-Object {$_.Id -like 'CMD-*'}).Count+'; contexts='+@($rows|Where-Object {$_.Id -like 'CTX-*'}).Count+'; findings='+@($rows|Where-Object {$_.Id -like 'BGA-*'}).Count+'; rows='+$rows.Count)
