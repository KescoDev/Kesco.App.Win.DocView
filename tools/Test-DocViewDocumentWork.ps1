<#
.SYNOPSIS
Checks single-document lookup, placements and add-to-work through scoped WPF UIA.
.DESCRIPTION
Uses --demo, never writes SQL. Captures checkpoints outside Git. Covers invalid
lookup, cancel, captured document, child folder creation, duplicate prevention,
owner refresh and close with an open child. Requires an interactive Windows session.
#>
[CmdletBinding()]
param([string]$ArtifactDirectory=(Join-Path $env:TEMP ('docview-work-ui-'+[guid]::NewGuid().ToString('N'))))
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

    return $Root.FindFirst([Windows.Automation.TreeScope]::Descendants,
        [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))
}
function Act([string]$Action,[string]$Id,[long]$Handle=$script:mainHandle,[string]$Text=''){
    if($Action -eq 'invoke' -and (Invoke-DocViewScenarioCommand $root $Id $process.Id)){return}

    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action $Action -ProcessId $process.Id -WindowHandle $Handle -AutomationId $Id -Text $Text
}
function Open-Work([string]$Command='Archive.WorkPlaces'){
    Wait-For {(Find-Control $root $Command).Current.IsEnabled} 'Work command unavailable'
    Act 'invoke' $Command
    Wait-For {$null -ne (Find-Control $root 'DocumentWork.Window')} 'Work window missing'
    $script:dialog=Find-Control $root 'DocumentWork.Window'
    $script:workHandle=[long]$dialog.Current.NativeWindowHandle
}
function Lookup([string]$Code,[string]$Expected){
    Act 'set-text' 'DocumentWork.Code' $workHandle $Code
    Act 'invoke' 'DocumentWork.Load' $workHandle
    Wait-For {(Find-Control $dialog 'DocumentWork.Status').Current.Name -eq $Expected} "Lookup failed: $Code"
}
function Close-Work{
    Act 'invoke' 'DocumentWork.Close' $workHandle
    Wait-For {$null -eq (Find-Control $root 'DocumentWork.Window')} 'Work window did not close'
}
function Screenshot([string]$Name,[long]$Handle){
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $Handle -OutputPath (Join-Path $ArtifactDirectory $Name)
}
try{
    Wait-For {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'Main window missing'
    $script:mainHandle=[long]$process.MainWindowHandle
    $root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$mainHandle)
    Wait-For {(Find-Control $root 'Archive.Status').Current.Name -eq 'Документы 1–100'} 'Archive missing'
    if((Find-Control $root 'Archive.WorkPlaces').Current.IsEnabled){throw 'Unselected document actionable'}
    Act 'select' 'Document.1'
    Open-Work
    Lookup '0' 'Введите положительный код документа.'
    Lookup '9999' 'Документ не найден или недоступен.'
    if((Find-Control $dialog 'DocumentWork.Add').Current.IsEnabled){throw 'Unknown document actionable'}
    Lookup '2001' 'Документ ещё не находится в работе.'
    Close-Work
    Open-Work
    Lookup '2001' 'Документ ещё не находится в работе.'
    $checks.Add('invalid-unknown-and-cancel-do-not-write')
    Act 'select' 'MoveTarget.1.11' $workHandle
    Act 'select' 'Folder.1.10'
    if((Find-Control $root 'Archive.Refresh').Current.IsEnabled){throw 'Refresh overlaps editor'}
    Act 'invoke' 'DocumentWork.CreateFolder' $workHandle
    Wait-For {$null -ne (Find-Control $dialog 'FolderCreate.Window')} 'Child folder editor missing'
    $child=Find-Control $dialog 'FolderCreate.Window';$childHandle=[long]$child.Current.NativeWindowHandle
    Act 'set-text' 'FolderCreate.Name' $childHandle 'Для нового документа'
    Act 'invoke' 'FolderCreate.Save' $childHandle
    Wait-For {$null -eq (Find-Control $dialog 'FolderCreate.Window') -and (Find-Control $dialog 'DocumentWork.Add').Current.IsEnabled} 'Created target not ready'
    Screenshot 'before-add.png' $workHandle
    Act 'invoke' 'DocumentWork.Add' $workHandle
    Wait-For {(Find-Control $dialog 'DocumentWork.Status').Current.Name -eq 'Документ добавлен в работу.'} 'Add failed'
    if((Find-Control $dialog 'DocumentWork.Add').Current.IsEnabled){throw 'Duplicate add enabled'}
    Screenshot 'added.png' $workHandle
    Lookup '2001' 'Документ уже находится в работе.'
    $checks.Add('captured-document-create-child-add-and-duplicate-prevention')
    Close-Work
    Wait-For {(Find-Control $root 'Archive.Refresh').Current.IsEnabled} 'Owner refresh failed'
    # The new destination is a child of the previously empty, collapsed folder.
    ([Windows.Automation.ExpandCollapsePattern](Find-Control $root 'Folder.1.11').GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern)).Expand()
    Wait-For {$null -ne (Find-Control $root 'Folder.1.12')} 'Refreshed child folder missing'
    Act 'select' 'Folder.1.12'
    Wait-For {$null -ne (Find-Control $root 'Document.251')} 'Added membership absent from owner grid'
    Act 'select' 'Document.251'
    Open-Work 'Archive.WorkPlaces'
    Wait-For {(Find-Control $dialog 'DocumentWork.Status').Current.Name -eq 'Документ уже находится в работе.'} 'Selected document lookup failed'
    $locations=Find-Control $dialog 'DocumentWork.Locations'
    $items=$locations.FindAll([Windows.Automation.TreeScope]::Children,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::ListItem))
    if($items.Count -ne 1 -or $items[0].Current.Name -notlike '*Для нового документа*'){throw 'Incorrect placement display'}
    Screenshot 'placements.png' $workHandle
    $checks.Add('owner-refresh-grid-and-selected-document-placements')
    Act 'select' 'MoveTarget.1.0' $workHandle
    Act 'invoke' 'DocumentWork.CreateFolder' $workHandle
    Wait-For {$null -ne (Find-Control $dialog 'FolderCreate.Window')} 'Final child missing'
    Act 'close' ''
    if(-not $process.WaitForExit(10000) -or $process.ExitCode -ne 0){throw 'Owner shutdown failed'}
    $checks.Add('owner-close-drains-work-window-and-child')
    New-Item -ItemType Directory -Path $ArtifactDirectory -Force | Out-Null
    $report=[pscustomobject]@{Scenario='Synthetic single-document work';Success=$true;Checks=$checks.ToArray();UnexpectedDialogs=@();Artifacts=$ArtifactDirectory}
    $report | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $ArtifactDirectory 'scenario.json') -Encoding UTF8
    $report
}finally{
    if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)}
    $process.Dispose()
}
