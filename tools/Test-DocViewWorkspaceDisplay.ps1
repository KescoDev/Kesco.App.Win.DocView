<#
.SYNOPSIS
B02 source-shaped list, cross-page selection, column profiles and InfoGrid placements with owned deadlines.
#>
[CmdletBinding()]
param([string]$ArtifactDirectory=(Join-Path $env:TEMP ('docview-display-ui-'+[guid]::NewGuid().ToString('N'))),[switch]$ScenarioWorker)
$ErrorActionPreference='Stop'
if(-not $ScenarioWorker){& "$PSScriptRoot\Invoke-DocViewUiScenario.ps1" -ScriptPath $PSCommandPath -ArtifactDirectory $ArtifactDirectory -TimeoutSeconds 300 -StepTimeoutSeconds 35;return}
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
. "$PSScriptRoot\Write-DocViewUiScenarioState.ps1"
$null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
$profile=Join-Path $ArtifactDirectory 'display.json'
$exe=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'))
$script:process=$null;$script:handle=0;$script:version=0;$checks=[Collections.Generic.List[string]]::new();$timings=[Collections.Generic.List[object]]::new()
function Step([string]$Action){$script:version++;Write-Host "INFO: GUI B02 - $Action";Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'state.json') ([pscustomobject]@{Version=$script:version;LastAction=$Action;ExpectedState=$Action;WindowHandle=$script:handle})}
function Find($Root,[string]$Id){if($null -eq $Root){return $null};$Root.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))}
function Wait([scriptblock]$Condition,[string]$Expected){Step $Expected;$watch=[Diagnostics.Stopwatch]::StartNew();do{if(& $Condition){return};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt 25);throw $Expected}
function Act([string]$Action,[string]$Id,[long]$Window=$script:handle){Step "$Action $Id";$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action $Action -ProcessId $process.Id -WindowHandle $Window -AutomationId $Id -TimeoutSeconds 10}
function Expand([string]$Id){Step "expand $Id";$element=Find $root $Id;if($null -eq $element){throw "Missing menu $Id"};$element.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()}
function InvokeMenu([string]$Id){
    Step "invoke visible menu $Id"
    # WPF exposes an opened menu through both owner and popup paths. Compare UIA identities,
    # not path counts; reject genuinely different visible controls with the same selector.
    $matches=$root.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))
    $visible=@($matches|Where-Object {-not $_.Current.IsOffscreen})
    if($visible.Count -eq 0){throw "Menu is not visible: $Id"}
    foreach($candidate in $visible){if(-not [Windows.Automation.Automation]::Compare($visible[0],$candidate)){throw "Ambiguous visible menu: $Id"}}
    if(-not $visible[0].Current.IsEnabled){throw "Menu is disabled: $Id"}
    $visible[0].GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
}
function Menu([string]$Group,[string]$Id){Expand $Group;Wait {$null -ne (Find $root $Id)} "menu command visible $Id";InvokeMenu $Id}
function Ready{Wait {(Find $root 'Archive.Refresh').Current.IsEnabled} 'list action complete'}
function MessagesHidden{$control=Find $root 'Messages.List';$null -eq $control -or $control.Current.IsOffscreen -or $control.Current.BoundingRectangle.Height -eq 0}
function Snapshot([string]$Name,[long]$Window=$script:handle){Step "checkpoint $Name";$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $Window -OutputPath (Join-Path $ArtifactDirectory ($Name+'.png')) -TimeoutSeconds 5}
function Launch{
    Step 'launch isolated profile simulator';$watch=[Diagnostics.Stopwatch]::StartNew()
    $info=[Diagnostics.ProcessStartInfo]::new($exe,('--demo --demo-display-profile "'+$profile+'"'));$info.UseShellExecute=$false
    $script:process=[Diagnostics.Process]::Start($info);$null=$process.Handle
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'owned-process.json') ([pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks})
    Wait {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'owned main window created'
    $script:handle=[long]$process.MainWindowHandle;$script:root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$handle)
    Wait {$null -ne (Find $root 'Document.1') -or $null -ne (Find $root 'Document.125')} 'first bounded work page ready';Ready
    $grid=Find $root 'Archive.Documents';$rows=$grid.FindAll([Windows.Automation.TreeScope]::Children,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::DataItem))
    $visible=0;foreach($row in $rows){if(-not $row.Current.IsOffscreen -and $row.Current.BoundingRectangle.Height -gt 0){$visible++}}
    if($visible -gt 60){throw "Too many realized row containers: $visible"}
    $timings.Add([pscustomobject]@{FirstPageMilliseconds=$watch.ElapsedMilliseconds;VisibleRows=$visible;ProviderPageSize=100})
}
function CloseOwned{Act 'close' '';Wait {$process.HasExited} 'owned application actually exited';$process.Dispose();$script:process=$null}
function Columns{
    Menu 'Menu.Settings' 'Menu.Columns';Wait {$null -ne (Find $root 'Columns.Window')} 'columns window created'
    $script:dialog=Find $root 'Columns.Window';$script:dialogHandle=[long]$dialog.Current.NativeWindowHandle
}
function Placement([int]$Value){
    Expand 'Menu.Settings';Expand 'Messages.Placement';Wait {$null -ne (Find $root ('Messages.Placement.'+$Value))} 'placement command visible'
    InvokeMenu ('Messages.Placement.'+$Value);Ready
    $messages=(Find $root 'Messages.List').Current.BoundingRectangle;$list=(Find $root 'Archive.Documents').Current.BoundingRectangle
    $tree=(Find $root 'Archive.Folders').Current.BoundingRectangle
    if($Value -eq 0 -and ($messages.X -gt $list.Right -or $messages.Bottom -gt $list.Y+2)){throw 'InfoGrid is not under the tree above the document list'}
    if($Value -eq 1 -and $messages.X -lt $list.Right){throw 'InfoGrid is not beside the document'}
    if($Value -eq 2 -and ($messages.X -lt $list.Right -or $messages.Y -lt $tree.Bottom)){throw 'InfoGrid is not under the document'}
    Snapshot ('messages-'+$Value);$checks.Add('InfoGrid-placement-'+$Value)
}
try{
    Launch;$checks.Add('bounded-realized-first-page')
    Act 'select' 'Document.1';Wait {(Find $root 'Archive.Status').Current.Name -match 'Выбрано: 1'} 'one document selected'
    Act 'invoke' 'Archive.NextPage';Ready;Wait {$null -ne (Find $root 'Document.101')} 'second provider page visible'
    Act 'select' 'Document.101';Wait {(Find $root 'Archive.Status').Current.Name -match 'Выбрано: 2'} 'cross-page choice retained'
    Act 'invoke' 'Archive.PreviousPage';Ready;Wait {(Find $root 'Document.1').GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected} 'first-page choice restored'
    $checks.Add('cross-page-selection-and-restoration');Snapshot 'selected-two-pages'
    Menu 'Menu.View' 'Menu.ClearSelection';Wait {(Find $root 'Archive.Status').Current.Name -notmatch 'Выбрано:'} 'explicit all-page clear'
    Act 'select' 'Document.1';Wait {(Find $root 'Archive.Status').Current.Name -match 'Выбрано: 1'} 'keyboard start row selected'
    Step 'CTRL+HOME initializes the owned grid keyboard cell with verified foreground'
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action key -ProcessId $process.Id -WindowHandle $handle -AutomationId 'Archive.Documents' -Key 'CTRL+HOME' -TimeoutSeconds 10
    Wait {(Find $root 'Document.1').GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected} 'keyboard cursor starts on first row'
    Step 'DOWN key continues from the focused grid cell'
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action key -ProcessId $process.Id -WindowHandle $handle -Key 'DOWN' -TimeoutSeconds 10
    Wait {(Find $root 'Document.2').GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected} 'keyboard selected next visible document'
    $checks.Add('owned-keyboard-navigation');Menu 'Menu.View' 'Menu.ClearSelection'
    Act 'invoke' 'Archive.Column.Title';Ready;Wait {$null -ne (Find $root 'Document.125')} 'DESC-first global title order'
    $checks.Add('header-desc-global-order');Act 'invoke' 'Archive.Column.Title';Ready;Wait {$null -ne (Find $root 'Document.1')} 'primary title toggles ASC'
    $checks.Add('header-asc-global-order')
    Columns;Act 'invoke' 'Columns.Cancel' $dialogHandle;Wait {$null -eq (Find $root 'Columns.Window')} 'column cancel closes without mutation';$checks.Add('columns-cancel')
    Columns;Act 'select' 'Columns.Row.Title' $dialogHandle;Act 'invoke' 'Columns.Down' $dialogHandle;Act 'invoke' 'Columns.Apply' $dialogHandle
    Wait {$null -eq (Find $root 'Columns.Window')} 'column apply closes';Ready;$checks.Add('columns-apply')
    Placement 0;Placement 1;Placement 2
    Menu 'Menu.View' 'Menu.ShowMessages';Wait {MessagesHidden} 'message panel hidden';$checks.Add('messages-hidden')
    CloseOwned;$saved=Get-Content -LiteralPath $profile -Raw -Encoding UTF8|ConvertFrom-Json
    if($saved.Layout.MessagePlacement -ne 2 -or $saved.Layout.MessagesVisible){throw 'Message layout was not drained to the fixture'}
    $work=@($saved.Profiles|Where-Object {$_.Style -eq 0})[0];$title=@($work.Columns|Where-Object {$_.Field -eq 1})[0]
    if($title.Position -ne 2){throw 'Column movement was not persisted'}
    Launch;Wait {MessagesHidden} 'persisted message visibility restored';$checks.Add('profile-reopen')
    Menu 'Menu.View' 'Menu.ShowMessages';Ready;Snapshot 'reopened-profile'
    Columns;Act 'invoke' 'Columns.Reset' $dialogHandle;Act 'invoke' 'Columns.Apply' $dialogHandle;Wait {$null -eq (Find $root 'Columns.Window')} 'column reset closes';Ready
    $checks.Add('columns-reset');CloseOwned;$checks.Add('actual-owned-window-exit')
    [pscustomobject]@{Success=$true;Checks=$checks;Timings=$timings;UnexpectedDialogs=0;NativeInputVerified=$true;LegacyVisualPercentageMeasured=$false}|ConvertTo-Json -Depth 6|Set-Content -Encoding UTF8 (Join-Path $ArtifactDirectory 'result.json')
}catch{
    $failure=$_
    if($null -ne $process -and -not $process.HasExited -and $handle){try{$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory 'failure.png') -TimeoutSeconds 3;$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action inspect -ProcessId $process.Id -WindowHandle $handle -TimeoutSeconds 3|ConvertTo-Json -Depth 8|Set-Content -Encoding UTF8 (Join-Path $ArtifactDirectory 'failure-tree.json')}catch{}}
    [pscustomobject]@{Success=$false;Checks=$checks;Failure=[string]$failure}|ConvertTo-Json -Depth 5|Set-Content -Encoding UTF8 (Join-Path $ArtifactDirectory 'result.json');throw $failure
}finally{if($null -ne $process){if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)};$process.Dispose()}}
