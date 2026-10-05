<#
.SYNOPSIS
B05 shared folders: lazy inherited tree, ReadOnly restrictions, scoped memberships/history, immediate owner grants and owned closure.
#>
[CmdletBinding()]
param([string]$ArtifactDirectory=(Join-Path $env:TEMP ('docview-shared-folders-ui-'+[guid]::NewGuid().ToString('N'))),[switch]$ScenarioWorker)
$ErrorActionPreference='Stop'
if(-not $ScenarioWorker){& "$PSScriptRoot\Invoke-DocViewUiScenario.ps1" -ScriptPath $PSCommandPath -ArtifactDirectory $ArtifactDirectory -TimeoutSeconds 300 -StepTimeoutSeconds 35;return}
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
. "$PSScriptRoot\Write-DocViewUiScenarioState.ps1"
$null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
$exe=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'))
$profile=Join-Path $ArtifactDirectory 'display-profile.json'
$info=[Diagnostics.ProcessStartInfo]::new($exe,('--demo --demo-substitution --demo-display-profile "'+$profile+'"'));$info.UseShellExecute=$false
$process=[Diagnostics.Process]::Start($info);$null=$process.Handle
Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'owned-process.json') ([pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks})
$script:version=0;$script:handle=0;$checks=[Collections.Generic.List[string]]::new();$script:root=$null
function Step([string]$Action){$script:version++;Write-Host "INFO: GUI B05 shared - $Action";Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'state.json') ([pscustomobject]@{Version=$script:version;LastAction=$Action;ExpectedState=$Action;WindowHandle=$script:handle})}
function Find($Scope,[string]$Id){if($null -eq $Scope){return $null};$Scope.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))}
function Wait([scriptblock]$Condition,[string]$Expected){Step $Expected;$watch=[Diagnostics.Stopwatch]::StartNew();do{if(& $Condition){return};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt 25);throw $Expected}
function Act([string]$Action,[string]$Id,[long]$Window=$script:handle){Step "$Action $Id";$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action $Action -ProcessId $process.Id -WindowHandle $Window -AutomationId $Id -TimeoutSeconds 10}
function Text([string]$Id,[string]$Value,[long]$Window){Step "set-text $Id";$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action set-text -ProcessId $process.Id -WindowHandle $Window -AutomationId $Id -Text $Value -TimeoutSeconds 10}
function Pattern([string]$Id,[string]$Action,$Scope=$script:root){
    # WPF popup menus require an active owning window; focus is bounded and scoped to this launch.
    if($Action -eq 'expand' -and $Id.StartsWith('Menu.')){Act 'focus' $Id}
    Step "semantic $Action $Id";$element=Find $Scope $Id;if($null -eq $element){throw "Control missing $Id"};switch($Action){'expand'{$element.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()};'collapse'{$element.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse()};'toggle'{$element.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle()}}
}
function Snapshot([string]$Name,[long]$Window=$script:handle){Step "checkpoint $Name";$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $Window -OutputPath (Join-Path $ArtifactDirectory ($Name+'.png')) -TimeoutSeconds 5}
function Ready{Wait {(Find $root 'Archive.Refresh').Current.IsEnabled} 'main operation complete'}
function Menu([string]$Group,[string]$Id){Pattern $Group 'expand';Wait {$null -ne (Find $root $Id)} "$Id visible";Step "invoke menu $Id";$matches=$root.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id));$visible=@($matches|Where-Object {-not $_.Current.IsOffscreen});if($visible.Count -eq 0){throw "Menu item missing $Id"};foreach($element in $visible){if(-not [Windows.Automation.Automation]::Compare($visible[0],$element)){throw "Ambiguous menu $Id"}};if(-not $visible[0].Current.IsEnabled){throw "Menu disabled $Id"};$visible[0].GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()}
try{
    Wait {$process.Refresh();if($process.HasExited){throw 'Owned application exited before main window'};$process.MainWindowHandle -ne [IntPtr]::Zero} 'owned main window created'
    $script:handle=[long]$process.MainWindowHandle;$script:root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$handle)
    Wait {$null -ne (Find $root 'Document.1')} 'initial work page ready';Ready
    if($null -eq (Find $root 'SharedFolder.Root')){throw 'Shared root missing'};$checks.Add('separate-shared-root-without-owner-work-branch')
    Act 'select' 'SharedFolder.Root';Pattern 'SharedFolder.Root' 'expand';Wait {$null -ne (Find $root 'SharedFolder.3.301')} 'lazy inherited shared tree loaded'
    Act 'select' 'SharedFolder.3.301';Ready;Wait {$null -ne (Find $root 'SharedDocument.10001')} 'ReadOnly shared page loaded'
    Pattern 'Menu.Document' 'expand';Wait {$null -ne (Find $root 'SharedFolder.Add')} 'shared command availability visible'
    foreach($id in @('SharedFolder.Add','SharedFolder.Remove','Archive.EndWork','Archive.EditWork')){if((Find $root $id).Current.IsEnabled){throw "ReadOnly command enabled: $id"}}
    Pattern 'Menu.Document' 'collapse';$checks.Add('ReadOnly-denies-shared-write-and-owner-end-work')
    Act 'invoke' 'Archive.NextPage';Ready;Wait {(Find $root 'Archive.Status').Current.Name -match '101.*125'} 'bounded second shared page';$checks.Add('lazy-paged-shared-list')
    Menu 'Menu.Settings' 'Menu.SharedProperties';Wait {$null -ne (Find $root 'SharedProperties.Window')} 'recipient properties opened'
    $view=Find $root 'SharedProperties.Window';$viewHandle=[long]$view.Current.NativeWindowHandle;Wait {(Find $view 'SharedProperties.Details').Current.Name -match 'только чтение'} 'rechecked ReadOnly properties'
    Snapshot 'shared-readonly-properties' $viewHandle;Act 'invoke' 'SharedMembership.Close' $viewHandle;Wait {$null -eq (Find $root 'SharedProperties.Window')} 'properties drained and closed';Ready;$checks.Add('recipient-owner-and-effective-rights-properties')
    Pattern 'SharedFolder.3.301' 'expand';Wait {$null -ne (Find $root 'SharedFolder.3.302')} 'full child visible';Act 'select' 'SharedFolder.3.302';Ready
    Menu 'Menu.Document' 'SharedFolder.Add';Wait {$null -ne (Find $root 'SharedMembership.Window')} 'scoped shared add opened'
    $view=Find $root 'SharedMembership.Window';$viewHandle=[long]$view.Current.NativeWindowHandle;Text 'SharedMembership.Ids' '1004' $viewHandle
    Wait {(Find $view 'SharedMembership.Apply').Current.IsEnabled} 'current FullAccess add enabled';Act 'invoke' 'SharedMembership.Apply' $viewHandle
    Wait {(Find $view 'SharedMembership.Status').Current.Name -match 'Добавлено: 1'} 'shared add confirmed';Snapshot 'shared-membership' $viewHandle
    Act 'invoke' 'SharedMembership.Close' $viewHandle;Wait {$null -eq (Find $root 'SharedMembership.Window')} 'membership queue drained';Ready;Wait {$null -ne (Find $root 'SharedDocument.20001')} 'shared add visible';$checks.Add('FullAccess-add-only-captured-folder')
    Act 'invoke' 'Archive.UndoWork';Ready;Wait {$null -eq (Find $root 'SharedDocument.20001')} 'shared whole-action undo refreshed grid';Act 'invoke' 'Archive.RedoWork';Ready;Wait {$null -ne (Find $root 'SharedDocument.20002')} 'shared redo reauthorizes and reloads';$checks.Add('shared-origin-undo-redo')
    Act 'select' 'SharedDocument.20002';Ready;Menu 'Menu.Document' 'SharedFolder.Remove';Wait {$null -ne (Find $root 'SharedMembership.Window')} 'scoped removal opened'
    $view=Find $root 'SharedMembership.Window';$viewHandle=[long]$view.Current.NativeWindowHandle;Wait {(Find $view 'SharedMembership.Apply').Current.IsEnabled} 'removal enabled';Act 'invoke' 'SharedMembership.Apply' $viewHandle
    Wait {$null -ne (Find $view 'SharedMembership.ConfirmRemove')} 'remove confirmation opened';$confirmation=[long](Find $view 'SharedMembership.ConfirmRemove').Current.NativeWindowHandle;Act 'invoke' 'Found.Decision.No' $confirmation
    Wait {$null -eq (Find $view 'SharedMembership.ConfirmRemove')} 'removal cancelled';Act 'invoke' 'SharedMembership.Apply' $viewHandle;Wait {$null -ne (Find $view 'SharedMembership.ConfirmRemove')} 'second removal confirmation';$confirmation=[long](Find $view 'SharedMembership.ConfirmRemove').Current.NativeWindowHandle;Act 'invoke' 'Found.Decision.Yes' $confirmation
    Wait {(Find $view 'SharedMembership.Status').Current.Name -match 'удалено из папки: 1'} 'shared removal committed';Act 'invoke' 'SharedMembership.Close' $viewHandle;Wait {$null -eq (Find $root 'SharedMembership.Window')} 'removal view closed';Ready;Wait {$null -eq (Find $root 'SharedDocument.20002')} 'removed membership absent';$checks.Add('cancel-and-confirm-shared-removal')
    Act 'select' 'Folder.1.11';Ready;Menu 'Menu.Settings' 'Menu.SharedAccess';Wait {$null -ne (Find $root 'SharedAccess.Window')} 'owner grant view opened'
    $view=Find $root 'SharedAccess.Window';$viewHandle=[long]$view.Current.NativeWindowHandle;Wait {(Find $view 'SharedAccess.Add').Current.IsEnabled} 'owner grant list loaded';Act 'invoke' 'SharedAccess.Add' $viewHandle
    Wait {$null -ne (Find $view 'Lookup.Window')} 'local employee picker opened';$picker=Find $view 'Lookup.Window';$pickerHandle=[long]$picker.Current.NativeWindowHandle;Wait {$null -ne (Find $picker 'Lookup.Item.2')} 'employee lookup ready';Act 'select' 'Lookup.Item.2' $pickerHandle;Act 'invoke' 'Lookup.Choose' $pickerHandle;Act 'invoke' 'Lookup.Apply' $pickerHandle
    Wait {$null -eq (Find $view 'Lookup.Window')} 'picker returns actual selected ID';Wait {$null -ne (Find $view 'SharedAccess.Recipient.2')} 'default ReadOnly grant saved';Act 'select' 'SharedAccess.Recipient.2' $viewHandle;Pattern 'SharedAccess.FullAccess' 'toggle' $view
    Wait {(Find $view 'SharedAccess.Refresh').Current.IsEnabled -and $null -ne (Find $view 'SharedAccess.Recipient.2').FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty,'Полный доступ'))} 'full grant committed in recipient row'
    Act 'invoke' 'SharedAccess.Refresh' $viewHandle
    Wait {(Find $view 'SharedAccess.Refresh').Current.IsEnabled -and $null -ne (Find $view 'SharedAccess.Recipient.2').FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty,'Полный доступ'))} 'full grant persists after server reload';Snapshot 'owner-shared-access' $viewHandle;$checks.Add('owner-immediate-grants-and-full-access-toggle')
    Act 'invoke' 'SharedAccess.Remove' $viewHandle;Wait {$null -ne (Find $view 'SharedAccess.ConfirmRemove')} 'grant deletion confirmed explicitly';$confirmation=[long](Find $view 'SharedAccess.ConfirmRemove').Current.NativeWindowHandle;Act 'invoke' 'Found.Decision.Yes' $confirmation;Wait {$null -eq (Find $view 'SharedAccess.Recipient.2')} 'direct grant deleted without archive deletion';$checks.Add('owner-delete-grant-only')
    Act 'invoke' 'SharedAccess.Add' $viewHandle;Wait {$null -ne (Find $view 'Lookup.Window')} 'owned picker left open for shutdown';Act 'close' '';Wait {$process.HasExited} 'actual owned main/child process exit';$checks.Add('owner-close-drains-grant-window-and-lookup');$checks.Add('actual-owned-process-exit')
    [pscustomobject]@{Success=$true;Checks=$checks;UnexpectedDialogs=0;NativeInputVerified=$false;LegacyVisualPercentageMeasured=$false}|ConvertTo-Json -Depth 5|Set-Content -Encoding UTF8 (Join-Path $ArtifactDirectory 'result.json')
}catch{
    $failure=$_;if($handle -and -not $process.HasExited){try{$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory 'failure.png') -TimeoutSeconds 3;$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action inspect -ProcessId $process.Id -WindowHandle $handle -TimeoutSeconds 3|ConvertTo-Json -Depth 8|Set-Content -Encoding UTF8 (Join-Path $ArtifactDirectory 'failure-tree.json')}catch{}}
    [pscustomobject]@{Success=$false;Checks=$checks;Failure=[string]$failure}|ConvertTo-Json -Depth 5|Set-Content -Encoding UTF8 (Join-Path $ArtifactDirectory 'result.json');throw $failure
}finally{if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)};$process.Dispose()}
