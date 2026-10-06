<#
.SYNOPSIS
Checks explicit work-subtree deletion with scoped UIA and the in-memory simulator.
.DESCRIPTION
Only owned synthetic windows are used. Checks root restrictions, No/Cancel, a captured
target while navigating, child/grandchild removal, archive preservation, refresh and close.
No SQL writes or file deletion; artifacts stay outside Git.
#>
[CmdletBinding()]
param([string]$ArtifactDirectory=(Join-Path $env:TEMP ('docview-delete-ui-'+[guid]::NewGuid().ToString('N'))))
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

    return $Root.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))
}
function Find-Dialog([string]$Id='FolderDelete.Window'){
    return $root.FindFirst([Windows.Automation.TreeScope]::Children,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))
}
function Act([string]$Action,[string]$Id,[long]$Handle=0){
    if($Action -eq 'invoke' -and (Invoke-DocViewScenarioCommand $root $Id $process.Id)){return}

    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action $Action -ProcessId $process.Id -WindowHandle $Handle -AutomationId $Id
}
function Open-Delete{
    Wait-For {(Find-Control $root 'Archive.DeleteFolder').Current.IsEnabled} 'Delete unavailable'
    Act 'invoke' 'Archive.DeleteFolder'
    Wait-For {$null -ne (Find-Dialog)} 'Confirmation missing'
    return [long](Find-Dialog).Current.NativeWindowHandle
}
function Create-Child([string]$Id){
    Wait-For {(Find-Control $root 'Archive.CreateFolder').Current.IsEnabled} 'Create unavailable'
    Act 'invoke' 'Archive.CreateFolder'
    Wait-For {$null -ne (Find-Dialog 'FolderCreate.Window')} 'Create window missing'
    Act 'invoke' 'FolderCreate.Save' ([long](Find-Dialog 'FolderCreate.Window').Current.NativeWindowHandle)
    Wait-For {$null -eq (Find-Dialog 'FolderCreate.Window') -and $null -ne (Find-Control $root $Id)} 'Created child missing'
}
try{
    Wait-For {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'Main window missing'
    $root=[Windows.Automation.AutomationElement]::FromHandle($process.MainWindowHandle)
    Wait-For {(Find-Control $root 'Archive.Status').Current.Name -eq 'Документы 1–100'} 'Archive missing'
    if((Find-Control $root 'Archive.DeleteFolder').Current.IsEnabled){throw 'Root deletion enabled'}
    $checks.Add('root-protected')
    Act 'select' 'Folder.1.10'
    foreach($button in @('Decline','Cancel')){
        $handle=Open-Delete
        Act 'invoke' ('FolderDelete.'+$button) $handle
        Wait-For {$null -eq (Find-Dialog)} 'No/Cancel did not close'
        if($null -eq (Find-Control $root 'Folder.1.10')){throw 'Unconfirmed deletion occurred'}
    }
    $checks.Add('no-and-cancel-preserve-folder')
    Create-Child 'Folder.1.12'; Create-Child 'Folder.1.13'
    Act 'select' 'Folder.1.10'
    $handle=Open-Delete; $dialog=Find-Dialog
    if((Find-Control $dialog 'FolderDelete.Message').Current.Name -notlike '*Договоры*'){throw 'Wrong target described'}
    if((Find-Control $root 'Archive.Refresh').Current.IsEnabled){throw 'Refresh allowed during confirmation'}
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory 'confirmation.png')
    Act 'select' 'Folder.1.11'
    Act 'invoke' 'FolderDelete.Confirm' $handle
    Wait-For {$null -eq (Find-Dialog) -and (Find-Control $root 'Archive.Refresh').Current.IsEnabled} 'Deletion/reload unfinished'
    if($null -ne (Find-Control $root 'Folder.1.10') -or $null -ne (Find-Control $root 'Folder.1.12') -or $null -ne (Find-Control $root 'Folder.1.13')){throw 'Subtree remains visible'}
    $remaining=Find-Control $root 'Folder.1.11'
    if(-not ([Windows.Automation.SelectionItemPattern]$remaining.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern)).Current.IsSelected){throw 'Unrelated selection lost'}
    $checks.Add('captured-subtree-removed-unrelated-selection-retained')
    Act 'select' 'Folder.1.0'
    Wait-For {(Find-Control $root 'Archive.Status').Current.Name -eq 'Документы 1–100'} 'Archive documents were deleted'
    Act 'invoke' 'Archive.NextPage'
    Wait-For {(Find-Control $root 'Archive.Status').Current.Name -eq 'Документы 101–125'} 'Archive tail lost'
    $checks.Add('all-125-archive-documents-preserved')
    Act 'invoke' 'Archive.Refresh'
    Wait-For {(Find-Control $root 'Archive.Refresh').Current.IsEnabled} 'Refresh unfinished'
    if($null -ne (Find-Control $root 'Folder.1.10')){throw 'Deleted folder returned'}
    $checks.Add('refresh-preserves-deletion')
    Act 'select' 'Folder.1.11'; $handle=Open-Delete
    Act 'invoke' 'FolderDelete.Confirm' $handle
    Wait-For {$null -eq (Find-Dialog) -and (Find-Control $root 'Archive.Status').Current.Name -eq 'Документы 1–100'} 'Parent not selected after deletion'
    $checks.Add('deleted-selection-falls-back-to-parent')
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -OutputPath (Join-Path $ArtifactDirectory 'deleted.png')
    Create-Child 'Folder.1.14'; $null=Open-Delete
    Act 'close' ''
    if(-not $process.WaitForExit(10000) -or $process.ExitCode -ne 0){throw 'Owner shutdown failed'}
    $checks.Add('owner-close-with-confirmation')
    New-Item -ItemType Directory -Path $ArtifactDirectory -Force | Out-Null
    $report=[pscustomobject]@{Scenario='Synthetic folder subtree deletion';Success=$true;Checks=$checks.ToArray();UnexpectedDialogs=@();Artifacts=$ArtifactDirectory}
    $report | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $ArtifactDirectory 'scenario.json') -Encoding UTF8
    $report
}finally{
    if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)}
    $process.Dispose()
}
