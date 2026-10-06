<#
.SYNOPSIS
Validates create-folder MVC workflow using scoped UIA and the in-memory simulator.
.DESCRIPTION
No SQL writes. Checks root/nested creation, validation, captured destination after
navigation, selection/expansion, refresh persistence, cancellation and owner close.
Artifacts stay outside Git. All actions use semantic UIA, without global keyboard/mouse input.
#>
[CmdletBinding()]
param([string]$ArtifactDirectory=(Join-Path $env:TEMP ('docview-create-ui-'+[guid]::NewGuid().ToString('N'))))
. "$PSScriptRoot\validation\combined\Resolve-ScenarioCommand.ps1"
$ErrorActionPreference='Stop'
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
$exe=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'))
$info=[Diagnostics.ProcessStartInfo]::new($exe,'--demo'); $info.UseShellExecute=$false
$process=[Diagnostics.Process]::Start($info)
$checks=[Collections.Generic.List[string]]::new()
function Wait-For([scriptblock]$Condition,[string]$Failure){
    $watch=[Diagnostics.Stopwatch]::StartNew()
    do{if(& $Condition){return};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt 20)
    throw $Failure
}
function Find-Control($Root,[string]$Id){
    $command=Get-DocViewScenarioCommand $Root $Id $process.Id;if($command){return $command}

    $condition=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id)
    return $Root.FindFirst([Windows.Automation.TreeScope]::Descendants,$condition)
}
function Find-Dialog{
    $condition=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,'FolderCreate.Window')
    return $root.FindFirst([Windows.Automation.TreeScope]::Children,$condition)
}
function Act([string]$Action,[string]$Id,[long]$Handle=0,[string]$Text=''){
    if($Action -eq 'invoke' -and (Invoke-DocViewScenarioCommand $root $Id $process.Id)){return}

    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action $Action -ProcessId $process.Id -WindowHandle $Handle -AutomationId $Id -Text $Text
}
function Open-Editor{
    Wait-For {(Find-Control $root 'Archive.CreateFolder').Current.IsEnabled} 'Create unavailable'
    Act 'invoke' 'Archive.CreateFolder'
    Wait-For {$null -ne (Find-Dialog)} 'Create dialog missing'
    return [long](Find-Dialog).Current.NativeWindowHandle
}
function Assert-Selected([string]$Id){
    $item=Find-Control $root $Id
    if($null -eq $item -or -not ([Windows.Automation.SelectionItemPattern]$item.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern)).Current.IsSelected){throw "New folder not selected: $Id"}
}
try{
    Wait-For {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'Main window missing'
    $root=[Windows.Automation.AutomationElement]::FromHandle($process.MainWindowHandle)
    Wait-For {(Find-Control $root 'Archive.Status').Current.Name -eq 'Документы 1–100'} 'Archive missing'
    $handle=Open-Editor; $dialog=Find-Dialog
    Act 'set-text' 'FolderCreate.Name' $handle '  '
    Act 'invoke' 'FolderCreate.Save' $handle
    Wait-For {(Find-Control $dialog 'FolderCreate.Status').Current.Name -eq 'Введите название папки.'} 'Blank name accepted'
    Act 'set-text' 'FolderCreate.Name' $handle ('я'*51)
    Act 'invoke' 'FolderCreate.Save' $handle
    Wait-For {(Find-Control $dialog 'FolderCreate.Status').Current.Name -like '*50*'} 'Long name silently truncated'
    $checks.Add('blank-and-oversize-input-correctable')
    if((Find-Control $root 'Archive.Refresh').Current.IsEnabled -or (Find-Control $root 'Archive.CreateFolder').Current.IsEnabled){throw 'Overlapping editor or refresh enabled'}
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory 'validation.png')
    Act 'set-text' 'FolderCreate.Name' $handle '  Новая папка  '
    Act 'invoke' 'FolderCreate.Save' $handle
    Wait-For {$null -eq (Find-Dialog) -and $null -ne (Find-Control $root 'Folder.1.12')} 'Root child missing'
    Wait-For {(Find-Control $root 'Archive.Status').Current.Name -eq 'В папке нет документов.'} 'Old documents retained'
    Assert-Selected 'Folder.1.12'
    $checks.Add('root-creation-selects-empty-child')
    $handle=Open-Editor
    Act 'select' 'Folder.1.10'
    # Default name must create, even when it matches its parent; selection must not redirect the write.
    Act 'invoke' 'FolderCreate.Save' $handle
    Wait-For {$null -eq (Find-Dialog) -and $null -ne (Find-Control $root 'Folder.1.13')} 'Nested child missing or collapsed'
    $parent=Find-Control $root 'Folder.1.12'
    if($null -eq (Find-Control $parent 'Folder.1.13')){throw 'Created under wrong parent'}
    Assert-Selected 'Folder.1.13'
    $checks.Add('captured-parent-default-name-expanded-and-selected')
    Act 'invoke' 'Archive.Refresh'
    Wait-For {(Find-Control $root 'Archive.Refresh').Current.IsEnabled -and $null -ne (Find-Control $root 'Folder.1.13')} 'Refresh lost new folder or expansion'
    Assert-Selected 'Folder.1.13'
    $checks.Add('refresh-retains-folder-and-selection')
    $handle=Open-Editor
    Act 'set-text' 'FolderCreate.Name' $handle 'Не создавать'
    Act 'invoke' 'FolderCreate.Cancel' $handle
    Wait-For {$null -eq (Find-Dialog)} 'Cancel did not close'
    if($null -ne (Find-Control $root 'Folder.1.14')){throw 'Cancel created a folder'}
    $checks.Add('cancel-does-not-create')
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -OutputPath (Join-Path $ArtifactDirectory 'created.png')
    $null=Open-Editor
    Act 'close' ''
    if(-not $process.WaitForExit(10000)){throw 'Shutdown timed out'}
    if($process.ExitCode -ne 0){throw 'Application exit failed'}
    $checks.Add('owner-close-with-open-editor')
    New-Item -ItemType Directory -Path $ArtifactDirectory -Force | Out-Null
    $report=[pscustomobject]@{Scenario='Synthetic folder creation';Success=$true;Checks=$checks.ToArray();UnexpectedDialogs=@();Artifacts=$ArtifactDirectory}
    $report | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $ArtifactDirectory 'scenario.json') -Encoding UTF8
    $report
}finally{
    if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)}
    $process.Dispose()
}
