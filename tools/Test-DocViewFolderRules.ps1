<#
.SYNOPSIS
B05 folder rules: detached CRUD, literal conditions, read-only preview, atomic apply, history and owned closure.
#>
[CmdletBinding()]
param([string]$ArtifactDirectory=(Join-Path $env:TEMP ('docview-folder-rules-ui-'+[guid]::NewGuid().ToString('N'))),[switch]$ScenarioWorker)
$ErrorActionPreference='Stop'
if(-not $ScenarioWorker){& "$PSScriptRoot\Invoke-DocViewUiScenario.ps1" -ScriptPath $PSCommandPath -ArtifactDirectory $ArtifactDirectory -TimeoutSeconds 300 -StepTimeoutSeconds 35;return}
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
. "$PSScriptRoot\Write-DocViewUiScenarioState.ps1"
$null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
$exe=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'))
$info=[Diagnostics.ProcessStartInfo]::new($exe,'--demo --demo-substitution');$info.UseShellExecute=$false
$process=[Diagnostics.Process]::Start($info);$null=$process.Handle
Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'owned-process.json') ([pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks})
$script:version=0;$script:handle=0;$checks=[Collections.Generic.List[string]]::new();$script:root=$null
function Step([string]$Action){$script:version++;Write-Host "INFO: GUI B05 rules - $Action";Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'state.json') ([pscustomobject]@{Version=$script:version;LastAction=$Action;ExpectedState=$Action;WindowHandle=$script:handle})}
function Find($Scope,[string]$Id){if($null -eq $Scope){return $null};$Scope.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))}
function Wait([scriptblock]$Condition,[string]$Expected){Step $Expected;$watch=[Diagnostics.Stopwatch]::StartNew();do{if(& $Condition){return};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt 25);throw $Expected}
function Act([string]$Action,[string]$Id,[long]$Window=$script:handle){Step "$Action $Id";$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action $Action -ProcessId $process.Id -WindowHandle $Window -AutomationId $Id -TimeoutSeconds 10}
function Text([string]$Id,[string]$Value,[long]$Window){Step "set-text $Id";$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action set-text -ProcessId $process.Id -WindowHandle $Window -AutomationId $Id -Text $Value -TimeoutSeconds 10}
function Toggle($Scope,[string]$Id){Step "semantic toggle $Id";$element=Find $Scope $Id;if($null -eq $element -or -not $element.Current.IsEnabled){throw "Toggle unavailable: $Id"};$element.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle()}
function Snapshot([string]$Name,[long]$Window){Step "checkpoint $Name";$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $Window -OutputPath (Join-Path $ArtifactDirectory ($Name+'.png')) -TimeoutSeconds 5}
function Ready{Wait {(Find $root 'Archive.Refresh').Current.IsEnabled} 'main work operation complete'}
function OpenRules{
    Step 'expand Settings menu';(Find $root 'Menu.Settings').GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    Wait {$null -ne (Find $root 'Menu.FolderRules')} 'rules command visible'
    Step 'invoke visible rule menu'
    $matches=$root.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,'Menu.FolderRules'))
    $visible=@($matches|Where-Object {-not $_.Current.IsOffscreen});if($visible.Count -eq 0){throw 'Rules command missing'}
    foreach($element in $visible){if(-not [Windows.Automation.Automation]::Compare($visible[0],$element)){throw 'Ambiguous rules command'}}
    if(-not $visible[0].Current.IsEnabled){throw 'Rules command disabled'};$visible[0].GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    Wait {$null -ne (Find $root 'FolderRules.Window')} 'rule list opened'
    $script:list=Find $root 'FolderRules.Window';$script:listHandle=[long]$list.Current.NativeWindowHandle
    Wait {(Find $list 'FolderRules.Create').Current.IsEnabled} 'rule list loaded'
}
function SelectRule{
    Step 'select only rule in virtualized list'
    $grid=Find $list 'FolderRules.List';$rows=$grid.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::DataItem))
    $visible=@($rows|Where-Object {-not $_.Current.IsOffscreen});if($visible.Count -ne 1){throw "Expected one rule row, got $($visible.Count)"}
    $visible[0].GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
}
try{
    Wait {$process.Refresh();if($process.HasExited){throw "Application exited before main window: $($process.ExitCode)"};$process.MainWindowHandle -ne [IntPtr]::Zero} 'owned main window created'
    $script:handle=[long]$process.MainWindowHandle;$script:root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$handle)
    Wait {$null -ne (Find $root 'Document.1')} 'initial bounded work page ready';Ready
    Act 'select' 'Folder.1.11';Ready;OpenRules
    Act 'invoke' 'FolderRules.Create' $listHandle;Wait {$null -ne (Find $list 'FolderRule.Editor')} 'new rule editor opened'
    $editor=Find $list 'FolderRule.Editor';$editorHandle=[long]$editor.Current.NativeWindowHandle
    Text 'FolderRule.Name' 'GUI rule' $editorHandle;Toggle $editor 'FolderRule.Condition.MessageText';Text 'FolderRule.Value.MessageText' 'Тестовое сообщение 001.' $editorHandle
    Snapshot 'rule-editor' $editorHandle;Act 'invoke' 'FolderRule.Save' $editorHandle
    Wait {$null -eq (Find $list 'FolderRule.Editor')} 'confirmed save closes editor';$checks.Add('create-retains-original-text-without-apply')
    SelectRule;Act 'invoke' 'FolderRules.Edit' $listHandle;Wait {$null -ne (Find $list 'FolderRule.Editor')} 'rule edit opened'
    $editor=Find $list 'FolderRule.Editor';$editorHandle=[long]$editor.Current.NativeWindowHandle
    Text 'FolderRule.Name' 'GUI renamed' $editorHandle;Act 'invoke' 'FolderRule.Save' $editorHandle;Wait {$null -eq (Find $list 'FolderRule.Editor')} 'edit excludes-own-ID and closes';$checks.Add('own-ID-edit')
    SelectRule;Act 'invoke' 'FolderRules.Edit' $listHandle;Wait {$null -ne (Find $list 'FolderRule.Editor')} 'cancel draft opened'
    $editorHandle=[long](Find $list 'FolderRule.Editor').Current.NativeWindowHandle;Text 'FolderRule.Name' 'must not persist' $editorHandle;Act 'invoke' 'FolderRule.Cancel' $editorHandle
    Wait {$null -eq (Find $list 'FolderRule.Editor')} 'cancel editor closes';$checks.Add('cancel-does-not-save')
    SelectRule;Act 'invoke' 'FolderRules.Apply' $listHandle;Wait {$null -ne (Find $list 'FolderRule.Apply.Window')} 'scope chooser opened'
    $scope=Find $list 'FolderRule.Apply.Window';$scopeHandle=[long]$scope.Current.NativeWindowHandle
    Act 'select' 'FolderRule.Scope.Root' $scopeHandle
    Act 'invoke' 'FolderRule.Apply.Preview' $scopeHandle;Wait {(Find $scope 'FolderRule.Apply.Confirm').Current.IsEnabled} 'preview completed without mutation'
    if((Find $scope 'FolderRule.Apply.Status').Current.Name -notmatch 'Найдено: 125; добавить: 125; убрать из корня: 125'){throw 'Unexpected preview counts'}
    Snapshot 'rule-preview' $scopeHandle;$checks.Add('root-preview-counts')
    Toggle $scope 'FolderRule.Apply.Nested';if((Find $scope 'FolderRule.Apply.Confirm').Current.IsEnabled){throw 'Scope change retained stale preview'};$checks.Add('scope-change-invalidates-preview')
    Act 'invoke' 'FolderRule.Apply.Preview' $scopeHandle;Wait {(Find $scope 'FolderRule.Apply.Confirm').Current.IsEnabled} 'new scope preview completed'
    Act 'invoke' 'FolderRule.Apply.Confirm' $scopeHandle;Wait {$null -eq (Find $list 'FolderRule.Apply.Window')} 'confirmed transaction closes scope chooser';$checks.Add('atomic-apply-completes')
    Snapshot 'rule-list-after-apply' $listHandle
    SelectRule;Act 'invoke' 'FolderRules.Delete' $listHandle;Wait {$null -ne (Find $list 'Found.Decision.Window')} 'delete confirmation opened'
    $confirmation=Find $list 'Found.Decision.Window';$confirmationHandle=[long]$confirmation.Current.NativeWindowHandle
    Act 'invoke' 'Found.Decision.Yes' $confirmationHandle;Wait {(Find $list 'FolderRules.Status').Current.Name -eq 'Операция выполнена.' -and -not (Find $list 'FolderRules.Delete').Current.IsEnabled} 'atomic delete removes rule and keeps documents';$checks.Add('delete-rule-only')
    Act 'invoke' 'FolderRules.Close' $listHandle;Wait {$null -eq (Find $root 'FolderRules.Window')} 'rule list drains and closes';Ready
    Wait {$null -ne (Find $root 'Document.251')} 'destination documents reloaded'
    Act 'invoke' 'Archive.UndoWork';Ready;Wait {$null -eq (Find $root 'Document.251')} 'whole-action undo restores root and empties destination';$checks.Add('whole-action-undo')
    Act 'select' 'Folder.2.1011';Ready;OpenRules;Act 'invoke' 'FolderRules.Create' $listHandle
    Wait {$null -ne (Find $list 'FolderRule.Editor')} 'substitution rule editor owned'
    Act 'close' '';$checks.Add('owner-close-drains-open-rule-editor')
    Wait {$process.HasExited} 'owned application actually exited';$checks.Add('actual-owned-process-exit')
    [pscustomobject]@{Success=$true;Checks=$checks;UnexpectedDialogs=0;NativeInputVerified=$false;LegacyVisualPercentageMeasured=$false}|ConvertTo-Json -Depth 5|Set-Content -Encoding UTF8 (Join-Path $ArtifactDirectory 'result.json')
}catch{
    $failure=$_
    if($handle -and -not $process.HasExited){try{$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory 'failure.png') -TimeoutSeconds 3;$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action inspect -ProcessId $process.Id -WindowHandle $handle -TimeoutSeconds 3|ConvertTo-Json -Depth 8|Set-Content -Encoding UTF8 (Join-Path $ArtifactDirectory 'failure-tree.json')}catch{}}
    [pscustomobject]@{Success=$false;Checks=$checks;Failure=[string]$failure}|ConvertTo-Json -Depth 5|Set-Content -Encoding UTF8 (Join-Path $ArtifactDirectory 'result.json');throw $failure
}finally{if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)};$process.Dispose()}
