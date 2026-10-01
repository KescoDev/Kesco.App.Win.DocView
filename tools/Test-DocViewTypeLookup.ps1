<#
.SYNOPSIS
Runs the source selected-type list and three-section chooser workflow under a finite independent supervisor.
.DESCRIPTION
Only an owned --demo process is touched. Screenshots and live state remain in TEMP.
Composition assertions are source-based; matched legacy screenshots and native input remain separate acceptance.
#>
[CmdletBinding()]
param([string]$ArtifactDirectory=(Join-Path $env:TEMP ('docview-type-lookup-ui-'+[guid]::NewGuid().ToString('N'))),[switch]$ScenarioWorker)
$ErrorActionPreference='Stop'
if(-not $ScenarioWorker){& "$PSScriptRoot\Invoke-DocViewUiScenario.ps1" -ScriptPath $PSCommandPath -ArtifactDirectory $ArtifactDirectory -TimeoutSeconds 240 -StepTimeoutSeconds 35;return}
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
. "$PSScriptRoot\Write-DocViewUiScenarioState.ps1"
$exe=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'))
$info=[Diagnostics.ProcessStartInfo]::new($exe,'--demo');$info.UseShellExecute=$false
$process=[Diagnostics.Process]::Start($info);$null=$process.Handle
$null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
[pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks}|ConvertTo-Json|Set-Content -Encoding UTF8 (Join-Path $ArtifactDirectory 'owned-process.json')
$checks=[Collections.Generic.List[string]]::new();$steps=[Collections.Generic.List[object]]::new();$script:version=0;$script:handle=0
function State([string]$Expected){$script:version++;Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'state.json') ([pscustomobject]@{Version=$script:version;LastAction=$script:lastAction;ExpectedState=$Expected;WindowHandle=$script:handle})}
function Step([string]$Action){$script:lastAction=$Action;$steps.Add([pscustomobject]@{Utc=[DateTime]::UtcNow.ToString('o');Action=$Action});Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'steps.json') $steps;State $Action;Write-Host "INFO: GUI — $Action"}
function Find($Root,[string]$Id){if($null -eq $Root){return $null};$Root.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))}
function Window([string]$Id){
    # WPF exposes visible owned windows below their owner rather than as desktop siblings.
    $owned=Find $root $Id;if($null -ne $owned){return $owned}
    $condition=[Windows.Automation.AndCondition]::new([Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$process.Id),[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))
    [Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Descendants,$condition)
}
function Wait([scriptblock]$Condition,[string]$Expected){State $Expected;$watch=[Diagnostics.Stopwatch]::StartNew();do{if(& $Condition){return};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt 25);throw $Expected}
function Act([string]$Action,[string]$Id,[long]$Window=$script:handle){Step "$Action $Id";$script:handle=$Window;$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action $Action -ProcessId $process.Id -WindowHandle $Window -AutomationId $Id -TimeoutSeconds 15}
function Dialog([string]$Id){Wait {$script:dialog=Window $Id;$null -ne $dialog -and -not $dialog.Current.IsOffscreen} "Visible dialog missing: $Id";$script:handle=[long]$dialog.Current.NativeWindowHandle}
function ChooseName($Root,[string]$Id,[string]$Name){
    Step "select and close dropdown $Id";$control=Find $Root $Id;$expand=$control.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern);$expand.Expand()
    Wait {$script:choice=$control.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty,$Name));$null -ne $choice} "Dropdown choice missing: $Name"
    $selection=$null;while($null -ne $choice -and -not $choice.TryGetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern,[ref]$selection)){$choice=[Windows.Automation.TreeWalker]::ControlViewWalker.GetParent($choice)}
    if($null -eq $selection){throw "Selectable dropdown choice missing: $Name"};$selection.Select();$expand.Collapse()
    Wait {$selection.Current.IsSelected -and $expand.Current.ExpandCollapseState -eq [Windows.Automation.ExpandCollapseState]::Collapsed} 'Dropdown selection did not complete/close'
}
function Checkpoint([string]$Name){Step "screenshot $Name";$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory ($Name+'.png')) -TimeoutSeconds 5}
function PickerReady{Wait {(Find $dialog 'Lookup.TypePicker.Types').Current.IsEnabled -and $null -ne (Find $dialog 'Lookup.TypePicker.Type.1')} 'Named type page missing'}
function ParentReady{Dialog 'Lookup.Types.Window';Wait {(Find $dialog 'Lookup.Choose').Current.IsEnabled} 'Selected-list child did not close/drain'}
function TypeRows{$dialog.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,'Lookup.Selected.1'))}
function FieldValue{(Find $found 'Found.CriterionField.value').GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value}
try{
    Step 'launch owned simulator';Wait {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'Main window missing'
    $script:mainHandle=[long]$process.MainWindowHandle;$script:handle=$mainHandle;$root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$mainHandle)
    Wait {(Find $root 'Archive.SearchFound').Current.IsEnabled} 'Archive not ready';Act 'invoke' 'Archive.SearchFound'
    Dialog 'Found.Window';$found=$dialog;$foundHandle=$handle
    Act 'select' 'Found.CriteriaTab';Wait {$null -ne (Find $found 'Found.CriterionType')} 'Lazy criterion editor missing'
    ChooseName $found 'Found.CriterionType' 'Связи и типы — Тип документа';Wait {$null -ne (Find $found 'Found.Pick.value')} 'Type criterion lookup command missing'
    Act 'invoke' 'Found.Pick.value';Dialog 'Lookup.TypePicker.Window';PickerReady
    $types=(Find $dialog 'Lookup.TypePicker.Types').Current.BoundingRectangle;$children=(Find $dialog 'Lookup.TypePicker.Children').Current.BoundingRectangle;$similar=(Find $dialog 'Lookup.TypePicker.Similar').Current.BoundingRectangle
    $filter=(Find $dialog 'Lookup.TypePicker.Filter').Current.BoundingRectangle;$flags=(Find $dialog 'Lookup.Descendants').Current.BoundingRectangle
    if($types.Right -ge $children.Left -or $filter.Bottom -gt $types.Top -or $children.Bottom -gt $similar.Top -or $flags.Bottom -gt $children.Top){throw 'Legacy filter / left-types / stacked-right-groups composition violated'}
    if($null -ne (Find $dialog 'Lookup.Available')){throw 'Generic two-list prototype replaced the source type chooser'}
    if((Find $dialog 'Lookup.Similar').Current.Name -ne 'Включая синонимы'){throw 'Source Russian synonym checkbox caption changed'}
    Checkpoint 'source-type-picker';$checks.Add('source-three-section-composition-and-empty-draft-auto-picker')
    Act 'select' 'Lookup.TypePicker.Type.1';Wait {(Find $dialog 'Lookup.TypePicker.Apply').Current.IsEnabled -and $null -ne (Find $dialog 'Lookup.TypePicker.Child.2')} 'Parent related sections did not finish'
    if((Find $dialog 'Lookup.Descendants').GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -ne [Windows.Automation.ToggleState]::On){throw 'Source child-existence default flag missing'}
    Act 'select' 'Lookup.TypePicker.Child.2'
    if(-not (Find $dialog 'Lookup.TypePicker.Type.1').GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected){throw 'Related single-click changed the displayed parent'}
    Act 'invoke' 'Lookup.TypePicker.Apply';ParentReady
    Wait {$null -ne (Find $dialog 'Lookup.Selected.2')} 'Returned child choice missing from selected list';Checkpoint 'source-selected-type-list'
    if((FieldValue) -ne ''){throw 'Detached chooser mutated criterion before selected-list OK'}
    Act 'invoke' 'Lookup.Cancel';Dialog 'Found.Window'
    if((FieldValue) -ne ''){throw 'Selected-list Cancel mutated original criterion'};$checks.Add('related-click-keeps-parent-child-default-and-detached-cancel')
    Act 'invoke' 'Found.Pick.value';Dialog 'Lookup.TypePicker.Window';PickerReady
    Act 'invoke' 'Lookup.TypePicker.Cancel';ParentReady
    if($null -ne (Find $dialog 'Lookup.Selected.1')){throw 'Child Cancel unexpectedly added a type'}
    Act 'invoke' 'Lookup.Choose';Dialog 'Lookup.TypePicker.Window';PickerReady
    Act 'select' 'Lookup.TypePicker.Type.1';Wait {(Find $dialog 'Lookup.TypePicker.Apply').Current.IsEnabled} 'Parent choice not ready';Act 'invoke' 'Lookup.TypePicker.Apply';ParentReady
    Act 'invoke' 'Lookup.Choose';Dialog 'Lookup.TypePicker.Window';PickerReady
    Act 'select' 'Lookup.TypePicker.Type.1';Wait {(Find $dialog 'Lookup.TypePicker.Apply').Current.IsEnabled} 'Second parent choice not ready'
    Step 'explicitly clear descendant flag';(Find $dialog 'Lookup.Descendants').GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle()
    Act 'invoke' 'Lookup.TypePicker.Apply';ParentReady
    Wait {(TypeRows).Count -eq 2} 'Plain and expanded selections were not both retained'
    $rows=TypeRows;$plain=@($rows|Where-Object {$_.Current.Name -eq 'Договор'})
    if($plain.Count -ne 1){throw 'Exact plain type row missing'}
    Step 'select exact plain duplicate';$plain[0].GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select();Act 'invoke' 'Lookup.Remove'
    Wait {(TypeRows).Count -eq 1} 'Exact duplicate removal deleted the broader type too'
    Act 'invoke' 'Lookup.Apply';Dialog 'Found.Window';Wait {(FieldValue) -eq '1C'} 'Selected-list OK did not publish the exact expanded choice'
    $checks.Add('child-cancel-explicit-repeat-flags-and-exact-row-removal')
    Act 'invoke' 'Found.Pick.value';ParentReady;Act 'invoke' 'Lookup.Choose';Dialog 'Lookup.TypePicker.Window';PickerReady
    Act 'select' 'Lookup.TypePicker.Type.4';Wait {(Find $dialog 'Lookup.TypePicker.Apply').Current.IsEnabled -and $null -ne (Find $dialog 'Lookup.TypePicker.Synonym.5')} 'Unnamed-parent synonym relation missing'
    Checkpoint 'source-type-synonyms';Step 'explicitly include similar types';(Find $dialog 'Lookup.Similar').GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle()
    Act 'select' 'Lookup.TypePicker.Synonym.5';Act 'invoke' 'Lookup.TypePicker.Apply';ParentReady
    if((Find $dialog 'Lookup.Selected.5').Current.Name -notlike '*похож*'){throw 'Explicit similar expansion was not visible in the selected row'}
    Wait {$null -ne (Find $dialog 'Lookup.Selected.5')} 'Related synonym choice missing';Act 'invoke' 'Lookup.Cancel';Dialog 'Found.Window'
    if((FieldValue) -ne '1C'){throw 'Cancelled appended synonym replaced the original criterion'};$checks.Add('real-synonym-relation-and-cancel-keeps-original')
    Act 'invoke' 'Found.Pick.value';ParentReady;Act 'invoke' 'Lookup.Choose';Dialog 'Lookup.TypePicker.Window';PickerReady
    Act 'close' '' $mainHandle;State 'Owner, search, hidden list and type chooser must actually exit within 10 seconds'
    if(-not $process.WaitForExit(10000) -or $process.ExitCode -ne 0){throw 'Owner shutdown did not drain all nested owned windows'};$checks.Add('owner-close-drains-hidden-list-and-open-type-chooser')
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Scenario='B09 source document-type chooser sequence';Success=$true;Checks=$checks;UnexpectedDialogs=@();VisualParity='Pending matched legacy baseline';Artifacts=$ArtifactDirectory})
}catch{
    $failure=$_;Write-Host "WARNING: Failed after $script:lastAction; artifacts: $ArtifactDirectory"
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Scenario='B09 source document-type chooser sequence';Success=$false;LastAction=$script:lastAction;Error=$failure.Exception.Message;Checks=$checks;Artifacts=$ArtifactDirectory})
    if($handle -and -not $process.HasExited){try{$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action inspect -ProcessId $process.Id -WindowHandle $handle -TimeoutSeconds 3|ConvertTo-Json -Depth 8|Set-Content -Encoding UTF8 (Join-Path $ArtifactDirectory 'failure.json')}catch{}
        try{$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory 'failure.png') -TimeoutSeconds 3}catch{}}
    throw $failure
}finally{if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)};$process.Dispose()}
