<#
.SYNOPSIS
Validates modeless folder rename using scoped UIA and the in-memory simulator.
.DESCRIPTION
Owns its launched process; no SQL writes. Checks root restrictions, empty input,
captured target while navigating, persistence across refresh, and dialog cancellation.
Screenshots/reports are external artifacts. Uses ValuePattern, not injected keyboard input.
#>
[CmdletBinding()]
param([string]$ArtifactDirectory=(Join-Path $env:TEMP ('docview-rename-ui-'+[guid]::NewGuid().ToString('N'))))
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
    $pidCondition=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$process.Id)
    $idCondition=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,'FolderRename.Window')
    $condition=[Windows.Automation.AndCondition]::new($pidCondition,$idCondition)
    # WPF exposes an owned modeless window as a child of its owner, not a desktop child.
    return $root.FindFirst([Windows.Automation.TreeScope]::Children,$condition)
}
function Act([string]$Action,[string]$Id,[long]$Handle=0,[string]$Text=''){
    if($Action -eq 'invoke' -and (Invoke-DocViewScenarioCommand $root $Id $process.Id)){return}

    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action $Action -ProcessId $process.Id -WindowHandle $Handle -AutomationId $Id -Text $Text
}
try{
    Wait-For {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'Main window missing'
    $root=[Windows.Automation.AutomationElement]::FromHandle($process.MainWindowHandle)
    Wait-For {(Find-Control $root 'Archive.Status').Current.Name -eq 'Документы 1–100'} 'Archive missing'
    if((Find-Control $root 'Archive.RenameFolder').Current.IsEnabled){throw 'Root rename enabled'}
    $checks.Add('root-cannot-be-renamed')
    Act 'select' 'Folder.1.10'
    Wait-For {(Find-Control $root 'Archive.RenameFolder').Current.IsEnabled} 'Own folder not editable'
    Act 'invoke' 'Archive.RenameFolder'
    Wait-For {$null -ne (Find-Dialog)} 'Rename dialog missing'
    $dialog=Find-Dialog; $handle=[long]$dialog.Current.NativeWindowHandle
    if(([Windows.Automation.ValuePattern](Find-Control $dialog 'FolderRename.Name').GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern)).Current.Value -ne 'Договоры'){throw 'Displayed counters leaked into editable name'}
    Act 'set-text' 'FolderRename.Name' $handle '  '
    Act 'invoke' 'FolderRename.Save' $handle
    Wait-For {(Find-Control $dialog 'FolderRename.Status').Current.Name -eq 'Введите название папки.'} 'Blank name accepted'
    $checks.Add('blank-name-validation')
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory 'validation.png')
    if((Find-Control $root 'Archive.Refresh').Current.IsEnabled){throw 'Refresh can race dialog target snapshot'}
    Act 'select' 'Folder.1.11'
    Act 'set-text' 'FolderRename.Name' $handle '  Проверка переименования  '
    Act 'invoke' 'FolderRename.Save' $handle
    Wait-For {$null -eq (Find-Dialog)} 'Save did not close dialog'
    Wait-For {(Find-Control $root 'Folder.1.10').Current.Name -eq 'Проверка переименования (42/125)'} 'Wrong folder renamed'
    if((Find-Control $root 'Folder.1.11').Current.Name -ne 'Пустая папка (0)'){throw 'New selection was renamed instead of captured folder'}
    $checks.Add('captured-target-preserved-while-navigating')
    Act 'invoke' 'Archive.Refresh'
    Wait-For {(Find-Control $root 'Folder.1.10').Current.Name -eq 'Проверка переименования (42/125)'} 'Rename lost on refresh'
    Wait-For {(Find-Control $root 'Archive.Refresh').Current.IsEnabled} 'Refresh did not finish'
    $checks.Add('rename-retained-after-refresh')
    Act 'select' 'Folder.1.10'
    Wait-For {(Find-Control $root 'Archive.RenameFolder').Current.IsEnabled} 'Editor unavailable'
    Act 'invoke' 'Archive.RenameFolder'
    Wait-For {$null -ne (Find-Dialog)} 'Second dialog missing'
    $dialog=Find-Dialog; $handle=[long]$dialog.Current.NativeWindowHandle
    Act 'set-text' 'FolderRename.Name' $handle 'Не сохранять'
    Act 'invoke' 'FolderRename.Cancel' $handle
    Wait-For {$null -eq (Find-Dialog)} 'Cancel did not close'
    if((Find-Control $root 'Folder.1.10').Current.Name -ne 'Проверка переименования (42/125)'){throw 'Cancel wrote name'}
    $checks.Add('cancel-does-not-write')
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -OutputPath (Join-Path $ArtifactDirectory 'renamed.png')
    # Regression: synchronously completed disposal must not call Close reentrantly from WPF Closing.
    Act 'invoke' 'Archive.RenameFolder'
    Wait-For {$null -ne (Find-Dialog)} 'Shutdown editor missing'
    Act 'close' ''
    if(-not $process.WaitForExit(10000)){throw 'Shutdown timed out'}
    if($process.ExitCode -ne 0){throw 'Application exit failed'}
    $checks.Add('owner-shutdown-with-open-editor')
    New-Item -ItemType Directory -Path $ArtifactDirectory -Force | Out-Null
    $report=[pscustomobject]@{Scenario='Synthetic folder rename';Success=$true;Checks=$checks.ToArray();UnexpectedDialogs=@();Artifacts=$ArtifactDirectory}
    $report | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $ArtifactDirectory 'scenario.json') -Encoding UTF8
    $report
}finally{
    if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)}
    $process.Dispose()
}
