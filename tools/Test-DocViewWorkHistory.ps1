<#
.SYNOPSIS
Replays approved whole-action work history in WPF using --demo and scoped UIA.
.DESCRIPTION
Checks whole-group undo, all-placement restoration after end-work,
redo, menu/button availability and clearing. No SQL. Artifacts remain outside Git.
#>
[CmdletBinding()]
param([string]$ArtifactDirectory=(Join-Path $env:TEMP ('docview-history-ui-'+[guid]::NewGuid().ToString('N'))),[switch]$NativeKeys)
$ErrorActionPreference='Stop';Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
$exe=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'))
$info=[Diagnostics.ProcessStartInfo]::new($exe,'--demo');$info.UseShellExecute=$false
$process=[Diagnostics.Process]::Start($info);$checks=[Collections.Generic.List[string]]::new()
function Wait-For([scriptblock]$Condition,[string]$Failure){
    $watch=[Diagnostics.Stopwatch]::StartNew()
    do{if(& $Condition){return};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt 20)
    throw $Failure
}
function Find-Control($Root,[string]$Id){return $Root.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))}
function Act([string]$Action,[string]$Id,[long]$Handle=$script:mainHandle){$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action $Action -ProcessId $process.Id -WindowHandle $Handle -AutomationId $Id}
function Select-Rows([string[]]$Ids){
    Act 'select' $Ids[0]
    foreach($id in ($Ids | Select-Object -Skip 1)){([Windows.Automation.SelectionItemPattern](Find-Control $root $id).GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern)).AddToSelection()}
}
function Open-Batch([string]$Command){
    Wait-For {(Find-Control $root $Command).Current.IsEnabled} 'Batch unavailable';Act 'invoke' $Command
    Wait-For {$null -ne (Find-Control $root 'WorkBatch.Window')} 'Batch missing'
    $script:dialog=Find-Control $root 'WorkBatch.Window';$script:handle=[long]$dialog.Current.NativeWindowHandle
    Wait-For {(Find-Control $dialog 'WorkBatch.Apply').Current.IsEnabled} 'Batch not ready'
}
function Commit-Batch([string]$Expected){
    Act 'invoke' 'WorkBatch.Apply' $handle
    Wait-For {(Find-Control $dialog 'WorkBatch.Status').Current.Name -eq $Expected} 'Batch outcome mismatch'
    Act 'invoke' 'WorkBatch.Cancel' $handle
    Wait-For {$null -eq (Find-Control $root 'WorkBatch.Window') -and (Find-Control $root 'Archive.Refresh').Current.IsEnabled} 'Owner refresh missing'
}
function Replay([bool]$Forward){
    $id=if($Forward){'Archive.RedoWork'}else{'Archive.UndoWork'}
    Wait-For {(Find-Control $root $id).Current.IsEnabled} "History unavailable: $id"
    if($NativeKeys){
        Act 'focus' $id
        $key=if($Forward){'CTRL+Y'}else{'CTRL+Z'}
        $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action key -ProcessId $process.Id -WindowHandle $mainHandle -AutomationId $id -Key $key
    }else{Act 'invoke' $id}
    $expected=if($Forward){'Повторено: 1.'}else{'Отменено: 1.'}
    Wait-For {(Find-Control $root 'Archive.HistoryStatus').Current.Name -eq $expected -and (Find-Control $root 'Archive.Refresh').Current.IsEnabled} 'History outcome mismatch'
}
function Screenshot([string]$Name){$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $mainHandle -OutputPath (Join-Path $ArtifactDirectory $Name)}
try{
    Wait-For {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'Main missing'
    $script:mainHandle=[long]$process.MainWindowHandle;$root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$mainHandle)
    Wait-For {(Find-Control $root 'Archive.Status').Current.Name -eq 'Документы 1–100'} 'Archive missing'
    if((Find-Control $root 'Archive.UndoWork').Current.IsEnabled){throw 'Empty history enabled'}
    Select-Rows @('Document.1','Document.2');Open-Batch 'Archive.EditWork'
    ([Windows.Automation.TogglePattern](Find-Control $dialog 'WorkChoice.1.11').GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern)).Toggle()
    Commit-Batch 'Готово. Добавлено: 2; удалено из работы: 0; прочитано документов: 0.'
    Replay $false
    Act 'select' 'Folder.1.11'
    Wait-For {(Find-Control $root 'Archive.Status').Current.Name -eq 'В папке нет документов.'} 'Whole group was not undone'
    Screenshot 'undo-whole-group.png';Replay $true
    Wait-For {$null -ne (Find-Control $root 'Document.253') -and $null -ne (Find-Control $root 'Document.254')} 'Whole group was not redone'
    $checks.Add('group-add-whole-action-undo-redo')
    Select-Rows @('Document.253','Document.254');Open-Batch 'Archive.EndWork'
    Commit-Batch 'Готово. Добавлено: 0; удалено из работы: 6; прочитано документов: 0.'
    if((Find-Control $root 'Archive.RedoWork').Current.IsEnabled){throw 'New action retained redo'}
    Replay $false
    Wait-For {$null -ne (Find-Control $root 'Document.257') -and $null -ne (Find-Control $root 'Document.260')} 'Not all source memberships restored'
    Screenshot 'undo-all-placements.png'
    Act 'select' 'Folder.1.0'
    Wait-For {$null -ne (Find-Control $root 'Document.255') -and $null -ne (Find-Control $root 'Document.258')} 'Root memberships were not restored'
    Act 'select' 'Folder.1.10'
    Wait-For {$null -ne (Find-Control $root 'Document.256') -and $null -ne (Find-Control $root 'Document.259')} 'Other folder memberships were not restored'
    Act 'select' 'Folder.1.11'
    Wait-For {$null -ne (Find-Control $root 'Document.257')} 'Source not loaded'
    Replay $true
    Wait-For {(Find-Control $root 'Archive.Status').Current.Name -eq 'В папке нет документов.'} 'Whole action redo did not clear source'
    Act 'select' 'Folder.1.0'
    Wait-For {$null -ne (Find-Control $root 'Document.3')} 'Root not loaded after redo'
    if($null -ne (Find-Control $root 'Document.255') -or $null -ne (Find-Control $root 'Document.258')){throw 'Redo left root membership'}
    $checks.Add('end-work-one-undo-restores-all-documents-and-placements-redo')
    Act 'invoke' 'Archive.ClearHistory'
    if((Find-Control $root 'Archive.UndoWork').Current.IsEnabled -or (Find-Control $root 'Archive.RedoWork').Current.IsEnabled){throw 'Clear left actionable history'}
    Screenshot 'history-cleared.png';$checks.Add('explicit-clear-without-data-write')
    Act 'close' '';if(-not $process.WaitForExit(10000) -or $process.ExitCode -ne 0){throw 'Queue shutdown failed'}
    $report=[pscustomobject]@{Scenario='Whole-action work history';Success=$true;Checks=$checks.ToArray();NativeKeyboard=[bool]$NativeKeys;UnexpectedDialogs=@();Artifacts=$ArtifactDirectory}
    $report | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $ArtifactDirectory 'scenario.json') -Encoding UTF8;$report
}finally{if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)};$process.Dispose()}
