<#
.SYNOPSIS
Tests the lazy visual criterion editor, fixed constraints, saved-query confirmation and found/work lifecycle in the simulator.
.DESCRIPTION
Only the launcher-owned --demo process is automated. No SQL, production files or external messages. Screenshots stay outside Git.
#>
[CmdletBinding()]
param([string]$ArtifactDirectory=(Join-Path $env:TEMP ('docview-search-editor-ui-'+[guid]::NewGuid().ToString('N'))))
$ErrorActionPreference='Stop'
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
$exe=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'))
$info=[Diagnostics.ProcessStartInfo]::new($exe,'--demo');$info.UseShellExecute=$false
$process=[Diagnostics.Process]::Start($info)
$checks=[Collections.Generic.List[string]]::new()
function Wait-For([scriptblock]$Condition,[string]$Failure){$watch=[Diagnostics.Stopwatch]::StartNew();do{if(& $Condition){return};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt 60);throw $Failure}
function Find-Control($Root,[string]$Id){if($null -eq $Root){return $null};$Root.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))}
function Act([string]$Action,[string]$Id,[string]$Text='',[long]$Window=$script:handle){
    $script:lastAction="$Action $Id"
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action $Action -ProcessId $process.Id -WindowHandle $Window -AutomationId $Id -Text $Text
}
function Choose-Name([string]$Id,[string]$Name){
    $script:lastAction="select item in $Id"
    $control=Find-Control $dialog $Id
    $choiceFilter=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty,$Name)
    $expand=$null
    if($control.TryGetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern,[ref]$expand)){$expand.Expand()}
    Wait-For {$script:choice=$control.FindFirst([Windows.Automation.TreeScope]::Descendants,$choiceFilter);$null -ne $choice} "Choice missing in $Id"
    $selection=$null
    while($null -ne $choice -and -not $choice.TryGetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern,[ref]$selection)){
        $choice=[Windows.Automation.TreeWalker]::ControlViewWalker.GetParent($choice)
        if($null -ne $choice -and $choice.Equals($control)){throw "Selectable item missing in $Id"}
    }
    if($null -eq $selection){throw "Selectable item missing in $Id"}
    $selection.Select()
    if($null -ne $expand){$expand.Collapse()}
}
function Ready{Wait-For {(Find-Control $dialog 'Found.Replace').Current.IsEnabled} 'Search queue pending'}
function Tab([string]$Id){Ready;Act 'select' $Id;Ready}
function Set-Xml([string]$Xml){Tab 'Found.XmlTab';Act 'set-text' 'Found.Xml' $Xml}
function Search([int]$Document){Act 'invoke' 'Found.Replace';Wait-For {(Find-Control $dialog 'Found.Status').Current.Name -eq 'Найденные обновлены: 1.' -and $null -ne (Find-Control $dialog "Found.Document.$Document")} 'Search returned wrong document'}
try{
    $null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
    Wait-For {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'Main missing'
    $mainHandle=[long]$process.MainWindowHandle;$root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$mainHandle)
    Wait-For {(Find-Control $root 'Archive.SearchFound').Current.IsEnabled} 'Archive not ready'
    Act 'invoke' 'Archive.SearchFound' '' $mainHandle
    Wait-For {$script:dialog=Find-Control $root 'Found.Window';$null -ne $dialog} 'Search missing'
    $script:handle=[long]$dialog.Current.NativeWindowHandle;Ready
    if($null -ne (Find-Control $dialog 'Found.CriterionType')){throw 'Hidden editor eagerly constructed'}
    Tab 'Found.CriteriaTab';Wait-For {$null -ne (Find-Control $dialog 'Found.CriterionType') -and (Find-Control $dialog 'Found.CriterionType').Current.IsEnabled} 'Editor missing'
    Choose-Name 'Found.CriterionType' 'Документ — Номер'
    Act 'set-text' 'Found.CriterionField.value' 'Т-001'
    Act 'invoke' 'Found.ApplyCriterion';Ready
    Wait-For {$null -ne (Find-Control $dialog 'Found.Criterion.0')} 'Criterion not added'
    Search 1001
    $checks.Add('lazy-editor-add-number-contains-original-text')
    Act 'select' 'Found.Criterion.0'
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory 'criterion-editor.png')
    Set-Xml '<Options><Option name="КодДокумента" value="1001" fixed="true"/><Option name="future"/></Options>'
    Tab 'Found.CriteriaTab';Ready
    Act 'invoke' 'Found.ClearCriteria';Ready
    Act 'select' 'Found.Criterion.0'
    if((Find-Control $dialog 'Found.RemoveCriterion').Current.IsEnabled -or (Find-Control $dialog 'Found.ApplyCriterion').Current.IsEnabled){throw 'Fixed criterion became editable'}
    Search 1001;$checks.Add('clear-preserves-fixed-restriction')
    Tab 'Found.SavedTab';Ready
    Act 'set-text' 'Found.SavedName' 'GUI-B08-one';Act 'invoke' 'Found.SaveAsQuery';Ready
    Wait-For {(Find-Control $dialog 'Found.SavedStatus').Current.Name -eq 'Запрос сохранён.'} 'Save failed'
    Act 'set-text' 'Found.SavedName' 'GUI-B08-other';Act 'invoke' 'Found.SaveAsQuery';Ready
    Set-Xml '<Options><Option name="КодДокумента" value="1002"/></Options>'
    Tab 'Found.SavedTab';Act 'set-text' 'Found.SavedName' 'GUI-B08-one';Act 'invoke' 'Found.SaveAsQuery';Ready
    if(-not (Find-Control $dialog 'Found.ConfirmSaved').Current.IsEnabled){throw 'Overwrite not staged'}
    Act 'invoke' 'Found.CancelSaved'
    Choose-Name 'Found.SavedList' 'GUI-B08-one';Act 'invoke' 'Found.OpenSaved';Ready;Search 1001
    $checks.Add('save-as-and-cancelled-overwrite-preserve-original')
    Set-Xml '<Options><Option name="КодДокумента" value="1002"/></Options>'
    Tab 'Found.SavedTab';Act 'set-text' 'Found.SavedName' 'GUI-B08-one';Act 'invoke' 'Found.SaveAsQuery';Ready
    Act 'set-text' 'Found.SavedName' 'GUI-B08-changed'
    if((Find-Control $dialog 'Found.ConfirmSaved').Current.IsEnabled){throw 'Editor change retained stale confirmation'}
    Act 'set-text' 'Found.SavedName' 'GUI-B08-one';Act 'invoke' 'Found.SaveAsQuery';Ready
    Act 'invoke' 'Found.ConfirmSaved';Ready
    Choose-Name 'Found.SavedList' 'GUI-B08-one';Act 'invoke' 'Found.OpenSaved';Ready;Search 1002
    $checks.Add('edited-name-invalidates-confirmation-and-confirmed-overwrite-loads-new-xml')
    Act 'select' 'Found.Document.1002';Act 'invoke' 'Found.RemoveFound';Ready
    if($null -ne (Find-Control $dialog 'Found.Document.1002')){throw 'Found membership not removed'}
    Tab 'Found.IdTab';Act 'set-text' 'Found.Codes' '1001';Search 1001
    Act 'select' 'Found.Document.1001';Act 'invoke' 'Found.OpenDocument'
    Wait-For {$script:child=Find-Control $root 'DocumentWork.Window';$null -ne $child} 'Work child missing'
    $childHandle=[long]$child.Current.NativeWindowHandle
    Wait-For {(Find-Control $child 'DocumentWork.Title').Current.Name -like '*001*'} 'Captured document did not open'
    Act 'invoke' 'DocumentWork.Close' '' $childHandle
    Wait-For {$null -eq (Find-Control $root 'DocumentWork.Window')} 'Child did not drain'
    $checks.Add('remove-only-from-found-and-open-captured-document-work-child')
    Tab 'Found.SavedTab';Act 'invoke' 'Found.DeleteQuery';Ready
    if(-not (Find-Control $dialog 'Found.ConfirmSaved').Current.IsEnabled){throw 'Delete not staged'}
    Act 'invoke' 'Found.ConfirmSaved';Ready
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory 'saved-query-lifecycle.png')
    $checks.Add('explicit-saved-query-delete')
    Act 'close' '' '' $mainHandle
    if(-not $process.WaitForExit(10000) -or $process.ExitCode -ne 0){throw 'Owner shutdown failed'}
    $checks.Add('owned-shutdown')
    [pscustomobject]@{Scenario='B08 visual editor and saved lifecycle';Success=$true;Checks=$checks;UnexpectedDialogs=@();Artifacts=$ArtifactDirectory}
}catch{Write-Output "Failed after: $script:lastAction; artifacts: $ArtifactDirectory"; if($handle){ & "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action inspect -ProcessId $process.Id -WindowHandle $handle | ConvertTo-Json -Depth 8 | Set-Content -Encoding UTF8 (Join-Path $ArtifactDirectory 'failure.json') };throw}
finally{if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)};$process.Dispose()}
