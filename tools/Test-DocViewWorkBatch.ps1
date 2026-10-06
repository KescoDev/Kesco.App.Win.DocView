<#
.SYNOPSIS
Checks queued batch placements/end-work with scoped UIA on --demo; never writes SQL.
.DESCRIPTION
Captures multiple rows, copies/moves memberships, preserves navigation context,
checks cancellation, archive retention, explicit read choice and child shutdown.
Screenshots/JSON stay outside Git. All UIA elements belong to the launched process.
#>
[CmdletBinding()]
param([string]$ArtifactDirectory=(Join-Path $env:TEMP ('docview-batch-ui-'+[guid]::NewGuid().ToString('N'))))
. "$PSScriptRoot\validation\combined\Resolve-ScenarioCommand.ps1"
$ErrorActionPreference='Stop'
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
$exe=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'))
$info=[Diagnostics.ProcessStartInfo]::new($exe,'--demo');$info.UseShellExecute=$false
$process=[Diagnostics.Process]::Start($info);$checks=[Collections.Generic.List[string]]::new()
function Wait-For([scriptblock]$Condition,[string]$Failure){
    $watch=[Diagnostics.Stopwatch]::StartNew()
    do{if(& $Condition){return};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt 20)
    throw $Failure
}
function Find-Control($Root,[string]$Id){
    $command=Get-DocViewScenarioCommand $Root $Id $process.Id;if($command){return $command}

    return $Root.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))
}
function Act([string]$Action,[string]$Id,[long]$Handle=$script:mainHandle,[string]$Text=''){
    if($Action -eq 'invoke' -and (Invoke-DocViewScenarioCommand $root $Id $process.Id)){return}

    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action $Action -ProcessId $process.Id -WindowHandle $Handle -AutomationId $Id -Text $Text
}
function Set-Check([string]$Id,[Windows.Automation.ToggleState]$State){
    $element=Find-Control $dialog $Id
    $pattern=[Windows.Automation.TogglePattern]$element.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern)
    for($i=0;$i -lt 3 -and $pattern.Current.ToggleState -ne $State;$i++){$pattern.Toggle()}
    if($pattern.Current.ToggleState -ne $State){throw "Checkbox state failed: $Id"}
}
function Select-Rows([string[]]$Ids){
    Act 'select' $Ids[0]
    foreach($id in ($Ids | Select-Object -Skip 1)){
        $row=Find-Control $root $id
        ([Windows.Automation.SelectionItemPattern]$row.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern)).AddToSelection()
    }
}
function Open-Batch([string]$Command='Archive.EditWork'){
    Wait-For {(Find-Control $root $Command).Current.IsEnabled} 'Batch command disabled'
    Act 'invoke' $Command
    Wait-For {$null -ne (Find-Control $root 'WorkBatch.Window')} 'Batch window missing'
    $script:dialog=Find-Control $root 'WorkBatch.Window';$script:handle=[long]$dialog.Current.NativeWindowHandle
    Wait-For {(Find-Control $dialog 'WorkBatch.Apply').Current.IsEnabled} 'Batch not ready'
}
function Close-Batch{
    Act 'invoke' 'WorkBatch.Cancel' $handle
    Wait-For {$null -eq (Find-Control $root 'WorkBatch.Window') -and (Find-Control $root 'Archive.Refresh').Current.IsEnabled} 'Batch close/owner refresh failed'
}
function Apply-Batch([string]$Expected){
    Act 'invoke' 'WorkBatch.Apply' $handle
    try { Wait-For {(Find-Control $dialog 'WorkBatch.Status').Current.Name -eq $Expected} "Incorrect batch result; expected: $Expected" }
    catch { Screenshot 'unexpected-result.png'; throw }
    if((Find-Control $dialog 'WorkBatch.Apply').Current.IsEnabled){throw 'Duplicate write enabled'}
}
function Screenshot([string]$Name){
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory $Name)
}
try{
    Wait-For {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'Main window missing'
    $script:mainHandle=[long]$process.MainWindowHandle;$root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$mainHandle)
    Wait-For {(Find-Control $root 'Archive.Status').Current.Name -eq 'Документы 1–100'} 'Archive missing'
    Select-Rows @('Document.1','Document.2');Open-Batch
    Set-Check 'WorkChoice.1.11' On
    Set-Check 'WorkChoice.1.0' Off
    Act 'select' 'Folder.1.10'
    Screenshot 'move-confirmation.png'
    Apply-Batch 'Готово. Добавлено: 2; удалено из работы: 2; прочитано документов: 0.'
    Screenshot 'moved.png';Close-Batch
    $checks.Add('multi-selection-captured-move-preserves-other-folder')
    Act 'select' 'Folder.1.11'
    Wait-For {$null -ne (Find-Control $root 'Document.251') -and $null -ne (Find-Control $root 'Document.252')} 'Moved rows missing'
    Select-Rows @('Document.251','Document.252');Open-Batch 'Archive.EndWork'
    Screenshot 'end-confirmation.png';Close-Batch
    if($null -eq (Find-Control $root 'Document.251')){throw 'Cancel removed membership'}
    Open-Batch 'Archive.EndWork'
    Apply-Batch 'Готово. Добавлено: 0; удалено из работы: 4; прочитано документов: 0.'
    Close-Batch
    Wait-For {(Find-Control $root 'Archive.Status').Current.Name -eq 'В папке нет документов.'} 'End-work left source memberships'
    $checks.Add('end-work-cancel-and-all-folders-removal-without-read')
    Act 'select' 'Folder.1.0';Wait-For {$null -ne (Find-Control $root 'Document.3')} 'Remaining work document missing'
    Act 'select' 'Document.3';Act 'invoke' 'Archive.WorkPlaces'
    Wait-For {$null -ne (Find-Control $root 'DocumentWork.Window')} 'Lookup window missing'
    $lookup=Find-Control $root 'DocumentWork.Window';$lookupHandle=[long]$lookup.Current.NativeWindowHandle
    Act 'set-text' 'DocumentWork.Code' $lookupHandle '1001';Act 'invoke' 'DocumentWork.Load' $lookupHandle
    Wait-For {(Find-Control $lookup 'DocumentWork.Status').Current.Name -eq 'Документ ещё не находится в работе.'} 'Archive document lost after end-work'
    Act 'select' 'MoveTarget.1.0' $lookupHandle;Act 'invoke' 'DocumentWork.Add' $lookupHandle
    Wait-For {(Find-Control $lookup 'DocumentWork.Status').Current.Name -eq 'Документ добавлен в работу.'} 'Re-entry failed'
    Act 'invoke' 'DocumentWork.Close' $lookupHandle
    Wait-For {$null -eq (Find-Control $root 'DocumentWork.Window') -and (Find-Control $root 'Archive.Refresh').Current.IsEnabled} 'Lookup close failed'
    Act 'select' 'Folder.1.0'
    Wait-For {$null -ne (Find-Control $root 'Document.253')} 'Root re-entry missing'
    Select-Rows @('Document.253');Open-Batch 'Archive.EndWork'
    if((Find-Control $dialog 'WorkBatch.Status').Current.Name -notlike '*Непрочитанных: 1.*'){throw 'Keep choice unexpectedly read messages'}
    Set-Check 'WorkBatch.ReadMessages' On
    Apply-Batch 'Готово. Добавлено: 0; удалено из работы: 1; прочитано документов: 1.'
    Screenshot 'end-read.png';Close-Batch
    $checks.Add('archive-preserved-reenter-and-explicit-message-read')
    Wait-For {$null -ne (Find-Control $root 'Document.3')} 'Remaining archive rows missing'
    Select-Rows @('Document.3');Open-Batch
    Act 'select' 'Row.WorkChoice.1.11' $handle
    Act 'invoke' 'WorkBatch.CreateFolder' $handle
    Wait-For {$null -ne (Find-Control $dialog 'FolderCreate.Window')} 'Child editor missing'
    Act 'close' ''
    if(-not $process.WaitForExit(10000) -or $process.ExitCode -ne 0){throw 'Owner/queue/child shutdown failed'}
    $checks.Add('owner-close-drains-event-queue-and-child')
    $report=[pscustomobject]@{Scenario='Synthetic batch work';Success=$true;Checks=$checks.ToArray();UnexpectedDialogs=@();Artifacts=$ArtifactDirectory}
    $report | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $ArtifactDirectory 'scenario.json') -Encoding UTF8
    $report
}finally{
    if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)};$process.Dispose()
}
