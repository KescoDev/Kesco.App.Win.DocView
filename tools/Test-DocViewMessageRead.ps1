<#
.SYNOPSIS
Tests manual message marks/shared history or one-shot automatic reading in an owned WPF simulator.
.DESCRIPTION
Only synthetic in-memory data, scoped UIA and owned-window screenshots. No SQL writes or outgoing messages.
Automatic mode uses the legacy five-second delay; unit tests cover timing with a virtual clock.
#>
[CmdletBinding()]
param([switch]$Automatic,[switch]$NativeKeys,[string]$ArtifactDirectory=(Join-Path $env:TEMP ('docview-message-read-ui-'+[guid]::NewGuid().ToString('N'))))
. "$PSScriptRoot\validation\combined\Resolve-ScenarioCommand.ps1"
$ErrorActionPreference='Stop';Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
$exe=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'))
$arguments=if($Automatic){'--demo-auto-read'}else{'--demo-substitution'}
$info=[Diagnostics.ProcessStartInfo]::new($exe,$arguments);$info.UseShellExecute=$false
$process=[Diagnostics.Process]::Start($info);$checks=[Collections.Generic.List[string]]::new()
function Wait-For([scriptblock]$Condition,[string]$Failure){
    $watch=[Diagnostics.Stopwatch]::StartNew()
    do{if(& $Condition){return};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt 20)
    throw $Failure
}
function Find-Control([string]$Id){
    $command=Get-DocViewScenarioCommand $root $Id $process.Id;if($command){return $command}
return $root.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))}
function Act([string]$Action,[string]$Id){
    if($Action -eq 'invoke' -and (Invoke-DocViewScenarioCommand $root $Id $process.Id)){return}
$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action $Action -ProcessId $process.Id -WindowHandle $mainHandle -AutomationId $Id}
function Screenshot([string]$Name){$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $mainHandle -OutputPath (Join-Path $ArtifactDirectory $Name)}
function Count-Is([int]$Employee,[int]$Unread){return (Find-Control "Folder.$Employee.0").Current.Name -like "*($Unread/125)"}
function Selected-Count {return ([Windows.Automation.SelectionPattern](Find-Control 'Archive.Documents').GetCurrentPattern([Windows.Automation.SelectionPattern]::Pattern)).Current.GetSelection().Length}
function Selected-ReadIs([bool]$Read){
    $grid=Find-Control 'Archive.Documents'
    $selected=$grid.GetCurrentPattern([Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()
    if($selected.Count -eq 0){return $false}
    foreach($row in $selected){
        # Read the current selected row's actual check box after reconciliation.
        $checkbox=$row.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::CheckBox))
        if(-not $checkbox){return $false}
        $state=$checkbox.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Current.ToggleState
        if(($state -eq [Windows.Automation.ToggleState]::On) -ne $Read){return $false}
    }
    return $true
}
function Mark([bool]$Read,[int]$Count){
    Wait-For {(Find-Control 'Archive.MarkRead').Current.IsEnabled} 'Mark unavailable'
    Act 'invoke' 'Archive.MarkRead'
    $expected=if($Read){"Прочитано. Обработано: $Count."}else{"Непрочитано. Обработано: $Count."}
    Wait-For {(Find-Control 'Archive.Refresh').Current.IsEnabled} 'Read reconciliation still busy'
    # Keep an actual render checkpoint for every completed mark operation.
    # The image is actual UI evidence; no model/service shortcut supplies the checked state.
    $script:readCheckpointCounter++
    Screenshot ('read-mark-'+$script:readCheckpointCounter+'.png')
    # The source-style grid exposes read state in checkboxes; the old debug status text is no longer mounted.
    Wait-For {(Selected-ReadIs $Read) -and (Find-Control 'Archive.Refresh').Current.IsEnabled} 'Visible read-state/reconciliation failed'
}
function Replay([bool]$Forward){
    $id=if($Forward){'Archive.RedoWork'}else{'Archive.UndoWork'}
    Wait-For {(Find-Control $id).Current.IsEnabled} 'History unavailable';Act 'invoke' $id
    $opposite=if($Forward){'Archive.UndoWork'}else{'Archive.RedoWork'}
    Wait-For {(Find-Control $opposite).Current.IsEnabled -and (Find-Control 'Archive.Refresh').Current.IsEnabled} 'History lost selection or did not finish'
}
try{
    Wait-For {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'Main missing'
    $mainHandle=[long]$process.MainWindowHandle;$root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$mainHandle)
    Wait-For {(Find-Control 'Archive.Status').Current.Name -eq 'Документы 1–100'} 'Archive missing'
    Act 'select' 'Document.1'
    Wait-For {(Test-DocViewMessagePage $root 'Сообщения 1–100')} 'Messages missing'
    if($Automatic){
        Act 'select' 'Document.4'
        Wait-For {(Selected-ReadIs $true) -and (Find-Control 'Archive.Refresh').Current.IsEnabled} 'Automatic mark failed'
        if(-not (Count-Is 1 41)){throw 'Old automatic selection was also read'}
        if((Selected-Count) -ne 1){throw 'Automatic reconciliation lost selection'}
        Screenshot 'automatic-read.png';$checks.Add('latest-selection-only-after-five-second-deadline')
        Mark $false 1
        Start-Sleep -Milliseconds 5500
        if(-not (Count-Is 1 42)){throw 'Explicit unread rearmed automatic mark on unchanged selection'}
        Screenshot 'explicit-unread-retained.png';$checks.Add('explicit-unread-not-immediately-reverted')
        Act 'select' 'Document.1'
    }else{
        Mark $true 2
        if(-not (Count-Is 1 41) -or -not (Count-Is 2 41)){throw 'Mark missed current employee'}
        if((Selected-Count) -ne 1){throw 'Mark lost selected document'}
        Screenshot 'read-all-current.png';$checks.Add('all-current-employees-counters-and-selection-preserved')
        Replay $false
        Wait-For {(Count-Is 1 41) -and (Count-Is 2 42)} 'Undo changed wrong recipient'
        Replay $true;Wait-For {(Count-Is 2 41)} 'Redo failed'
        Mark $false 2
        Replay $false;Replay $false
        Wait-For {(Count-Is 1 41) -and (Count-Is 2 41)} 'Unread undo failed'
        Replay $true;Replay $true
        Wait-For {(Count-Is 1 42) -and (Count-Is 2 42)} 'Unread redo failed'
        Screenshot 'unread-range-redo.png';$checks.Add('shared-history-lifo-and-whole-range-unread-redo')
        ([Windows.Automation.SelectionItemPattern](Find-Control 'Document.2').GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern)).AddToSelection()
        Mark $true 2
        if((Selected-Count) -ne 2){throw 'Mixed-selection reconciliation lost identities'}
        $checks.Add('mixed-selection-reads-and-retains-both-identities')
        if($NativeKeys){
            Act 'select' 'Document.4';Act 'focus' 'Archive.Documents'
            $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action key -ProcessId $process.Id -WindowHandle $mainHandle -AutomationId 'Archive.Documents' -Key 'SPACE'
            Wait-For {(Count-Is 1 40) -and (Count-Is 2 40)} 'Space did not mark unread selection'
            $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action key -ProcessId $process.Id -WindowHandle $mainHandle -AutomationId 'Archive.Documents' -Key 'SPACE'
            if(-not (Count-Is 1 40) -or -not (Count-Is 2 40)){throw 'Space toggled an already read document'}
            $checks.Add('native-space-reads-and-never-unreads')
        }
    }
    Act 'close' '';if(-not $process.WaitForExit(10000) -or $process.ExitCode -ne 0){throw 'Queue shutdown failed'}
    $checks.Add('normal-shutdown-with-owned-queues')
    $report=[pscustomobject]@{Scenario='Message read marks';Automatic=[bool]$Automatic;Success=$true;Checks=$checks.ToArray();UnexpectedDialogs=@();Artifacts=$ArtifactDirectory}
    $report | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $ArtifactDirectory 'scenario.json') -Encoding UTF8;$report
}catch{
    try{
        Screenshot 'failure.png'
        $grid=Find-Control 'Archive.Documents'
        $selection=$grid.GetCurrentPattern([Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()
        $diagnostics=@(foreach($peer in $selection){
            $children=@($peer.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.Condition]::TrueCondition))
            [pscustomobject]@{Id=$peer.Current.AutomationId;Children=@(foreach($child in $children){
                $pattern=$null;$value=$null;if($child.TryGetCurrentPattern([Windows.Automation.ValuePattern]::Pattern,[ref]$pattern)){$value=$pattern.Current.Value}
                [pscustomobject]@{Type=$child.Current.ControlType.ProgrammaticName;Id=$child.Current.AutomationId;Name=$child.Current.Name;Value=$value}
            })}
        })
        $diagnostics|ConvertTo-Json -Depth 6|Set-Content (Join-Path $ArtifactDirectory 'read-ui-diagnostic.json') -Encoding UTF8
    }catch{}
    throw
}finally{if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)};$process.Dispose()}
