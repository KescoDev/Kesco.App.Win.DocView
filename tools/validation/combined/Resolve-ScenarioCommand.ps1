<#
.SYNOPSIS
Routes former development-toolbar command identities to their current source-style menus.
.DESCRIPTION
Dot-sourced only by owned GUI scenarios. Returns actual UIA elements, never synthesized state.
Unavailable/ambiguous commands fail explicitly. Context-menu input is scoped to the verified
scenario process; the existing driver must confirm foreground ownership before sending it.
#>
$script:DocViewScenarioToolsRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
function Get-DocViewScenarioCommand($Root,[string]$Id,[int]$ProcessId){
    $folders=@{'Archive.CreateFolder'='Folder.Create';'Archive.RenameFolder'='Folder.Rename';'Archive.DeleteFolder'='Folder.Delete';'Archive.MoveFolder'='Folder.Move'}
    $groups=@{'Archive.WorkPlaces'='Menu.Document';'Archive.EditWork'='Menu.Document';'Archive.EndWork'='Menu.Document';'Archive.MailingLists'='Menu.Settings';'Notifications.Simulate'='Menu.Help'}
    if(-not $folders.ContainsKey($Id) -and -not $groups.ContainsKey($Id) -and $Id -ne 'Archive.MarkRead'){return $null}
    $find={param($Scope,$Key) $Scope.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Key))}
    $actualId=if($folders.ContainsKey($Id)){$folders[$Id]}else{$Id}
    $element=& $find $Root $actualId
        if(-not $element -or $element.Current.IsOffscreen){
            $owned=[Windows.Automation.AutomationElement]::RootElement.FindAll([Windows.Automation.TreeScope]::Children,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$ProcessId))
            $visible=@(foreach($window in $owned){$candidate=& $find $window $actualId;if($candidate -and -not $candidate.Current.IsOffscreen){$candidate}})
            if($visible.Count -gt 1){throw 'Ambiguous owned command.'}
            if($visible.Count -eq 1){$element=$visible[0]}
        }
    if($element -and -not $element.Current.IsOffscreen){return $element}
    if($Id -eq 'Archive.MarkRead'){
        $tools=$script:DocViewScenarioToolsRoot
        $grid=& $find $Root 'Archive.Documents'
        $selection=$grid.GetCurrentPattern([Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()
        # Preserve the actual selected peers while focusing/opening their context menu.
        # UIA AddToSelection does not establish keyboard focus like a real Ctrl-click.
        $grid.SetFocus()
        foreach($row in $selection){$row.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).AddToSelection()}
        $null=& "$tools\Invoke-DocViewUi.ps1" -Action key -ProcessId $ProcessId -WindowHandle ([long]$Root.Current.NativeWindowHandle) -Key 'SHIFT+F10' -TimeoutSeconds 10
        foreach($row in $selection){if(-not $row.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected){$row.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).AddToSelection()}}
        $ready=[Diagnostics.Stopwatch]::StartNew()
        while(-not (& $find $Root 'Archive.Refresh').Current.IsEnabled -and $ready.Elapsed.TotalSeconds -lt 3){Start-Sleep -Milliseconds 50}
    }elseif($folders.ContainsKey($Id)){
        $tree=& $find $Root 'Archive.Folders'
        if(-not $tree){throw 'Owned folder tree unavailable for context command.'}
        $selection=$tree.GetCurrentPattern([Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()
        if($selection.Count -ne 1){throw 'Context command requires one selected folder.'}
        $targetId=$selection[0].Current.AutomationId
        $tools=$script:DocViewScenarioToolsRoot
        $null=& "$tools\Invoke-DocViewUi.ps1" -Action key -ProcessId $ProcessId -WindowHandle ([long]$Root.Current.NativeWindowHandle) -AutomationId $targetId -Key 'SHIFT+F10' -TimeoutSeconds 10
    }else{
        $group=& $find $Root $groups[$Id]
        if(-not $group){throw 'Owned command menu unavailable.'}
        $group.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    }
    $watch=[Diagnostics.Stopwatch]::StartNew()
    do{
        $element=& $find $Root $actualId
        if(-not $element -or $element.Current.IsOffscreen){
            $owned=[Windows.Automation.AutomationElement]::RootElement.FindAll([Windows.Automation.TreeScope]::Children,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$ProcessId))
            $visible=@(foreach($window in $owned){$candidate=& $find $window $actualId;if($candidate -and -not $candidate.Current.IsOffscreen){$candidate}})
            if($visible.Count -gt 1){throw 'Ambiguous owned command.'}
            if($visible.Count -eq 1){$element=$visible[0]}
        }
        if($element -and -not $element.Current.IsOffscreen){return $element}
        Start-Sleep -Milliseconds 50
    }while($watch.Elapsed.TotalSeconds -lt 3)
    throw ('Current source-style command unavailable: '+$Id)
}

function Invoke-DocViewScenarioCommand($Root,[string]$Id,[int]$ProcessId){
    $element=Get-DocViewScenarioCommand $Root $Id $ProcessId
    if(-not $element){return $false}
    if(-not $element.Current.IsEnabled){throw ('Command disabled: '+$Id)}
    $element.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    return $true
}

function Test-DocViewMessagePage($Root,[string]$Expected){
    # Successful page labels are deliberately collapsed in the source-style InfoGrid.
    # Verify actual list metadata, the first message identity and paging availability instead.
    $find={param($Key) $Root.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Key))}
    if($Expected -eq 'Сообщения 1–100'){$count=100;$first='Message.999';$forward=$true;$back=$false}
    elseif($Expected -eq 'Сообщения 101–125'){$count=25;$first='Message.899';$forward=$false;$back=$true}
    elseif($Expected -eq 'Сообщения 1–3'){$count=3;$first='Message.999';$forward=$false;$back=$false}
    else{$status=& $find 'Messages.Status';return $status -and $status.Current.Name -eq $Expected}
    $list=& $find 'Messages.List';if(-not $list){return $false}
    $rows=$list.FindAll([Windows.Automation.TreeScope]::Children,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::ListItem))
    $pattern=$null
    if($list.TryGetCurrentPattern([Windows.Automation.ItemContainerPattern]::Pattern,[ref]$pattern)){
        $actualCount=0;$item=$null
        do{$item=$pattern.FindItemByProperty($item,$null,$null);if($item){$actualCount++}}while($item -and $actualCount -le 100)
    }else{throw 'Actual virtualized message metadata is unavailable.'}
    if($actualCount -ne $count -or -not (& $find $first)){
        $observation="Message UIA: rows=$($rows.Count), metadata=$actualCount, expected=$count, first=$([bool](& $find $first))"
        if($script:DocViewLastMessageObservation -ne $observation){Write-Host $observation;$script:DocViewLastMessageObservation=$observation}
        return $false
    }
    if($count -eq 3){return $true}
    $next=& $find 'Messages.Next';$previous=& $find 'Messages.Previous'
    return $next -and $previous -and $next.Current.IsEnabled -eq $forward -and $previous.Current.IsEnabled -eq $back
}
