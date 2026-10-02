<#
.SYNOPSIS
Exercises B09 in the source main tree/grid, Links popup and grouping/date dialogs.
.DESCRIPTION
Runs only its owned --demo process under independent overall/action deadlines.
Checks source composition geometry and captures window checkpoints. Functional
success and geometry checks do not establish legacy screenshot parity.
#>
[CmdletBinding()]
param([string]$ArtifactDirectory=(Join-Path $env:TEMP ('docview-catalog-ui-'+[guid]::NewGuid().ToString('N'))),[switch]$ScenarioWorker)
$ErrorActionPreference='Stop'
if(-not $ScenarioWorker){& "$PSScriptRoot\Invoke-DocViewUiScenario.ps1" -ScriptPath $PSCommandPath -ArtifactDirectory $ArtifactDirectory -TimeoutSeconds 240 -StepTimeoutSeconds 35;return}
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
. "$PSScriptRoot\Write-DocViewUiScenarioState.ps1"
$exe=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'))
$info=[Diagnostics.ProcessStartInfo]::new($exe,'--demo');$info.UseShellExecute=$false
$process=[Diagnostics.Process]::Start($info);$null=$process.Handle
$null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
[pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks} | ConvertTo-Json | Set-Content -Encoding UTF8 (Join-Path $ArtifactDirectory 'owned-process.json')
$checks=[Collections.Generic.List[string]]::new();$steps=[Collections.Generic.List[object]]::new();$script:version=0;$script:handle=0
function State([string]$Expected){
    $script:version++
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'state.json') ([pscustomobject]@{Version=$script:version;LastAction=$script:lastAction;ExpectedState=$Expected;WindowHandle=$script:handle})
}
function Step([string]$Action){
    $script:lastAction=$Action;$steps.Add([pscustomobject]@{Utc=[DateTime]::UtcNow.ToString('o');Action=$Action})
    $steps | ConvertTo-Json -Depth 4 | Set-Content -Encoding UTF8 (Join-Path $ArtifactDirectory 'steps.json')
    State $Action;Write-Host "INFO: GUI — $Action"
}
function Find($Root,[string]$Id){if($null -eq $Root){return $null};$Root.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))}
function Wait([scriptblock]$Condition,[string]$Expected){
    State $Expected;$watch=[Diagnostics.Stopwatch]::StartNew()
    do{if(& $Condition){return};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt 25)
    throw $Expected
}
function Act([string]$Action,[string]$Id,[long]$Window=$script:mainHandle){
    Step "$Action $Id";$script:handle=$Window
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action $Action -ProcessId $process.Id -WindowHandle $Window -AutomationId $Id -TimeoutSeconds 15
}
function Expand([string]$Id){
    Step "expand $Id";$control=Find $root $Id;if($null -eq $control){throw "Missing tree node $Id"}
    $pattern=$control.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern);$pattern.Expand()
    Wait {$current=Find $root $Id;$null -ne $current -and $current.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Current.ExpandCollapseState -eq [Windows.Automation.ExpandCollapseState]::Expanded} "Tree branch did not expand: $Id"
}
function Choose([string]$Id,[string]$Name){
    Step "select and close dropdown $Id";$control=Find $dialog $Id
    $pattern=$control.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern);$pattern.Expand()
    $filter=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty,$Name)
    Wait {$script:choice=$control.FindFirst([Windows.Automation.TreeScope]::Descendants,$filter);$null -ne $choice} "Choice missing in $Id"
    $selection=$null
    while($null -ne $choice -and -not $choice.TryGetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern,[ref]$selection)){
        $choice=[Windows.Automation.TreeWalker]::ControlViewWalker.GetParent($choice)
        if($null -ne $choice -and $choice.Equals($control)){throw "Selectable item missing in $Id"}
    }
    if($null -eq $selection){throw "SelectionPattern unavailable in $Id"};$selection.Select();$pattern.Collapse()
    Wait {$selection.Current.IsSelected -and $pattern.Current.ExpandCollapseState -eq [Windows.Automation.ExpandCollapseState]::Collapsed} "Dropdown remained open: $Id"
}
function Checkpoint([string]$Name,[long]$Window=$script:mainHandle){
    Step "screenshot checkpoint $Name"
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $Window -OutputPath (Join-Path $ArtifactDirectory ($Name+'.png')) -TimeoutSeconds 5
}
function Dialog([string]$Id){
    Wait {$script:dialog=Find $root $Id;$null -ne $dialog} "Owned dialog missing: $Id"
    $script:handle=[long]$dialog.Current.NativeWindowHandle
}
function Ready{$script:handle=$script:mainHandle;Wait {(Find $root 'Archive.Refresh').Current.IsEnabled -and (Find $root 'Catalog.Filter').Current.IsEnabled} 'Main queue or owned dialog did not complete'}
function OpenOrganization{
    Ready;Act 'select' 'Catalog.Node.|';Ready
    Step 'archive root context menu SHIFT+F10'
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action key -ProcessId $process.Id -WindowHandle $mainHandle -AutomationId 'Catalog.Node.|' -Key 'SHIFT+F10' -TimeoutSeconds 10
    Wait {$null -ne (Find $root 'Catalog.SelectOrganization')} 'Archive selector command missing'
    (Find $root 'Catalog.SelectOrganization').GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    Dialog 'Catalog.Organization.Window';Wait {(Find $dialog 'Catalog.Organization.Choices').Current.IsEnabled} 'Organization directory did not finish'
}
function SelectedOrganization([string]$Name){
    $combo=Find $dialog 'Catalog.Organization.Choices'
    $selected=$combo.GetCurrentPattern([Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()
    if($selected.Count -ne 1 -or $selected[0].Current.Name -ne $Name){throw "Organization selection was not preserved: $Name"}
}
function ContextCommand([string]$Target,[string]$Command){
    Ready;Act 'select' $Target;Ready;Step "context $Target -> $Command"
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action key -ProcessId $process.Id -WindowHandle $mainHandle -AutomationId $Target -Key 'SHIFT+F10' -TimeoutSeconds 10
    Wait {$null -ne (Find $root $Command)} "Context command missing: $Command"
    (Find $root $Command).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
}
function ShareChoice{
    ContextCommand 'Catalog.Node.|\T:1\L:3' 'Catalog.Share';Dialog 'Lookup.Window'
    Wait {$null -ne (Find $dialog 'Lookup.Item.2')} 'Synthetic recipient missing'
    Act 'select' 'Lookup.Item.2' $handle;Act 'invoke' 'Lookup.Choose' $handle;Act 'invoke' 'Lookup.Apply' $handle
    Dialog 'Catalog.Share.Window';Wait {(Find $dialog 'Catalog.Share.Confirm').Current.IsEnabled} 'Captured folder confirmation unavailable'
}
function CheckNavigationRatio{
    # Plain WPF Grid has no UIA peer; measure its visible children and the full-width menu.
    $left=(Find $root 'Archive.Folders').Current.BoundingRectangle
    $full=(Find $root 'Archive.Menu').Current.BoundingRectangle
    $splitter=(Find $root 'Layout.DocumentSplitter').Current.BoundingRectangle
    $ratio=$left.Width/($full.Width-$splitter.Width)
    if([Math]::Abs($ratio-0.25) -gt 0.01){throw "Left panels occupy $ratio; expected 25% before manual resizing"}
}
try{
    Step 'launch owned simulator';Wait {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'Main window missing'
    $script:mainHandle=[long]$process.MainWindowHandle;$script:handle=$mainHandle;$root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$mainHandle)
    if($root.Current.AutomationId -ne 'DocView.MainWindow'){throw 'Unexpected main owner'}
    Ready;Step 'check maximized launch and 25% navigation at both window sizes'
    $window=$root.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern)
    if($window.Current.WindowVisualState -ne [Windows.Automation.WindowVisualState]::Maximized){throw 'Main window did not start maximized'}
    CheckNavigationRatio
    $window.SetWindowVisualState([Windows.Automation.WindowVisualState]::Normal)
    Wait {$window.Current.WindowVisualState -eq [Windows.Automation.WindowVisualState]::Normal} 'Main window did not restore'
    CheckNavigationRatio
    $window.SetWindowVisualState([Windows.Automation.WindowVisualState]::Maximized)
    Wait {$window.Current.WindowVisualState -eq [Windows.Automation.WindowVisualState]::Maximized} 'Main window did not maximize again'
    CheckNavigationRatio;$checks.Add('maximized-launch-and-responsive-quarter-width-navigation')
    Ready;Act 'select' 'Folder.1.0';Wait {$null -ne (Find $root 'Document.1')} 'Work document viewport missing'
    $treeRect=(Find $root 'Archive.Folders').Current.BoundingRectangle;$gridRect=(Find $root 'Archive.Documents').Current.BoundingRectangle
    if([Math]::Abs($treeRect.Left-$gridRect.Left) -gt 3 -or [Math]::Abs($treeRect.Width-$gridRect.Width) -gt 3 -or $treeRect.Bottom -gt $gridRect.Top){throw 'Source tree-above-grid left-panel composition violated'}
    Checkpoint 'main-work';$checks.Add('shared-left-tree-above-grid-source-composition')
    Act 'select' 'Document.1';Wait {(Find $root 'Archive.Links').Current.IsEnabled} 'Authorized Links capability missing'
    Act 'invoke' 'Archive.Links';Dialog 'Links.Window'
    Wait {(Find $dialog 'Pinned.Add').Current.IsEnabled -and $null -ne (Find $dialog 'Links.Node.Bases.Root.0') -and $null -ne (Find $dialog 'Links.Node.Results.Root.0')} 'Source Links pair did not load'
    $popupRect=$dialog.Current.BoundingRectangle;$buttonRect=(Find $dialog 'Pinned.Add').Current.BoundingRectangle;$linksRect=(Find $dialog 'Links.Tree').Current.BoundingRectangle
    $scale=$popupRect.Width/296
    if([Math]::Abs($popupRect.Height-200*$scale) -gt 3 -or $buttonRect.Top -lt $linksRect.Bottom-2){throw 'Source MenuList tree/bottom-action composition violated'}
    Checkpoint 'source-links-popup' $handle;Act 'invoke' 'Pinned.Add' $handle
    Wait {$null -eq (Find $root 'Links.Window') -and $null -ne (Find $root 'Pinned.1001.Both') -and $null -ne (Find $root 'Catalog.Document.1002')} 'Pin did not commit after popup closed'
    $checks.Add('source-links-popup-explicit-pin-after-actual-close')
    Expand 'Pinned.1001.Both';Wait {$null -ne (Find $root 'Pinned.1001.Results') -and $null -ne (Find $root 'Pinned.1001.Bases')} 'Finite direct relation groups missing'
    Act 'select' 'Pinned.1001.Results';Wait {$null -ne (Find $root 'Catalog.Document.1002') -and $null -ne (Find $root 'Catalog.Document.1006') -and $null -eq (Find $root 'Catalog.Document.1003')} 'Wrong direction document page'
    Act 'select' 'Catalog.Document.1002';Ready;Act 'invoke' 'Catalog.Goto'
    Wait {$null -ne (Find $root 'Catalog.Node.|\L:3\T:1') -and $null -ne (Find $root 'Catalog.Document.1002')} 'Typed archive route was not restored'
    Checkpoint 'catalog-person-type';$checks.Add('finite-pinned-directions-and-resolved-catalog-route')
    Act 'select' 'Catalog.Document.1002';Ready;Step 'document person submenu through SHIFT+F10'
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action key -ProcessId $process.Id -WindowHandle $mainHandle -AutomationId 'Archive.Documents' -Key 'SHIFT+F10' -TimeoutSeconds 10
    Wait {$null -ne (Find $root 'Catalog.PersonFolder')} 'Person-folder submenu missing'
    (Find $root 'Catalog.PersonFolder').GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    Wait {$null -ne (Find $root 'Catalog.PersonFolder.3')} 'Authorized document person not loaded'
    if($null -ne (Find $root 'Catalog.PersonFolder.1')){throw 'Current organization was not excluded from a multi-person menu'}
    Checkpoint 'document-person-submenu'
    (Find $root 'Catalog.PersonFolder.3').GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    Ready;Wait {$null -ne (Find $root 'Catalog.Document.1002') -and (Find $root 'Catalog.Node.|\L:3\T:1').GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected} 'Person navigation lost captured document or target route'
    $checks.Add('lazy-document-person-submenu-excludes-current-company-and-navigates')
    Act 'invoke' 'Catalog.Grouping';Dialog 'Catalog.Preferences.Window'
    $first=(Find $dialog 'Catalog.Grouping.First').Current.BoundingRectangle;$second=(Find $dialog 'Catalog.Grouping.Second').Current.BoundingRectangle;$sublevels=(Find $dialog 'Catalog.Grouping.Sublevels').Current.BoundingRectangle
    if($first.Bottom -ge $second.Top -or $second.Bottom -ge $sublevels.Top){throw 'Source two-level grouping composition violated'}
    Choose 'Catalog.Grouping.First' 'Тип документа';Choose 'Catalog.Grouping.Second' 'Лицо';Checkpoint 'source-grouping-dialog' $handle
    Act 'invoke' 'Catalog.Preferences.Apply' $handle;Wait {$null -eq (Find $root 'Catalog.Preferences.Window')} 'Grouping dialog remained open';Ready
    Expand 'Catalog.Node.|';Wait {$null -ne (Find $root 'Catalog.Node.|\T:1')} 'Type-first grouping missing'
    Expand 'Catalog.Node.|\T:1';Wait {$null -ne (Find $root 'Catalog.Node.|\T:1\L:3')} 'Type/person level missing'
    Act 'select' 'Catalog.Node.|\T:1\L:3';Wait {$null -ne (Find $root 'Catalog.Document.1002')} 'Grouped document viewport missing'
    Act 'select' 'Catalog.Document.1002';Ready;Act 'invoke' 'Archive.Refresh';Ready
    Wait {$null -ne (Find $root 'Catalog.Document.1002') -and (Find $root 'Catalog.Node.|\T:1\L:3').GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected} 'Refresh lost current path or document page'
    $checks.Add('grouping-CAS-lazy-type-person-and-refresh-context')
    ShareChoice;Checkpoint 'catalog-share-confirmation' $handle;Act 'invoke' 'Catalog.Share.Cancel' $handle;Ready
    ShareChoice;Act 'invoke' 'Catalog.Share.Confirm' $handle;Ready
    Wait {$null -eq (Find $root 'Catalog.Share.Window')} 'Confirmed grant window did not close'
    ShareChoice;Act 'invoke' 'Catalog.Share.Confirm' $handle;Ready
    Wait {$null -eq (Find $root 'Catalog.Share.Window')} 'Repeated explicit grant window did not close'
    # Reconciliation when the owner regains activity replaces the transient status.
    # Changed-count/idempotence are asserted by service/SQL tests, not by racing this display text.
    $checks.Add('synthetic-recipient-detached-confirm-cancel-and-repeat-completion')
    Act 'invoke' 'Catalog.Filter';Dialog 'Catalog.Preferences.Window';Act 'select' 'Catalog.Date.5' $handle
    Checkpoint 'source-date-dialog' $handle;Act 'invoke' 'Catalog.Preferences.Cancel' $handle
    Wait {$null -eq (Find $root 'Catalog.Preferences.Window')} 'Cancelled date dialog remained open';Ready
    if($null -eq (Find $root 'Catalog.Document.1002')){throw 'Cancelled filter changed current viewport'}
    Act 'invoke' 'Catalog.Filter';Dialog 'Catalog.Preferences.Window';Act 'select' 'Catalog.Date.5' $handle;Act 'invoke' 'Catalog.Preferences.Apply' $handle
    Wait {$null -eq (Find $root 'Catalog.Preferences.Window')} 'Applied date dialog remained open';Ready;$checks.Add('detached-date-cancel-and-explicit-apply')
    OpenOrganization;SelectedOrganization 'Тестовая организация'
    Choose 'Catalog.Organization.Choices' 'Тестовый контрагент';Checkpoint 'source-organization-cancel' $handle
    Act 'invoke' 'Catalog.Organization.Cancel' $handle;Ready
    OpenOrganization;SelectedOrganization 'Тестовая организация'
    Choose 'Catalog.Organization.Choices' 'Тестовый контрагент';Act 'invoke' 'Catalog.Organization.Apply' $handle;Ready
    OpenOrganization;SelectedOrganization 'Тестовый контрагент';$checks.Add('organization-detached-cancel-and-persisted-explicit-choice')
    Choose 'Catalog.Organization.Choices' '[Все организации]';Act 'invoke' 'Catalog.Organization.Apply' $handle;Ready
    OpenOrganization;SelectedOrganization '[Все организации]';Checkpoint 'source-all-organizations' $handle
    Choose 'Catalog.Organization.Choices' 'Тестовая организация';Act 'invoke' 'Catalog.Organization.Apply' $handle;Ready
    $checks.Add('organization-zero-means-all-and-restores-explicit-company')
    OpenOrganization;Act 'close' '' $mainHandle
    State 'Owner and child must actually exit within 10 seconds'
    if(-not $process.WaitForExit(10000) -or $process.ExitCode -ne 0){throw 'Owner shutdown did not drain the open child'}
    $checks.Add('owner-shutdown-drains-child')
    [pscustomobject]@{Scenario='B09 source catalog composition and lifecycle';Success=$true;Checks=$checks;UnexpectedDialogs=@();VisualParity='Approximate source composition; exact comparison deferred under user 80% target. Recipient uses local stand selector; external Web.UserDialog deferred.';Artifacts=$ArtifactDirectory} | ConvertTo-Json -Depth 5 | Set-Content -Encoding UTF8 (Join-Path $ArtifactDirectory 'result.json')
}catch{
    $failure=$_;Write-Host "WARNING: Failed after $script:lastAction; artifacts: $ArtifactDirectory"
    [pscustomobject]@{Scenario='B09 source catalog composition and lifecycle';Success=$false;LastAction=$script:lastAction;Error=$failure.Exception.Message;Checks=$checks;Artifacts=$ArtifactDirectory} | ConvertTo-Json -Depth 5 | Set-Content -Encoding UTF8 (Join-Path $ArtifactDirectory 'result.json')
    if($handle -and -not $process.HasExited){
        try{$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action inspect -ProcessId $process.Id -WindowHandle $handle -TimeoutSeconds 3 | ConvertTo-Json -Depth 8 | Set-Content -Encoding UTF8 (Join-Path $ArtifactDirectory 'failure.json')}catch{}
        try{$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -TimeoutSeconds 3 -OutputPath (Join-Path $ArtifactDirectory 'failure.png')}catch{}
    }
    throw $failure
}finally{if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)};$process.Dispose()}
