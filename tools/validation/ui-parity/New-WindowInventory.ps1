<#
.SYNOPSIS
Inventories actual WPF windows, embedded surfaces, menus and native dialogs without launching legacy or querying SQL.
.DESCRIPTION
Source-reference status is deliberately separate from runtime visual acceptance. Reads the pinned legacy checkout;
does not build it, initialize its environment, edit submodules or infer external HTML layouts.
#>
[CmdletBinding()]
param([string]$LegacyRoot='C:\docView_migration\docView_old')
$ErrorActionPreference='Stop'
$repository=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..'))
$viewRoot=Join-Path $repository 'src\DocView.Presentation.Wpf'
$baseline='b2932ba0212052392787758ba763191a73214175'
$legacySha='cda8bc4eb27e7c72189ed40781b1d10cbebf1537'
$whitelist=Get-Content (Join-Path $repository 'docs\tasks\ui-parity-initial-whitelist.json') -Raw|ConvertFrom-Json
$legacyFiles=@(& rg --files $LegacyRoot)
$map=@{
    CatalogPreferencesWindow='SettingsGroupOrderDialog;SettingsDateFiltersDialog'
    CurrentOrganizationWindow='PropertesCurrentPersonDialog'
    CatalogShareWindow='CatalogNode;MessageForm'
    DocumentTypePickerWindow='SelectTypeDialog'
    TypeSelectionWindow='ТипДокументаSearchForm;BaseSearchForm'
    StoragePickerWindow='SelectArchiveDialog'
    PrintedFormPickerWindow='SelectPrintingFormDialog'
    LookupWindow='UserDialog;SelectEmployeeDialog'
    FolderNameWindow='WorkFolderNode;EnterStringDialog'
    FolderDeleteWindow='WorkFolderNode;MessageForm'
    FolderMoveWindow='FolderTree;WorkFolderNode'
    FolderRulesWindow='PropertiesFolderRuleViewDialog'
    FolderRuleEditorWindow='PropertiesFolderRuleSearchDialog'
    FolderRuleApplyWindow='PropertiesFolderRuleApplyDialog'
    SharedFolderAccessWindow='ShareWorkFolder'
    SharedFolderMembershipWindow='PropertiesSharedWorkFolderDialog;SharedWorkFolderNode'
    SourceSearchWindow='XmlSearchForm;SearchOptionsDialog'
    FoundSearchWindow='XmlSearchForm;SearchOptionsDialog'
    SearchChoiceWindow='ТипФайлаИзображенияSearchForm;SpreadOutHowSearchForm;BaseSearchForm'
    SearchDecisionWindow='XmlSearchForm;MessageForm'
    SearchDescriptionWindow='TextListSearchForm;TemplateListSearchForm;BaseSearchForm'
    SearchDocumentIdsWindow='КодДокументаSearchForm;BaseSearchForm'
    SearchDocumentPickerWindow='SelectDocUniversalDialog;DocControl'
    SearchEmployeesWindow='EmployeeListSearchForm;TwoEmployeesListsSearchForm;TemplateListSearchForm;BaseSearchForm;EmployeeBlock'
    SearchIntervalWindow='DateIntervalSearchForm;NumericIntervalSearchForm;BaseSearchForm'
    SearchLinkedDocumentWindow='LinkedDokumentSearchForm;BaseSearchForm'
    SearchNumberWindow='НомерSearchForm;BaseSearchForm'
    SearchPersonsWindow='PersonListNewSearchForm;BaseSearchForm;PersonBlock'
    SearchPrintedFormsWindow='ТипПечатнойФормыSearchForm;TemplateListSearchForm;BaseSearchForm'
    SearchQueryNameWindow='EnterStringDialog'
    SearchQueryReviewWindow='XmlSearchForm;MessageForm'
    SearchSaveAsWindow='SaveAsDialog'
    SearchSingleCatalogWindow='БухгалтерииSearchForm;ТипыФиноперацийSearchForm;BaseSearchForm'
    SearchStorageWindow='ХранилищеSearchForm;BaseSearchForm'
    SearchTextWindow='TextSearchForm;Text0SearchForm;BaseSearchForm'
    MainWindow='MainFormDialog;DocControl;InfoGrid'
    DocumentWindow='DocControl'
    DocumentPropertiesWindow='PropertiesDBDocDialog'
    DocumentRightsWindow='DocUserListDialog'
    DocumentLinksWindow='MenuList;CatalogNode'
    DocumentLinkRoleWindow='LinkTypeDialog'
    SimilarDocumentsWindow='SimilarDocsDialog'
    DocumentPropertyDecisionWindow='PropertiesDBDocDialog;MessageForm'
    DocumentSaveCompletionConfirmationWindow='AddDBDocDialog;MessageForm'
    DocumentSaveRecoveryWindow='AddDBDocDialog'
    DocumentSaveWarningWindow='AddDBDocDialog;MessageForm'
    EditingDraftWindow='DocControl;MessageForm'
    EditorAnnotationWindow='TiffAnnotationTextDialog;TiffAnnotationMarkerDialog;TiffAnnotationFrameDialog'
    EditorAnnotationGroupsWindow='DocControl;DocumentImageTiffAnnotationsModel'
    EditorOutputOptionsWindow='DocControl'
    DocumentEditorWindow='DocControl;ImageControl'
    DocumentSaveWindow='AddDBDocDialog'
    MailingListWindow='MailingListManageDialog;MailingListShareDialog'
    MailingListEditorWindow='MailingListEditDialog'
    BrowserOwnerWindow='UserDialog;PersonDialog'
    MessageSendWindow='SendMessageDialog'
    DocumentWorkWindow='DocControl'
    WorkBatchWindow='MainFormDialog'
    WebSelectionWindow='UserDialog;PersonDialog'
    ElectronicFormWorkflowWindow='DocControl'
    DocumentColumnsWindow='MainFormDialog'
    DocumentStampChoiceWindow='SelectStampDialog'
    SignatureEmployeeChoiceWindow='SelectEmployeeDialog'
    DocumentSignatureRemovalWindow='DocControl;MessageForm'
}
$variants=@{
    CatalogPreferencesWindow='grouping;document-date'
    FolderNameWindow='create;rename'
    SearchTextWindow='prefix-contains;free-text'
    SearchChoiceWindow='file-format;distribution-method'
    SearchIntervalWindow='date-equal;date-range;date-today;numeric-equal;numeric-range'
    SearchEmployeesWindow='single-list;two-lists;inline-hints;external-selector-deferred'
    SearchSingleCatalogWindow='accounting;financial-type'
    SharedFolderMembershipWindow='properties;add-membership;remove-membership'
    SourceSearchWindow='normal;find-id;read-only-chooser;saved-edit'
    SearchDecisionWindow='zero-results;unsupported-query;overwrite-query;delete-rule;remove-grant;remove-membership'
    DocumentTypePickerWindow='search-flags;no-search-flags;children;similar;empty'
    DocumentSaveWindow='step-one;step-two;validation'
    DocumentEditorWindow='existing;acquisition;annotations;conflict'
    WebSelectionWindow='employee;person;http;stdio'
}
$cases=@{
    CatalogPreferencesWindow='Catalog';CurrentOrganizationWindow='Catalog';CatalogShareWindow='Catalog'
    DocumentTypePickerWindow='TypeLookup';TypeSelectionWindow='TypeLookup';StoragePickerWindow='SourceEditors'
    PrintedFormPickerWindow='SourceEditors';FolderNameWindow='FolderCreate;FolderRename';FolderDeleteWindow='FolderDelete'
    FolderMoveWindow='FolderMove';FolderRulesWindow='FolderRules';FolderRuleEditorWindow='FolderRules';FolderRuleApplyWindow='FolderRules'
    SharedFolderAccessWindow='SharedFolders';SharedFolderMembershipWindow='SharedFolders';SourceSearchWindow='SourceSearch;SourceEditors;SavedQueryTree'
    SearchChoiceWindow='SourceEditors';SearchDecisionWindow='SourceSearch;FolderRules;SharedFolders';SearchDescriptionWindow='SourceEditors'
    SearchDocumentIdsWindow='SourceEditors';SearchDocumentPickerWindow='SourceSearch';SearchEmployeesWindow='SourceEditors'
    SearchIntervalWindow='SourceEditors';SearchLinkedDocumentWindow='SourceSearch';SearchNumberWindow='SourceEditors';SearchPersonsWindow='SourceEditors'
    SearchPrintedFormsWindow='SourceEditors';SearchQueryNameWindow='SavedQueryTree';SearchSaveAsWindow='SavedQueryTree'
    SearchSingleCatalogWindow='SourceEditors';SearchStorageWindow='SourceEditors';SearchTextWindow='SourceEditors'
}
$blocked=@{
    FoundSearchWindow='Compatibility view has different tabs/results composition; not used by the accepted SourceSearch scenarios. Requires A disposition.'
    LookupWindow='Generic local selector replaces externally hosted UserDialog; equivalent external HTML baseline unavailable. Do not redesign as a fake web picker.'
    SearchQueryReviewWindow='Separate legacy-adapter flow lacks a named current GUI checkpoint; retain approved DIV-008 review.'
    SharedFolderMembershipWindow='Source properties contain creator/allowed-employee controls, current view exposes summary only. A/coordinator must specify a visual contract preserving DIV-060 limited disclosure; do not restore unrestricted grants.'
    FolderMoveWindow='Legacy operation is drag/drop in FolderTree, with no matching standalone dialog. Preserve accessible replacement; no invented matched reference.'
}
function References([string]$Names){
    $paths=[Collections.Generic.List[string]]::new()
    foreach($name in ($Names -split ';')){
        foreach($file in $legacyFiles){
            if([IO.Path]::GetFileName($file) -in @(($name+'.cs'),($name+'.Designer.cs'),($name+'.resx'),($name+'.ru.resx'))){
                $paths.Add($file.Substring($LegacyRoot.TrimEnd('\/').Length+1).Replace('\','/'))
            }
        }
    }
    return ($paths -join ';')
}
function SourceClientSizes([string]$References){
    $sizes=[Collections.Generic.List[string]]::new()
    foreach($path in ($References -split ';')){
        if($path.EndsWith('.resx')){
            [xml]$resource=Get-Content -LiteralPath (Join-Path $LegacyRoot $path) -Raw -Encoding UTF8
            $client=$resource.SelectSingleNode('/root/data[@name="$this.ClientSize"]/value')
            if($client){$sizes.Add(([IO.Path]::GetFileName($path))+'='+$client.InnerText)}
        }
    }
    return ($sizes -join ';')
}
$rows=[Collections.Generic.List[object]]::new()
foreach($file in (& rg --files $viewRoot (Join-Path $repository 'src\DocView.Browser.Host') -g '*.cs')){
    $text=Get-Content -LiteralPath $file -Raw -Encoding UTF8
    $relative=$file.Substring($repository.Length+1).Replace('\','/')
    foreach($declaration in [regex]::Matches($text,'class\s+(\w+)\s*:\s*(?:System\.Windows\.)?Window\b')){
        $name=$declaration.Groups[1].Value;$assigned=$relative -in $whitelist.paths
        $status=if(-not $assigned){'A_OWNED'}elseif($name -in @('FolderMoveWindow','LookupWindow')){'BLOCKED_REFERENCE'}elseif($blocked.ContainsKey($name)){'WAITING_COMPLETION'}elseif($cases.ContainsKey($name)){'READY_FOR_VISUAL'}else{'BLOCKED_REFERENCE'}
        $references=if($map.ContainsKey($name)){References $map[$name]}else{''}
        if($references){$references+=';'+(References 'FreeDialog')}
        $variantList=if($variants.ContainsKey($name)){$variants[$name] -split ';'}else{@('default')}
        foreach($variant in $variantList){
            $rows.Add([pscustomobject][ordered]@{
                Id='window.'+$name+'.'+$variant;NewForm=$name;Variant=$variant;LegacyClasses=$map[$name];LegacySourceDesignerResx=$references
                LegacyRuntimeLayout=if($references){'SOURCE_REFERENCE_ONLY: constructor, inherited layout and resource overrides; see legacy-reference-map.md'}elseif($name -eq 'DocumentSaveStandWindow'){'Development stand root has no legacy production window counterpart'}else{'BLOCKED_REFERENCE: no verified mapping yet'}
                LegacyClientPixels=SourceClientSizes $references;LanguageDpiState='RU; neutral+ru overrides; source pixels/font autoscale; fresh --demo splitters; native96 observed, matched legacy DPI unknown'
                LegacySha=$legacySha;NewViewPaths=(@($relative)+@(& rg --files (Split-Path $file) -g ($name+'.*.cs') | ForEach-Object {$_.Substring($repository.Length+1).Replace('\','/')})) -join ';';FunctionalScope=if($cases[$name]){'supported stand: '+$cases[$name]}else{'not transferred to B; readiness not asserted'}
                FunctionalSha=$baseline;Owner=if($assigned){'B visual / A behavior'}else{'A'};VisualStatus=$status
                Differences=if($blocked[$name]){$blocked[$name]}else{'Comparison pending; production/matched runtime not asserted'}
                Evidence=if($cases[$name]){'docs/audits/combined-validation/gui-matrix.md; private before/after evidence manifest'}else{'source inventory only'}
            })
        }
    }
    foreach($kind in @('ContextMenu','Menu','Popup','OpenFileDialog','SaveFileDialog')){
        if($text -match ('\bnew\s+'+$kind+'\b')){
            $rows.Add([pscustomobject][ordered]@{
                Id='embedded.'+($relative -replace '[^A-Za-z0-9]','_')+'.'+$kind;NewForm=$kind;Variant='all declarations in owning source'
                LegacyClasses='owner call path';LegacySourceDesignerResx='see corresponding window and legacy-reference-map.md';LegacyRuntimeLayout='owner-controlled visibility and state'
                LegacySha=$legacySha;NewViewPaths=$relative;FunctionalScope='inventory only; preserve actions, predicates and ownership';FunctionalSha=$baseline
                Owner=if($kind -in @('OpenFileDialog','SaveFileDialog')){'OS-owned'}else{'A; B only within assigned view'};VisualStatus='A_OWNED';Differences='No independent authorization for embedded/shared menu changes';Evidence='source inventory'
            })
        }
    }
}
foreach($surface in @('Content/DocumentContentSurface.cs','Content/ThumbnailLane.cs','Messages/MessagePane.cs','DocumentEditor/DocumentEditorSurface.cs','Signatures/DocumentSignaturesPane.cs','Controls/WorkspaceDocumentGrid.cs','Controls/ArchiveFolderTree.cs')){
    $path='src/DocView.Presentation.Wpf/'+$surface
    if(Test-Path (Join-Path $repository $path)){
        $rows.Add([pscustomobject][ordered]@{Id='surface.'+([IO.Path]::GetFileNameWithoutExtension($surface));NewForm=$surface;Variant='embedded/main/standalone where composed';LegacyClasses='DocControl;MainFormDialog;InfoGrid';LegacySourceDesignerResx=(References 'DocControl;MainFormDialog;InfoGrid');LegacyRuntimeLayout='source reference only; B has no active surface reservation';LegacySha=$legacySha;NewViewPaths=$path;FunctionalScope='A owns implementation and transfer';FunctionalSha=$baseline;Owner='A';VisualStatus='A_OWNED';Differences='Not part of initial batch';Evidence='source inventory'})
    }
}
foreach($menu in @('Menu.Document','Menu.View','Menu.Notes','Menu.Settings','Menu.Goto','Menu.Send','Menu.Help','FolderTree.Context','DocumentGrid.Context')){
    $rows.Add([pscustomobject][ordered]@{Id='menu.'+$menu;NewForm='MainWindow menu/context';Variant=$menu;LegacyClasses='MainFormDialog;FolderTree;WorkFolderNode;CatalogNode';LegacySourceDesignerResx=(References 'MainFormDialog;FolderTree;WorkFolderNode;CatalogNode');LegacyRuntimeLayout='localized source menu plus runtime capability/submenu initialization';LegacySha=$legacySha;NewViewPaths='src/DocView.Presentation.Wpf/MainWindow/MainWindow.Layout.cs;src/DocView.Presentation.Wpf/MainWindow/MainWindow.DocumentMenu.cs';FunctionalScope='A owns actions and predicates; B inventory only';FunctionalSha=$baseline;Owner='A';VisualStatus='A_OWNED';Differences='Not reserved for B';Evidence='source inventory'})
}
$output=Join-Path $repository 'docs\ui-parity\window-inventory.csv'
$null=New-Item -ItemType Directory -Path (Split-Path $output) -Force
$columns=@($rows|ForEach-Object {$_.PSObject.Properties.Name}|Select-Object -Unique)
$rows|Sort-Object Id|Select-Object $columns|Export-Csv -LiteralPath $output -NoTypeInformation -Encoding UTF8
Write-Output ([pscustomobject]@{Rows=$rows.Count;Windows=@($rows|Where-Object {$_.Id.StartsWith('window.')}|Select-Object NewForm -Unique).Count;Output=$output})
