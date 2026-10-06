<#
.SYNOPSIS
Checks own-folder move/order through the destination dialog and optional real mouse drag.
.DESCRIPTION
Owns one Release --demo process. UIA is the primary path; -NativeDrag additionally
uses verified on-screen header coordinates and CTRL input, requiring foreground.
No SQL writes. Screenshots and scenario reports remain outside Git.
#>
[CmdletBinding()]
param([switch]$NativeDrag,[string]$ArtifactDirectory=(Join-Path $env:TEMP ('docview-move-ui-'+[guid]::NewGuid().ToString('N'))))
. "$PSScriptRoot\validation\combined\Resolve-ScenarioCommand.ps1"
$ErrorActionPreference='Stop'
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
$exe=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'))
$info=[Diagnostics.ProcessStartInfo]::new($exe,'--demo');$info.UseShellExecute=$false
$process=[Diagnostics.Process]::Start($info)
$checks=[Collections.Generic.List[string]]::new()
function Wait-For([scriptblock]$Condition,[string]$Failure){
    $watch=[Diagnostics.Stopwatch]::StartNew()
    do{if(&$Condition){return};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt 20)
    throw $Failure
}
function Find-Control($Root,[string]$Id){
    $command=Get-DocViewScenarioCommand $Root $Id $process.Id;if($command){return $command}

    return $Root.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))
}
function Dialog([string]$Id='FolderMove.Window'){
    return $root.FindFirst([Windows.Automation.TreeScope]::Children,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))
}
function Act([string]$Action,[string]$Id,[long]$Handle=0){
    if($Action -eq 'invoke' -and (Invoke-DocViewScenarioCommand $root $Id $process.Id)){return}

    if($Handle -eq 0){$Handle=[long]$root.Current.NativeWindowHandle}
    try{$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action $Action -ProcessId $process.Id -WindowHandle $Handle -AutomationId $Id}
    catch{throw "Action $Action on $Id failed: $_"}
}
function Ready {Wait-For {(Find-Control $root 'Archive.Refresh').Current.IsEnabled} 'Workspace did not settle'}
function Open-Move{
    Wait-For {(Find-Control $root 'Archive.MoveFolder').Current.IsEnabled} 'Move unavailable'
    Act invoke Archive.MoveFolder
    Wait-For {$null -ne (Dialog)} 'Move dialog missing'
    return [long](Dialog).Current.NativeWindowHandle
}
function Parent-Id([string]$Id){
    $node=Find-Control $root $Id
    if($null -eq $node){return ''}
    $walker=[Windows.Automation.TreeWalker]::ControlViewWalker
    $parent=$walker.GetParent($node)
    while($null -ne $parent){
        if($parent.Current.ControlType -eq [Windows.Automation.ControlType]::TreeItem){return $parent.Current.AutomationId}
        $parent=$walker.GetParent($parent)
    }
    return ''
}
function Submit([long]$Handle,[string]$Target,[switch]$Before){
    Act select $Target $Handle
    if($Before){Act select FolderMove.Before $Handle}
    Act invoke FolderMove.Confirm $Handle
    Wait-For {$null -eq (Dialog)} 'Move dialog did not close'
    Ready
}
function Native-Move([string]$Source,[string]$Target,[switch]$Before){
    Act select $Source;Ready
    $start=(Find-Control $root $Source).Current.BoundingRectangle
    $end=(Find-Control $root $Target).Current.BoundingRectangle
    $bounds=$root.Current.BoundingRectangle
    # TreeItem bounds include expanded children: top+10 deliberately targets the header, never its subtree center.
    $dragRequest=@{Action='drag';ProcessId=$process.Id;WindowHandle=[long]$root.Current.NativeWindowHandle;X=[int]($start.Left+55-$bounds.Left);Y=[int]($start.Top+10-$bounds.Top);EndX=[int]($end.Left+55-$bounds.Left);EndY=[int]($end.Top+10-$bounds.Top)}
    if($Before){$dragRequest.Key='CTRL'}
    Write-Verbose ('Coordinate fallback: '+$Source+' -> '+$Target+'; CTRL='+[bool]$Before)
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" @dragRequest
}
try{
    Wait-For {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'Main window missing'
    $root=[Windows.Automation.AutomationElement]::FromHandle($process.MainWindowHandle)
    Ready
    if((Find-Control $root 'Archive.MoveFolder').Current.IsEnabled){throw 'Root move enabled'}
    $checks.Add('root-protected')
    Act select Folder.1.10
    $handle=Open-Move
    if($null -ne (Find-Control (Dialog) 'MoveTarget.1.10')){throw 'Source offered as destination'}
    Act select MoveTarget.1.0 $handle;Act select FolderMove.Before $handle
    if((Find-Control (Dialog) 'FolderMove.Confirm').Current.IsEnabled){throw 'Before-root move allowed'}
    Act invoke FolderMove.Cancel $handle
    Wait-For {$null -eq (Dialog)} 'Cancel did not close';Ready
    if((Parent-Id Folder.1.10) -ne 'Folder.1.0'){throw 'Cancel changed hierarchy'}
    $checks.Add('invalid-target-and-cancel-no-write')
    # Create a descendant, then move its parent while selection is on an unrelated folder.
    Act invoke Archive.CreateFolder
    Wait-For {$null -ne (Dialog 'FolderCreate.Window')} 'Create window missing'
    Act invoke FolderCreate.Save ([long](Dialog 'FolderCreate.Window').Current.NativeWindowHandle)
    Wait-For {$null -eq (Dialog 'FolderCreate.Window')} 'Create did not finish';Ready
    Act select Folder.1.10;$handle=Open-Move
    if($null -ne (Find-Control (Dialog) 'MoveTarget.1.12')){throw 'Descendant offered as destination'}
    if((Find-Control (Dialog) 'FolderMove.Source').Current.Name -notlike '*Договоры*'){throw 'Wrong source caption'}
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory 'destination.png')
    Act select Folder.1.11
    Submit $handle MoveTarget.1.11
    ([Windows.Automation.ExpandCollapsePattern](Find-Control $root 'Folder.1.10').GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern)).Expand()
    if((Parent-Id Folder.1.10) -ne 'Folder.1.11' -or (Parent-Id Folder.1.12) -ne 'Folder.1.10'){throw 'Source/subtree not moved'}
    if(-not ([Windows.Automation.SelectionItemPattern](Find-Control $root 'Folder.1.10').GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern)).Current.IsSelected){throw 'Moved source not selected'}
    if((Find-Control $root 'Archive.Status').Current.Name -ne 'Документы 1–100'){throw 'Work documents lost'}
    $checks.Add('captured-source-descendants-documents-retained')
    $handle=Open-Move;Submit $handle MoveTarget.1.11 -Before
    if((Parent-Id Folder.1.10) -ne 'Folder.1.0'){throw 'Before ancestor did not change parent'}
    if((Find-Control $root 'Folder.1.10').Current.BoundingRectangle.Top -ge (Find-Control $root 'Folder.1.11').Current.BoundingRectangle.Top){throw 'Before order wrong'}
    $checks.Add('before-ancestor-order')
    $handle=Open-Move;Submit $handle MoveTarget.1.0
    if((Find-Control $root 'Folder.1.10').Current.BoundingRectangle.Top -le (Find-Control $root 'Folder.1.11').Current.BoundingRectangle.Top){throw 'Root append order wrong'}
    Act invoke Archive.Refresh;Ready
    if((Parent-Id Folder.1.10) -ne 'Folder.1.0'){throw 'Refresh lost placement'}
    $checks.Add('root-append-refresh')
    if($NativeDrag){
        Native-Move Folder.1.10 Folder.1.11
        Wait-For {(Parent-Id Folder.1.10) -eq 'Folder.1.11'} 'Native ordinary drag failed';Ready
        Native-Move Folder.1.10 Folder.1.11 -Before
        Wait-For {(Parent-Id Folder.1.10) -eq 'Folder.1.0'} 'Native CTRL drag failed';Ready
        $checks.Add('native-drag-into-and-ctrl-before')
    }
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -OutputPath (Join-Path $ArtifactDirectory 'moved.png')
    $null=Open-Move;Act close ''
    if(-not $process.WaitForExit(10000) -or $process.ExitCode -ne 0){throw 'Owner shutdown failed'}
    $checks.Add('owner-close-with-move-dialog')
    $report=[pscustomobject]@{Scenario='Synthetic folder move/order';Success=$true;Checks=$checks.ToArray();NativeDrag=[bool]$NativeDrag;CoordinateFallback=[bool]$NativeDrag;UnexpectedDialogs=@();Artifacts=$ArtifactDirectory}
    $report | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $ArtifactDirectory 'scenario.json') -Encoding UTF8
    $report
}catch{
    $failure=$_
    try{$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -OutputPath (Join-Path $ArtifactDirectory 'failure.png')}catch{}
    Write-Warning ('Failed scenario artifacts: '+$ArtifactDirectory)
    throw $failure
}finally{
    if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)}
    $process.Dispose()
}
