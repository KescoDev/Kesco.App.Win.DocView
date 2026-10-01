<#
.SYNOPSIS
Checks ID search, three found-set operations, paging and reopen through scoped UI Automation.
.DESCRIPTION
Uses --demo only. No production documents, SQL writes or external messages. Artifacts stay outside Git.
#>
[CmdletBinding()]
param([string]$ArtifactDirectory=(Join-Path $env:TEMP ('docview-found-ui-'+[guid]::NewGuid().ToString('N'))))
$ErrorActionPreference='Stop'
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
$exe=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'))
$info=[Diagnostics.ProcessStartInfo]::new($exe,'--demo-content-missing');$info.UseShellExecute=$false
$process=[Diagnostics.Process]::Start($info)
$checks=[Collections.Generic.List[string]]::new()
function Wait-For([scriptblock]$Condition,[string]$Failure){$watch=[Diagnostics.Stopwatch]::StartNew();do{if(& $Condition){return};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt 20);throw $Failure}
function Find-Control($Root,[string]$Id){if($null -eq $Root){return $null};$Root.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))}
function Act([string]$Action,[string]$Id,[string]$Text='',[long]$Window=$script:handle){
    $script:lastAction="$Action $Id"
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action $Action -ProcessId $process.Id -WindowHandle $Window -AutomationId $Id -Text $Text
}
function Open-Search{
    Act 'invoke' 'Archive.SearchFound' '' $mainHandle
    # Retain the element observed by the wait; a second UIA lookup can still be transiently empty.
    Wait-For {$script:dialog=Find-Control $root 'Found.Window';$null -ne $script:dialog} 'Search window missing'
    $script:handle=[long]$dialog.Current.NativeWindowHandle
    Wait-For {(Find-Control $dialog 'Found.Refresh').Current.IsEnabled} 'Search read pending'
}
function Search([string]$Ids,[string]$Mode,[int]$Count){
    Act 'set-text' 'Found.Codes' $Ids;Act 'invoke' ('Found.'+$Mode)
    Wait-For {(Find-Control $dialog 'Found.Replace').Current.IsEnabled -and (Find-Control $dialog 'Found.Status').Current.Name -eq "Найденные обновлены: $Count."} 'Search result differs'
}
try{
    Wait-For {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'Main missing'
    $mainHandle=[long]$process.MainWindowHandle;$root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$mainHandle)
    Wait-For {(Find-Control $root 'Archive.SearchFound').Current.IsEnabled} 'Archive not ready'
    Open-Search
    Search '1001,1002,1002,999999' 'Replace' 2
    Search '1002,1003' 'Add' 3
    Search '1002,1004' 'Intersect' 1
    Wait-For {$null -ne (Find-Control $dialog 'Found.Document.1002')} 'Intersection row missing'
    if($null -ne (Find-Control $dialog 'Found.Document.1001')){throw 'Old intersection row retained'}
    $checks.Add('replace-add-intersect-deduplication-and-unavailable-id')
    Act 'set-text' 'Found.Codes' 'bad';Act 'invoke' 'Found.Replace'
    Wait-For {(Find-Control $dialog 'Found.Status').Current.Name -like 'Укажите положительные*'} 'Invalid input not rejected'
    if($null -eq (Find-Control $dialog 'Found.Document.1002')){throw 'Invalid input removed found rows'}
    $checks.Add('invalid-input-preserves-results')
    # XML controls are created on first tab activation. Current IDs/date are supported;
    # malformed values and not-yet-supported criteria require explicit skip approval.
    Act 'select' 'Found.XmlTab'
    Wait-For {$null -ne (Find-Control $dialog 'Found.Xml')} 'Lazy XML editor missing'
    Act 'set-text' 'Found.Xml' '<Options><Option name="находится в Работе" value="42"/></Options>'
    Act 'invoke' 'Found.Replace'
    Wait-For {(Find-Control $dialog 'Found.Status').Current.Name -eq 'Найденные обновлены: 0.'} 'Explicit employee was replaced by current'
    Act 'set-text' 'Found.Xml' '<Options><Option name="находится в Работе"/><Option name="КодДокумента" value="1002"/></Options>'
    Act 'invoke' 'Found.Replace'
    Wait-For {(Find-Control $dialog 'Found.Status').Current.Name -eq 'Найденные обновлены: 1.'} 'Empty employee did not use current operator'
    if($null -eq (Find-Control $dialog 'Found.Document.1002')){throw 'Current work criterion returned wrong result'}
    $checks.Add('DIV-009-explicit-employee-preserved-empty-current')
    Act 'set-text' 'Found.Xml' '<Options><Option name="КодДокумента" value="1001,1002"/><Option name="Дата" min="29.09.2026" max="29.09.2026"/></Options>'
    Act 'invoke' 'Found.Replace'
    Wait-For {(Find-Control $dialog 'Found.Status').Current.Name -eq 'Найденные обновлены: 1.'} 'XML date search differs'
    if($null -eq (Find-Control $dialog 'Found.Document.1001')){throw 'XML date boundary returned wrong document'}
    Act 'set-text' 'Found.Xml' '<Options><Option name="КодДокумента" value="1002"/><Option name="Дата" min="broken"/></Options>'
    Act 'invoke' 'Found.Replace'
    Wait-For {(Find-Control $dialog 'Found.ConfirmXml').Current.IsEnabled} 'Skip confirmation missing'
    if($null -eq (Find-Control $dialog 'Found.Document.1001')){throw 'Unconfirmed XML changed results'}
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory 'xml-review.png')
    Act 'set-text' 'Found.Xml' '<Options><Option name="КодДокумента" value="1003"/><Option name="unknown"/></Options>'
    if((Find-Control $dialog 'Found.ConfirmXml').Current.IsEnabled){throw 'Editing retained stale confirmation'}
    Act 'invoke' 'Found.Add'
    Wait-For {(Find-Control $dialog 'Found.ConfirmXml').Current.IsEnabled} 'Updated confirmation missing'
    Act 'invoke' 'Found.ConfirmXml'
    Wait-For {(Find-Control $dialog 'Found.Status').Current.Name -eq 'Найденные обновлены: 2. Пропущено условий по подтверждению: 1.'} 'Confirmed XML add differs'
    if($null -eq (Find-Control $dialog 'Found.Document.1003')){throw 'Confirmed criterion was not used'}
    Act 'set-text' 'Found.Xml' '<Options><Option'
    Act 'invoke' 'Found.Replace'
    Wait-For {(Find-Control $dialog 'Found.Status').Current.Name -like 'XML невалиден*'} 'Malformed XML not diagnosed'
    if((Find-Control $dialog 'Found.ConfirmXml').Current.IsEnabled){throw 'Malformed XML offered unrestricted search'}
    Act 'set-text' 'Found.Xml' '<Options><Option name="unsupported"/></Options>'
    Act 'invoke' 'Found.Replace'
    Wait-For {(Find-Control $dialog 'Found.Status').Current.Name -like '*БЕЗ ОГРАНИЧЕНИЙ*'} 'Unrestricted warning missing'
    Act 'invoke' 'Found.CancelXml'
    if((Find-Control $dialog 'Found.ConfirmXml').Current.IsEnabled){throw 'Cancelled review still executable'}
    if($null -eq (Find-Control $dialog 'Found.Document.1003')){throw 'Cancelled review changed results'}
    $checks.Add('lazy-xml-date-criteria-explicit-skip-edit-invalidation-and-malformed-preservation')
    Act 'set-text' 'Found.Xml' '<Options><Option name="Image.Fax"/><Option name="КодДокумента" value="1001,1002,1003"/></Options>'
    Act 'invoke' 'Found.Replace'
    Wait-For {(Find-Control $dialog 'Found.Status').Current.Name -eq 'Найденные обновлены: 1.'} 'Fax criterion included email or failed fax'
    if($null -eq (Find-Control $dialog 'Found.Document.1002')){throw 'Successful fax document missing'}
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory 'fax-search.png')
    Act 'set-text' 'Found.Xml' '<Options><Option name="Image.NotFax"/><Option name="КодДокумента" value="1001,1002,1003"/></Options>'
    Act 'invoke' 'Found.Replace'
    Wait-For {(Find-Control $dialog 'Found.Status').Current.Name -eq 'Найденные обновлены: 2.'} 'Negative fax criterion differs'
    if($null -eq (Find-Control $dialog 'Found.Document.1001') -or $null -eq (Find-Control $dialog 'Found.Document.1003')){throw 'Negative fax is not the complement'}
    $checks.Add('DIV-010-repaired-fax-excludes-email-and-failure-negative-complement')
    $literalXml='<Options><Option name="Image.SpreadOutHow" value="1"/><Option name="Image.SpreadOutWhere" value="demo@example.test" mode="intext"/></Options>'
    Act 'set-text' 'Found.Xml' $literalXml; Act 'invoke' 'Found.Replace'
    Wait-For {(Find-Control $dialog 'Found.Status').Current.Name -eq 'Найденные обновлены: 1.'} 'Literal email search differs'
    if($null -eq (Find-Control $dialog 'Found.Document.1001')){throw 'Literal email document missing'}
    $valuePattern=(Find-Control $dialog 'Found.Xml').GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern)
    if($valuePattern.Current.Value -ne $literalXml){throw 'Search modified original XML'}
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory 'literal-email-search.png')
    Act 'set-text' 'Found.Xml' '<Options><Option name="Image.SpreadOutHow" value="1"/><Option name="Image.SpreadOutWhere" value="%" mode="intext"/></Options>'
    Act 'invoke' 'Found.Replace'
    Wait-For {(Find-Control $dialog 'Found.Status').Current.Name -eq 'Найденные обновлены: 0.'} 'Literal percent broadened search'
    $checks.Add('DIV-011-literal-email-original-XML-and-percent-not-wildcard')
    Act 'set-text' 'Found.Xml' '<Options><Option name="Название" value="договор 002"/><Option name="Номер" value="002"/></Options>'
    Act 'invoke' 'Found.Replace'
    Wait-For {(Find-Control $dialog 'Found.Status').Current.Name -eq 'Найденные обновлены: 1.'} 'Title/number intersection differs'
    if($null -eq (Find-Control $dialog 'Found.Document.1002')){throw 'Title/number returned wrong document'}
    Act 'set-text' 'Found.Xml' '<Options><Option name="Номер" value="T-002"/></Options>'
    Act 'invoke' 'Found.Replace'
    Wait-For {(Find-Control $dialog 'Found.Status').Current.Name -eq 'Найденные обновлены: 1.'} 'Latin/cyrillic number equivalence differs'
    if($null -eq (Find-Control $dialog 'Found.Document.1002')){throw 'Latin T did not match cyrillic number'}
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory 'title-number-search.png')
    $checks.Add('title-number-conjunction-suffix-and-character-equivalence')
    $freeXml='<Options><Option name="КодДокумента" value="1005,1006"/><Option name="СтрокаПоиска" value="MOTOR-123 NoA-123"/></Options>'
    Act 'set-text' 'Found.Xml' $freeXml
    Act 'invoke' 'Found.Replace'
    Wait-For {(Find-Control $dialog 'Found.Status').Current.Name -eq 'Найденные обновлены: 2.' -and (Find-Control $dialog 'Found.XmlReview').Current.Name -like '*MOTOR-123 | NoA-123*'} 'Free-search lost literal identifiers'
    if($null -eq (Find-Control $dialog 'Found.Document.1005') -or $null -eq (Find-Control $dialog 'Found.Document.1006')){throw 'Free-search identifiers did not match'}
    if((Find-Control $dialog 'Found.Xml').GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value -ne $freeXml){throw 'Free-search modified original input'}
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory 'free-search-token-review.png')
    Act 'set-text' 'Found.Xml' '<Options><Option name="СтрокаПоиска" value="2026-09-25"/></Options>'
    Act 'invoke' 'Found.Replace'
    Wait-For {(Find-Control $dialog 'Found.Status').Current.Name -eq 'Найденные обновлены: 1.' -and $null -ne (Find-Control $dialog 'Found.Document.1005')} 'ISO date was guessed or permuted'
    $checks.Add('DIV-016-literal-free-search-and-DIV-017-explicit-date')
    $descriptionXml='<Options><Option name="Описание" value="Alpha,O&apos;Brien_%[x]~" mode="and"/></Options>'
    Act 'set-text' 'Found.Xml' $descriptionXml
    Act 'invoke' 'Found.Replace'
    Wait-For {(Find-Control $dialog 'Found.Status').Current.Name -eq 'Найденные обновлены: 1.' -and (Find-Control $dialog 'Found.XmlReview').Current.Name -like '*описание содержит (И)*'} 'Description search did not finish'
    if($null -eq (Find-Control $dialog 'Found.Document.1005')){throw 'Literal description AND did not select the expected document'}
    if((Find-Control $dialog 'Found.Xml').GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value -ne $descriptionXml){throw 'Description search modified original XML'}
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory 'description-literal.png')
    $checks.Add('description-list-and-literal-apostrophe-and-wildcards')
    foreach($typeSelection in @('1,1C','1C,1')){
        $typeXml='<Options><Option name="КодДокумента" value="1005,1006"/><Option name="ТипДокумента" value="'+$typeSelection+'"/></Options>'
        Act 'set-text' 'Found.Xml' $typeXml
        Act 'invoke' 'Found.Replace'
        Wait-For {(Find-Control $dialog 'Found.Status').Current.Name -eq 'Найденные обновлены: 2.'} 'Type selection order discarded descendants'
        if($null -eq (Find-Control $dialog 'Found.Document.1006')){throw 'Descendant type missing'}
        if((Find-Control $dialog 'Found.Xml').GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value -ne $typeXml){throw 'Type search changed original XML'}
    }
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory 'type-selection-union.png')
    Act 'set-text' 'Found.Xml' '<Options><Option name="ТипДокумента" value="999999C"/></Options>'
    Act 'invoke' 'Found.Replace'
    Wait-For {(Find-Control $dialog 'Found.Status').Current.Name -eq 'Найденные обновлены: 0.'} 'Missing type silently broadened search'
    $checks.Add('DIV-018-type-union-and-DIV-019-missing-type-empty-result')
    $formXml='<Options><Option name="КодДокумента" value="1001,1002,1003,1004"/><Option name="ОтсутствуетПечатнаяФорма" value="A;B" mode="and"/></Options>'
    Act 'set-text' 'Found.Xml' $formXml
    Act 'invoke' 'Found.Replace'
    Wait-For {(Find-Control $dialog 'Found.Status').Current.Name -eq 'Найденные обновлены: 1.' -and $null -ne (Find-Control $dialog 'Found.Document.1004')} 'Missing printed form AND matched existing forms'
    if((Find-Control $dialog 'Found.Xml').GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value -ne $formXml){throw 'Printed-form search changed original XML'}
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory 'printed-form-absence.png')
    Act 'set-text' 'Found.Xml' ($formXml.Replace('mode="and"','mode="or"'))
    Act 'invoke' 'Found.Replace'
    Wait-For {(Find-Control $dialog 'Found.Status').Current.Name -eq 'Найденные обновлены: 3.'} 'Missing printed form OR did not match individual absences'
    if($null -ne (Find-Control $dialog 'Found.Document.1001')){throw 'Both present forms incorrectly satisfy absence'}
    Act 'set-text' 'Found.Xml' ($formXml.Replace('ОтсутствуетПечатнаяФорма','ПечатнаяФорма'))
    Act 'invoke' 'Found.Replace'
    Wait-For {(Find-Control $dialog 'Found.Status').Current.Name -eq 'Найденные обновлены: 1.' -and $null -ne (Find-Control $dialog 'Found.Document.1001')} 'Printed form presence AND differs'
    $checks.Add('DIV-020-printed-form-presence-and-individual-absence-quantifiers')
    Act 'set-text' 'Found.Xml' '<Options><Option name="КодДокумента" value="1003,1008,1125"/><Option name="ЭлФормаОтсутствует"/></Options>'
    Act 'invoke' 'Found.Replace'
    Wait-For {(Find-Control $dialog 'Found.Status').Current.Name -eq 'Найденные обновлены: 2.' -and (Find-Control $dialog 'Found.IntegrityError').Current.Name -like '*Ошибка целостности БД*'} 'Absent form filter lost damaged-row diagnostic'
    if($null -eq (Find-Control $dialog 'Found.Document.1125')){throw 'Content search hid damaged document'}
    Act 'set-text' 'Found.Xml' '<Options><Option name="КодДокумента" value="1003,1008,1125"/><Option name="Image.ИзображениеОтсутствует"/></Options>'
    Act 'invoke' 'Found.Replace'
    Wait-For {(Find-Control $dialog 'Found.Status').Current.Name -eq 'Найденные обновлены: 2.' -and $null -ne (Find-Control $dialog 'Found.Document.1008')} 'Absent image alias differs'
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory 'content-presence-search.png')
    $checks.Add('content-existence-with-DIV-013-diagnostic-and-legacy-image-alias')
    $incomingXml='<Options><Option name="Image.Получено"/></Options>'
    Act 'set-text' 'Found.Xml' $incomingXml
    Act 'invoke' 'Found.Replace'
    Wait-For {(Find-Control $dialog 'Found.Status').Current.Name -eq 'Найденные обновлены: 2.' -and $null -ne (Find-Control $dialog 'Found.Document.1004') -and $null -ne (Find-Control $dialog 'Found.Document.1005')} 'Incoming fax direction or unrestricted status differs'
    if((Find-Control $dialog 'Found.Xml').GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value -ne $incomingXml){throw 'Incoming fax search changed XML'}
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory 'incoming-fax-search.png')
    $checks.Add('DIV-021-restored-incoming-fax-with-unrestricted-status')
    $storageXml='<Options><Option name="КодДокумента" value="1001,1002,1003,1004,1008"/><Option name="Image.Хранилище" value="1" subnodes="true"/></Options>'
    Act 'set-text' 'Found.Xml' $storageXml
    Act 'invoke' 'Found.Replace'
    Wait-For {(Find-Control $dialog 'Found.Status').Current.Name -eq 'Найденные обновлены: 3.'} 'Storage descendants were not included'
    Act 'set-text' 'Found.Xml' '<Options><Option name="Image.Хранилище" value="999999999" subnodes="true"/></Options>'
    Act 'invoke' 'Found.Add'
    Wait-For {(Find-Control $dialog 'Found.Status').Current.Name -eq 'Найденные обновлены: 3.'} 'Missing storage changed added results'
    Act 'invoke' 'Found.Intersect'
    Wait-For {(Find-Control $dialog 'Found.Status').Current.Name -eq 'Найденные обновлены: 0.'} 'Missing storage failed instead of matching nothing'
    Act 'set-text' 'Found.Xml' '<Options><Option name="КодДокумента" value="1001,1002,1003,1004,1008"/><Option name="Image.НеВХранилище" value="0"/></Options>'
    Act 'invoke' 'Found.Replace'
    Wait-For {(Find-Control $dialog 'Found.Status').Current.Name -eq 'Найденные обновлены: 1.' -and $null -ne (Find-Control $dialog 'Found.Document.1004')} 'Storage absence lost image existence requirement'
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory 'storage-search.png')
    $checks.Add('DIV-022-storage-subtrees-empty-missing-root-and-document-wide-exclusion')
    $metadataXml='<Options><Option name="КодДокумента" value="1001,1002,1003,1008"/><Option name="Image.РазмерИзображения" max="100"/><Option name="Image.КоличествоСтраниц" min="20"/></Options>'
    Act 'set-text' 'Found.Xml' $metadataXml
    Act 'invoke' 'Found.Replace'
    Wait-For {(Find-Control $dialog 'Found.Status').Current.Name -eq 'Найденные обновлены: 1.' -and $null -ne (Find-Control $dialog 'Found.Document.1003')} 'Metadata filters matched different images'
    if((Find-Control $dialog 'Found.Xml').GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value -ne $metadataXml){throw 'Metadata search rewrote original XML'}
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory 'image-metadata-search.png')
    Act 'set-text' 'Found.Xml' '<Options><Option name="КодДокумента" value="1001,1002,1003,1008"/><Option name="Image.ТипФайлаИзображения" value="2"/><Option name="Image.Хранилище" value="1"/></Options>'
    Act 'invoke' 'Found.Replace'
    Wait-For {(Find-Control $dialog 'Found.Status').Current.Name -eq 'Найденные обновлены: 0.'} 'Format and storage matched different images'
    Act 'set-text' 'Found.Xml' '<Options><Option name="КодДокумента" value="1001,1002,1003,1008"/><Option name="Image.ТипФайлаИзображения" value="3"/></Options>'
    Act 'invoke' 'Found.Replace'
    Wait-For {(Find-Control $dialog 'Found.Status').Current.Name -eq 'Найденные обновлены: 3.'} 'Both stored formats lost image existence requirement'
    $checks.Add('image-metadata-inclusive-ranges-and-same-image-storage-format-correlation')
    Act 'set-text' 'Found.Xml' '<Options><Option name="КодДокумента" value="1001,1002,1003,1004"/><Option name="Выполнен" value="1,2" mode="and"/></Options>'
    Act 'invoke' 'Found.Replace'
    Wait-For {(Find-Control $dialog 'Found.Status').Current.Name -eq 'Найденные обновлены: 0.'} 'Completion AND broadened to any employee'
    Act 'set-text' 'Found.Xml' '<Options><Option name="КодДокумента" value="1001,1002,1003,1004"/><Option name="Выполнен" value="1,2" mode="or"/></Options>'
    Act 'invoke' 'Found.Replace'
    Wait-For {(Find-Control $dialog 'Found.Status').Current.Name -eq 'Найденные обновлены: 3.'} 'Completion OR or all-image rule differs'
    if($null -ne (Find-Control $dialog 'Found.Document.1003')){throw 'Different authors across images incorrectly satisfy one selected author'}
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory 'completion-employees.png')
    Act 'set-text' 'Found.Xml' '<Options><Option name="КодДокумента" value="1124"/><Option name="Выполнен"/><Option name="НеВыполнен"/></Options>'
    Act 'invoke' 'Found.Replace'
    Wait-For {(Find-Control $dialog 'Found.Status').Current.Name -eq 'Найденные обновлены: 1.' -and (Find-Control $dialog 'Found.IntegrityError').Current.Name -like '*завершающая подпись есть*'} 'DIV-014 overlapping predicates changed'
    $checks.Add('DIV-015-completion-AND-OR-and-DIV-014-overlap-diagnostic')
    Act 'select' 'Found.IdTab'
    Search ((1001..1125)-join ',') 'Replace' 125
    Wait-For {(Find-Control $dialog 'Found.IntegrityError').Current.Name -like '*Ошибка целостности БД*'} 'Offscreen integrity error missing'
    Act 'invoke' 'Found.Next'
    Wait-For {(Find-Control $dialog 'Found.Status').Current.Name -eq 'Найденные: 101–125.'} 'Last page not loaded'
    if((Find-Control $dialog 'Found.Next').Current.IsEnabled){throw 'Paging beyond final page enabled'}
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory 'found-last-page.png')
    Act 'invoke' 'Found.Close'
    Wait-For {$null -eq (Find-Control $root 'Found.Window') -and (Find-Control $root 'Archive.SearchFound').Current.IsEnabled} 'Search did not close'
    Open-Search
    Wait-For {$null -ne (Find-Control $dialog 'Found.Document.1001')} 'Persisted set lost on reopen'
    $checks.Add('bounded-paging-and-persisted-reopen')
    Search '1125' 'Replace' 1
    Wait-For {$null -ne (Find-Control $dialog 'Found.Document.1125') -and (Find-Control $dialog 'Found.IntegrityError').Current.Name -like '*1125*'} 'Damaged document hidden or error missing'
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory 'content-integrity-error.png')
    Act 'invoke' 'Found.Refresh'
    Wait-For {(Find-Control $dialog 'Found.Refresh').Current.IsEnabled -and (Find-Control $dialog 'Found.IntegrityError').Current.Name -like '*1125*'} 'Refresh lost integrity error'
    Search '1001' 'Replace' 1
    Wait-For {$errorControl=Find-Control $dialog 'Found.IntegrityError'; $null -ne (Find-Control $dialog 'Found.Document.1001') -and ($null -eq $errorControl -or $errorControl.Current.Name -eq '')} 'Old integrity error retained after clean result'
    $checks.Add('DIV-013-error-with-legacy-row-retained-refresh-and-recovery')
    Search '1124' 'Replace' 1
    Wait-For {$null -ne (Find-Control $dialog 'Found.Document.1124') -and (Find-Control $dialog 'Found.IntegrityError').Current.Name -like '*завершающая подпись есть*1124*'} 'Signature without form not diagnosed'
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory 'signature-integrity-error.png')
    Act 'invoke' 'Found.Close'
    Wait-For {$null -eq (Find-Control $root 'Found.Window')} 'Search did not close'
    Open-Search
    Wait-For {(Find-Control $dialog 'Found.IntegrityError').Current.Name -like '*завершающая подпись есть*1124*'} 'Reopen lost signature error'
    $checks.Add('DIV-014-signature-without-form-error-retained-row-and-reopen')
    Act 'close' '' '' $mainHandle
    if(-not $process.WaitForExit(10000) -or $process.ExitCode -ne 0){throw 'Search owner shutdown failed'}
    $checks.Add('owned-shutdown')
    [pscustomobject]@{Scenario='Found ID and reviewed XML search';Success=$true;Checks=$checks;UnexpectedDialogs=@();Artifacts=$ArtifactDirectory}
}catch{Write-Output "Failed after: $script:lastAction";throw}
finally{if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)};$process.Dispose()}
