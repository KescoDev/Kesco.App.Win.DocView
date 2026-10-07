<#
.SYNOPSIS
Checks minimum-size rendering, real native Tab/Enter/Escape and owned closure in the assigned ready views.
.DESCRIPTION
Uses only its owned demo application and the existing independent finite scenario supervisor/driver.
Does not change desktop DPI, production settings or shared SQL fixtures. Screenshots require human visual inspection;
rectangle assertions and PNG existence alone never establish visual parity. Unsupported monitor DPI is reported blocked.
Artifact names beginning rule-editor- select only the rule editor/list/application group for focused correction checks.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ArtifactDirectory,[switch]$ScenarioWorker)
$ErrorActionPreference='Stop'
$tools=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$RuleOnly=(Split-Path -Leaf $ArtifactDirectory).StartsWith('rule-editor-', [StringComparison]::Ordinal)
if(-not $ScenarioWorker){& "$tools\Invoke-DocViewUiScenario.ps1" -ScriptPath $PSCommandPath -ArtifactDirectory $ArtifactDirectory -TimeoutSeconds 300 -StepTimeoutSeconds 35;return}
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class AssignedLayoutDpi {
    [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr window);
}
'@
. "$tools\Write-DocViewUiScenarioState.ps1"
. "$tools\validation\combined\Resolve-ScenarioCommand.ps1"
$repository=[IO.Path]::GetFullPath((Join-Path $tools '..'))
$exe=Join-Path $repository 'src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'
$start=[Diagnostics.ProcessStartInfo]::new($exe,'--demo');$start.UseShellExecute=$false
$process=[Diagnostics.Process]::Start($start);$null=$process.Handle
$null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'owned-process.json') ([pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks})
$script:version=0;$script:handle=0;$script:root=$null
$checks=[Collections.Generic.List[string]]::new();$dpi=[Collections.Generic.List[object]]::new()
function Step([string]$Action){$script:version++;Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'state.json') ([pscustomobject]@{Version=$script:version;LastAction=$Action;ExpectedState=$Action;WindowHandle=$script:handle})}
function Find($Scope,[string]$Id){if($null -ne $Scope){$Scope.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))}}
function Wait([scriptblock]$Condition,[string]$Expected){Step $Expected;$watch=[Diagnostics.Stopwatch]::StartNew();do{if(& $Condition){return};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt 20);throw $Expected}
function Act([string]$Action,[string]$Id,[string]$Text='',[long]$Window=$script:handle){Step "$Action $Id";if($Action -eq 'invoke' -and $Window -eq $mainHandle -and (Invoke-DocViewScenarioCommand $root $Id $process.Id)){return};$null=& "$tools\Invoke-DocViewUi.ps1" -Action $Action -ProcessId $process.Id -WindowHandle $Window -AutomationId $Id -Text $Text -TimeoutSeconds 10}
function Key([string]$Chord,[string]$Id=''){Step "owned native $Chord $Id";$parameters=@{Action='key';ProcessId=$process.Id;WindowHandle=$handle;Key=$Chord;TimeoutSeconds=10};if($Id){$parameters.AutomationId=$Id};$null=& "$tools\Invoke-DocViewUi.ps1" @parameters}
function Dialog([string]$Id,$Scope=$root){Wait {$script:dialog=Find $Scope $Id;$null -ne $dialog -and -not $dialog.Current.IsOffscreen} "visible $Id";$script:handle=[long]$dialog.Current.NativeWindowHandle}
function MainReady{$script:handle=$mainHandle;Wait {(Find $root 'Archive.Refresh').Current.IsEnabled} 'owner commands available'}
function Snapshot([string]$Name){Step "render $Name";$null=& "$tools\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory ($Name+'.png')) -TimeoutSeconds 5
    $dpi.Add([pscustomobject]@{Checkpoint=$Name;Dpi=[AssignedLayoutDpi]::GetDpiForWindow([IntPtr]$handle);Language='ru';Data='synthetic --demo';ScaleChanged=$false})
}
function Resize([double]$Width,[double]$Height){Step "resize owned view $Width x $Height";[Windows.Automation.TransformPattern]$pattern=$dialog.GetCurrentPattern([Windows.Automation.TransformPattern]::Pattern);$pattern.Resize($Width,$Height)
    Wait {[math]::Abs($dialog.Current.BoundingRectangle.Width-$Width) -lt 3 -and [math]::Abs($dialog.Current.BoundingRectangle.Height-$Height) -lt 3} 'minimum rectangle applied'
}
function VisibleInside([string[]]$Ids){$box=$dialog.Current.BoundingRectangle;foreach($id in $Ids){$control=Find $dialog $id;if($null -eq $control -or $control.Current.IsOffscreen){throw "offscreen $id"};$r=$control.Current.BoundingRectangle;if($r.IsEmpty -or $r.Left -lt $box.Left -or $r.Right -gt $box.Right -or $r.Bottom -gt $box.Bottom){throw "clipped $id"}}}
try{
    Wait {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'owned main exists'
    $script:mainHandle=[long]$process.MainWindowHandle;$script:root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$mainHandle);MainReady
    if(-not $RuleOnly){
    Act 'invoke' 'Archive.CreateFolder';Dialog 'FolderCreate.Window'
    Key 'TAB' 'FolderCreate.Name';Wait {[Windows.Automation.AutomationElement]::FocusedElement.Current.AutomationId -eq 'FolderCreate.Save'} 'native Tab reaches create'
    Act 'set-text' 'FolderCreate.Name' ' ';Key 'ENTER' 'FolderCreate.Name'
    Wait {(Find $dialog 'FolderCreate.Status').Current.Name -eq 'Введите название папки.'} 'native Enter validates blank name'
    Snapshot 'folder-name-empty-error'
    Act 'set-text' 'FolderCreate.Name' ('я'*51);Key 'ENTER' 'FolderCreate.Name'
    Wait {(Find $dialog 'FolderCreate.Status').Current.Name -like '*50*'} 'native Enter retains oversized-name validation'
    VisibleInside @('FolderCreate.Name','FolderCreate.Status','FolderCreate.Save','FolderCreate.Cancel');Snapshot 'folder-name-long-error'
    Key 'ESC';Wait {$null -eq (Find $root 'FolderCreate.Window')} 'native Escape cancels detached create';MainReady
    $checks.Add('native-tab-enter-escape-create-validation-no-write')
    Act 'invoke' 'Archive.SearchFound';Dialog 'Found.Window';Wait {(Find $dialog 'Found.Search').Current.IsEnabled} 'source search ready'
    Resize 528 456;VisibleInside @('Found.Options','Found.Summary','Found.Search','Found.Close','Found.SaveAs');Snapshot 'source-search-minimum'
    $checks.Add('source-search-minimum-panels-footer')
    Act 'invoke' 'Found.SaveAs';Dialog 'Found.SaveAs.Window'
    Wait {(Find $dialog 'Found.SaveAs.Name').Current.IsEnabled} 'saved-query names loaded'
    VisibleInside @('Found.SaveAs.Names','Found.SaveAs.Name','Found.SaveAs.Save','Found.SaveAs.Cancel');Snapshot 'save-as-default-disabled'
    Act 'set-text' 'Found.SaveAs.Name' 'Длинное русское название сохраняемого запроса для проверки поля'
    Wait {(Find $dialog 'Found.SaveAs.Save').Current.IsEnabled} 'detached saved-query name enables save'
    Snapshot 'save-as-long-name';Key 'ESC';Dialog 'Found.Window'
    $checks.Add('save-as-real-list-disabled-long-name-cancel-no-write')
    Act 'select' 'Found.Category.2';Wait {$null -ne (Find $dialog 'Found.Option.ПечатнаяФорма')} 'printed criterion available'
    (Find $dialog 'Found.Option.ПечатнаяФорма').GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle()
    Dialog 'Found.PrintPicker.Window';Wait {$null -ne (Find $dialog 'Found.PrintPicker.Form.1')} 'real print list loaded'
    Resize 256 279;VisibleInside @('Found.PrintPicker.Filter','Found.PrintPicker.InTypes','Found.PrintPicker.InForms','Found.PrintPicker.OK','Found.PrintPicker.Cancel')
    $types=(Find $dialog 'Found.PrintPicker.InTypes').Current.BoundingRectangle;$forms=(Find $dialog 'Found.PrintPicker.InForms').Current.BoundingRectangle
    if($types.Bottom -gt $forms.Top+1){throw 'minimum print scope captions must wrap into distinct rows'}
    Snapshot 'printed-picker-minimum';Key 'ESC';Dialog 'Found.PrintForms.Window';Act 'invoke' 'Found.PrintForms.Cancel';Dialog 'Found.Window'
    Act 'select' 'Found.Category.6';Wait {$null -ne (Find $dialog 'Found.Option.СвязанСДокументом')} 'linked criterion available'
    (Find $dialog 'Found.Option.СвязанСДокументом').GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle()
    Dialog 'Found.Linked.Window';$linked=$dialog;Act 'invoke' 'Found.Linked.Choose';Dialog 'Found.Window' $linked
    Wait {(Find $dialog 'Found.Search').Current.IsEnabled} 'read-only search ready';Resize 528 456
    VisibleInside @('Found.Options','Found.Summary','Found.Search','Found.Close');Snapshot 'source-search-readonly-minimum'
    foreach($modeId in @('Found.InFound','Found.AddFound')){$mode=Find $dialog $modeId;if($mode -and -not $mode.Current.IsOffscreen){throw 'read-only search exposed membership modes'}}
    Key 'ESC';Dialog 'Found.Linked.Window';Wait {(Find $dialog 'Found.Linked.Choose').Current.IsEnabled} 'nested owned chooser drained'
    Act 'invoke' 'Found.Linked.Cancel';Dialog 'Found.Window';Key 'ESC';MainReady
    $checks.Add('printed-picker-minimum-wrap-both-scopes-cancel')
    }
    Act 'select' 'Folder.1.11';MainReady
    Step 'open settings rules';(Find $root 'Menu.Settings').GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    Wait {$null -ne (Find $root 'Menu.FolderRules')} 'rules menu item present'
    (Find $root 'Menu.FolderRules').GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    Dialog 'FolderRules.Window';Wait {(Find $dialog 'FolderRules.Create').Current.IsEnabled} 'rules loaded'
    Snapshot 'rule-list-empty';Act 'invoke' 'FolderRules.Create';Dialog 'FolderRule.Editor'
    Resize 630 460;Act 'set-text' 'FolderRule.Name' 'Длинное русское название правила для проверки расположения поля'
    Key 'TAB' 'FolderRule.Name';Wait {[Windows.Automation.AutomationElement]::FocusedElement.Current.AutomationId -eq 'FolderRule.Mode.Received'} 'original rule-name-to-direction native tab traversal preserved'
    VisibleInside @('FolderRule.Name','FolderRule.Save','FolderRule.Cancel');Snapshot 'rule-editor-minimum-long-name'
    if((Find $dialog 'FolderRule.Name').Current.BoundingRectangle.Top -lt (Find $dialog 'FolderRule.Condition.MessageText').Current.BoundingRectangle.Bottom){throw 'rule name must remain below conditions'}
    $scrollbars=$dialog.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::ScrollBar))
    $vertical=@($scrollbars|Where-Object {-not $_.Current.IsOffscreen -and $_.Current.BoundingRectangle.Height -gt $_.Current.BoundingRectangle.Width})
    if($vertical.Count -ne 1){throw 'expected one bounded condition scrollbar at minimum size'}
    if((Find $dialog 'FolderRule.Choose.SenderId').Current.BoundingRectangle.Right -gt $vertical[0].Current.BoundingRectangle.Left+1){throw 'condition chooser overlaps minimum-size scrollbar'}
    (Find $dialog 'FolderRule.Condition.MessageText').GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle()
    Act 'set-text' 'FolderRule.Value.MessageText' 'Синтетический визуальный сценарий'
    Act 'invoke' 'FolderRule.Save';Dialog 'FolderRules.Window';Wait {(Find $dialog 'FolderRules.List').FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::DataItem)).Count -gt 0} 'actual new rule row exists'
    $rows=(Find $dialog 'FolderRules.List').FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::DataItem))
    $rows[0].GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select();Act 'invoke' 'FolderRules.Apply';Dialog 'FolderRule.Apply.Window'
    Resize 320 390;VisibleInside @('FolderRule.Apply.Sources','FolderRule.Apply.Nested','FolderRule.Apply.Preview','FolderRule.Apply.Cancel');Snapshot 'rule-apply-minimum-disabled'
    Act 'select' 'FolderRule.Scope.Root';Act 'invoke' 'FolderRule.Apply.Preview';Wait {(Find $dialog 'FolderRule.Apply.Confirm').Current.IsEnabled} 'real preview enables apply'
    VisibleInside @('FolderRule.Apply.Status','FolderRule.Apply.Preview','FolderRule.Apply.Confirm','FolderRule.Apply.Cancel');Snapshot 'rule-apply-minimum-preview'
    Act 'close' '';Dialog 'FolderRules.Window';Act 'invoke' 'FolderRules.Close';MainReady
    $checks.Add('rule-list-empty-name-below-conditions-minimum-preview-buttons')
    if(-not $RuleOnly){
    Step 'open owned grant menu';(Find $root 'Menu.Settings').GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    Wait {$null -ne (Find $root 'Menu.SharedAccess') -and (Find $root 'Menu.SharedAccess').Current.IsEnabled} 'owner-grant command ready'
    (Find $root 'Menu.SharedAccess').GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke();Dialog 'SharedAccess.Window'
    Wait {(Find $dialog 'SharedAccess.Refresh').Current.IsEnabled} 'owner-grant page loaded'
    Resize 330 330;VisibleInside @('SharedAccess.List','SharedAccess.FullAccess','SharedAccess.Add','SharedAccess.Remove','SharedAccess.Refresh','SharedAccess.Close');Snapshot 'shared-access-minimum-empty'
    Act 'invoke' 'SharedAccess.Close';MainReady;$checks.Add('shared-access-minimum-list-checkbox-all-commands')
    }
    Act 'close' '';Step 'actual owned exit';if(-not $process.WaitForExit(10000) -or $process.ExitCode -ne 0){throw 'owned application failed to exit'}
    $observed=@($dpi|Select-Object -ExpandProperty Dpi -Unique)
    $dpiMatrix=foreach($requested in @(96,120,144,192)){[pscustomobject]@{Dpi=$requested;Percent=[int]($requested/96*100);Status=if($requested -in $observed){'OBSERVED_NATIVE'}else{'BLOCKED_NO_MATCHING_MONITOR_OR_AUTHORIZED_PER_WINDOW_DPI_SETUP'}}}
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'dpi.json') ([pscustomobject]@{Checkpoints=$dpi;Matrix=$dpiMatrix})
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$true;Checks=$checks;NativeKeyboard=$true;VisualInspection='pending';MatchedLegacy=$false})
}catch{
    $failure=$_;if($handle -and -not $process.HasExited){try{Snapshot 'failure'}catch{}}
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$false;Checks=$checks;Failure=[string]$failure});throw $failure
}finally{
    if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)};$process.Dispose()
}
