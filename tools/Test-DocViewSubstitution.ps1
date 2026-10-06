<#
.SYNOPSIS
Checks substitution work permissions and owner isolation in WPF using --demo-substitution and scoped UIA.
.DESCRIPTION
Checks own-only folder administration and substituted all-placement restoration,
redo, menu/button availability and clearing. No SQL. Artifacts remain outside Git.
#>
[CmdletBinding()]
param([string]$ArtifactDirectory=(Join-Path $env:TEMP ('docview-substitution-ui-'+[guid]::NewGuid().ToString('N'))),[switch]$NativeKeys)
. "$PSScriptRoot\validation\combined\Resolve-ScenarioCommand.ps1"
$ErrorActionPreference='Stop';Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
$exe=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'))
$info=[Diagnostics.ProcessStartInfo]::new($exe,'--demo-substitution');$info.UseShellExecute=$false
$process=[Diagnostics.Process]::Start($info);$checks=[Collections.Generic.List[string]]::new()
function Wait-For([scriptblock]$Condition,[string]$Failure){
    $watch=[Diagnostics.Stopwatch]::StartNew()
    do{if(& $Condition){return};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt 20)
    throw $Failure
}
function Find-Control($Root,[string]$Id){
    $command=Get-DocViewScenarioCommand $Root $Id $process.Id;if($command){return $command}
return $Root.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))}
function Act([string]$Action,[string]$Id,[long]$Handle=$script:mainHandle){
    if($Action -eq 'invoke' -and (Invoke-DocViewScenarioCommand $root $Id $process.Id)){return}
$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action $Action -ProcessId $process.Id -WindowHandle $Handle -AutomationId $Id}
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
    $opposite=if($Forward){'Archive.UndoWork'}else{'Archive.RedoWork'};Wait-For {(Find-Control $root $opposite).Current.IsEnabled -and (Find-Control $root 'Archive.Refresh').Current.IsEnabled} 'History completion/refresh unavailable'
}
function Screenshot([string]$Name){$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $mainHandle -OutputPath (Join-Path $ArtifactDirectory $Name)}
try{
    Wait-For {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'Main missing'
    $script:mainHandle=[long]$process.MainWindowHandle;$root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$mainHandle)
    Wait-For {(Find-Control $root 'Archive.Status').Current.Name -eq 'Документы 1–100'} 'Archive missing'
    Act 'select' 'Folder.2.0'
    Wait-For {$null -ne (Find-Control $root 'Document.100001')} 'Substitution list missing'
    foreach($id in @('Archive.CreateFolder','Archive.RenameFolder','Archive.DeleteFolder','Archive.MoveFolder')){
        if((Find-Control $root $id).Current.IsEnabled){throw "Substitution administers folders: $id"}
    }
    Select-Rows @('Document.100001');Wait-For {(Find-Control $root 'Archive.WorkPlaces').Current.IsEnabled} 'Work places disabled'
    Act 'invoke' 'Archive.WorkPlaces'
    Wait-For {$null -ne (Find-Control $root 'DocumentWork.Window')} 'Work dialog missing'
    $single=Find-Control $root 'DocumentWork.Window';$singleHandle=[long]$single.Current.NativeWindowHandle
    Wait-For {$null -ne (Find-Control $single 'MoveTarget.2.1010')} 'Dialog captured wrong employee'
    Act 'select' 'MoveTarget.2.1010' $singleHandle
    if((Find-Control $single 'DocumentWork.CreateFolder').Current.IsEnabled){throw 'Child create allowed for substitute'}
    Act 'invoke' 'DocumentWork.Close' $singleHandle
    Wait-For {$null -eq (Find-Control $root 'DocumentWork.Window')} 'Work dialog not closed'
    Open-Batch 'Archive.EditWork'
    ([Windows.Automation.TogglePattern](Find-Control $dialog 'WorkChoice.2.1011').GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern)).Toggle()
    if((Find-Control $dialog 'WorkBatch.CreateFolder').Current.IsEnabled){throw 'Batch create allowed for substitute'}
    Commit-Batch 'Готово. Добавлено: 1; удалено из работы: 0; прочитано документов: 0.'
    Act 'select' 'Folder.2.1011';Wait-For {$null -ne (Find-Control $root 'Document.100251')} 'Substitute placement absent'
    Screenshot 'substitution-placement.png';$checks.Add('separate-folder-and-work-permissions-single-and-batch-context')
    Select-Rows @('Document.100251');Open-Batch 'Archive.EndWork'
    Commit-Batch 'Готово. Добавлено: 0; удалено из работы: 3; прочитано документов: 0.'
    Wait-For {(Find-Control $root 'Archive.Status').Current.Name -eq 'В папке нет документов.'} 'End-work did not remove placements'
    Replay $false
    Wait-For {$null -ne (Find-Control $root 'Document.100254')} 'Undo lost substitute context'
    Screenshot 'substitution-undo.png'
    Act 'select' 'Folder.2.0';Wait-For {$null -ne (Find-Control $root 'Document.100002')} 'Substitute root missing'
    Wait-For {$null -ne (Find-Control $root 'Document.100252')} 'Undo did not restore substitute root'
    Act 'select' 'Folder.1.0';Wait-For {$null -ne (Find-Control $root 'Document.1')} 'Own work altered'
    if(-not (Find-Control $root 'Archive.CreateFolder').Current.IsEnabled){throw 'Own folder administration lost'}
    Screenshot 'own-work-preserved.png';$checks.Add('end-work-all-placement-undo-and-independent-own-work')
    Act 'close' '';if(-not $process.WaitForExit(10000) -or $process.ExitCode -ne 0){throw 'Queue shutdown failed'}
    $report=[pscustomobject]@{Scenario='Substitution permissions';Success=$true;Checks=$checks.ToArray();UnexpectedDialogs=@();Artifacts=$ArtifactDirectory}
    $report | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $ArtifactDirectory 'scenario.json') -Encoding UTF8;$report
}finally{if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)};$process.Dispose()}