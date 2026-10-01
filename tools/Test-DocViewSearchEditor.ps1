<#
.SYNOPSIS
Tests the lazy visual criterion editor, fixed constraints, saved-query confirmation and found/work lifecycle in the simulator.
.DESCRIPTION
Only the launcher-owned --demo process is automated. No SQL, production files or external messages. Screenshots stay outside Git.
#>
[CmdletBinding()]
param([string]$ArtifactDirectory=(Join-Path $env:TEMP ('docview-search-editor-ui-'+[guid]::NewGuid().ToString('N'))),[switch]$ScenarioWorker)
$ErrorActionPreference='Stop'
if(-not $ScenarioWorker){& "$PSScriptRoot\Invoke-DocViewUiScenario.ps1" -ScriptPath $PSCommandPath -ArtifactDirectory $ArtifactDirectory -TimeoutSeconds 240;return}
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
$exe=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'))
$info=[Diagnostics.ProcessStartInfo]::new($exe,'--demo');$info.UseShellExecute=$false
$process=[Diagnostics.Process]::Start($info)
$null=$process.Handle
$null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
[pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks} | ConvertTo-Json | Set-Content -Encoding UTF8 (Join-Path $ArtifactDirectory 'owned-process.json')
$checks=[Collections.Generic.List[string]]::new()
$steps=[Collections.Generic.List[object]]::new()
function Record-Step([string]$Action){
    $steps.Add([pscustomobject]@{Utc=[DateTime]::UtcNow.ToString('o');Action=$Action})
    $steps | ConvertTo-Json -Depth 4 | Set-Content -Encoding UTF8 (Join-Path $ArtifactDirectory 'steps.json')
    Write-Host "INFO: GUI — $Action"
    Write-State ''
}
function Write-State([string]$Expected){$script:stateVersion++;[pscustomobject]@{Version=$script:stateVersion;LastAction=$script:lastAction;ExpectedState=$Expected;WindowHandle=$mainHandle} | ConvertTo-Json | Set-Content -Encoding UTF8 (Join-Path $ArtifactDirectory 'state.json')}
function Wait-For([scriptblock]$Condition,[string]$Failure){Write-State $Failure;$watch=[Diagnostics.Stopwatch]::StartNew();do{if(& $Condition){return};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt 60);throw $Failure}
function Find-Control($Root,[string]$Id){if($null -eq $Root){return $null};$Root.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))}
function Act([string]$Action,[string]$Id,[string]$Text='',[long]$Window=$script:handle){
    $script:lastAction="$Action $Id"
    Record-Step $script:lastAction
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action $Action -ProcessId $process.Id -WindowHandle $Window -AutomationId $Id -Text $Text
}
function Choose-Name([string]$Id,[string]$Name){
    $script:lastAction="select item in $Id"
    Record-Step $script:lastAction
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
    Wait-For {$selection.Current.IsSelected} "Choice was not selected in $Id"
    if($null -ne $expand){$expand.Collapse()}
    if($null -ne $expand){Wait-For {$expand.Current.ExpandCollapseState -eq [Windows.Automation.ExpandCollapseState]::Collapsed} "Dropdown remained open in $Id"}
    Record-Step "selected and closed $Id"
}
function Ready{Wait-For {(Find-Control $dialog 'Found.Replace').Current.IsEnabled} 'Search queue pending'}
function Tab([string]$Id){Ready;Act 'select' $Id;Ready}
function Set-Xml([string]$Xml){Tab 'Found.XmlTab';Act 'set-text' 'Found.Xml' $Xml}
function Search([int]$Document){Act 'invoke' 'Found.Replace';Wait-For {(Find-Control $dialog 'Found.Status').Current.Name -eq 'Найденные обновлены: 1.' -and $null -ne (Find-Control $dialog "Found.Document.$Document")} 'Search returned wrong document'}
try{
    $null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
    Wait-For {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'Main missing'
    $mainHandle=[long]$process.MainWindowHandle;$root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$mainHandle)
    if($root.Current.AutomationId -ne 'DocView.MainWindow'){throw 'Initial window is not the expected archive owner.'}
    Wait-For {(Find-Control $root 'Archive.SearchFound').Current.IsEnabled} 'Archive not ready'
    Act 'invoke' 'Archive.SearchFound' '' $mainHandle
    Wait-For {$script:dialog=Find-Control $root 'Found.Window';$null -ne $dialog} 'Search missing'
    $script:handle=[long]$dialog.Current.NativeWindowHandle;Ready
    if($null -ne (Find-Control $dialog 'Found.CriterionType')){throw 'Hidden editor eagerly constructed'}
    Tab 'Found.CriteriaTab';Wait-For {$null -ne (Find-Control $dialog 'Found.CriterionType') -and (Find-Control $dialog 'Found.CriterionType').Current.IsEnabled} 'Editor missing'
    Choose-Name 'Found.CriterionType' 'Документ — Номер'
    Wait-For {$null -ne (Find-Control $dialog 'Found.CriterionField.value')} 'Selected criterion fields did not appear'
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory 'dropdown-selected.png')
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
    $exited=$process.WaitForExit(10000)
    [pscustomobject]@{Exited=$exited;ExitCode=if($exited){$process.ExitCode}else{$null}} | ConvertTo-Json | Set-Content -Encoding UTF8 (Join-Path $ArtifactDirectory 'shutdown.json')
    if(-not $exited -or $process.ExitCode -ne 0){
        try{$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action inspect -ProcessId $process.Id -WindowHandle $mainHandle -TimeoutSeconds 3 | ConvertTo-Json -Depth 8 | Set-Content -Encoding UTF8 (Join-Path $ArtifactDirectory 'owner-shutdown-failure.json')}catch{}
        throw "Owner shutdown failed: exited=$exited, exitCode=$($process.ExitCode)"
    }
    $checks.Add('owned-shutdown')
    $report=[pscustomobject]@{Scenario='B08 visual editor and saved lifecycle';Success=$true;Checks=$checks;UnexpectedDialogs=@();Artifacts=$ArtifactDirectory}
    $report | ConvertTo-Json -Depth 5 | Set-Content -Encoding UTF8 (Join-Path $ArtifactDirectory 'result.json')
    $report
}catch{
    $failure=$_
    Write-Host "WARNING: Failed after: $script:lastAction; artifacts: $ArtifactDirectory"
    [pscustomobject]@{Scenario='B08 visual editor and saved lifecycle';Success=$false;LastAction=$script:lastAction;Error=$failure.Exception.Message;Checks=$checks;Artifacts=$ArtifactDirectory} | ConvertTo-Json -Depth 5 | Set-Content -Encoding UTF8 (Join-Path $ArtifactDirectory 'result.json')
    if($handle -and -not $process.HasExited){
        try { & "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action inspect -ProcessId $process.Id -WindowHandle $handle -TimeoutSeconds 3 | ConvertTo-Json -Depth 8 | Set-Content -Encoding UTF8 (Join-Path $ArtifactDirectory 'failure.json') } catch { Write-Warning "UI inspection failed: $($_.Exception.Message)" }
        try { $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory 'failure.png') -TimeoutSeconds 3 } catch { Write-Warning "Screenshot failed: $($_.Exception.Message)" }
    }
    throw $failure
}
finally{if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)};$process.Dispose()}
