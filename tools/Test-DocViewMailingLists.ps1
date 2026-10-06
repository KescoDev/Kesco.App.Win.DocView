<#
.SYNOPSIS
Checks owned mailing-list CRUD/sharing and read-only foreign lists through WPF UIA.
.DESCRIPTION
Uses synthetic in-memory --demo data only. No SQL writes or outgoing messages.
Artifacts remain outside Git. Semantic actions target only the owned DocView process/window.
#>
[CmdletBinding()]
param([string]$ArtifactDirectory=(Join-Path $env:TEMP ('docview-mailing-ui-'+[guid]::NewGuid().ToString('N'))))
. "$PSScriptRoot\validation\combined\Resolve-ScenarioCommand.ps1"
$ErrorActionPreference='Stop';Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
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
return $Root.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))}
function Act([string]$Action,[string]$Id,[long]$Handle=$script:managerHandle,[string]$Text=''){
    if($Action -eq 'invoke' -and (Invoke-DocViewScenarioCommand $root $Id $process.Id)){return}

    $script:lastAction="$Action $Id"
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action $Action -ProcessId $process.Id -WindowHandle $Handle -AutomationId $Id -Text $Text
}
function Open-Editor([string]$Action){
    Wait-For {(Find-Control $manager $Action).Current.IsEnabled} "Unavailable command: $Action"
    Act 'invoke' $Action
    Wait-For {$null -ne (Find-Control $manager 'Mailing.Editor')} 'Editor missing'
    $script:editor=Find-Control $manager 'Mailing.Editor';$script:editorHandle=[long]$editor.Current.NativeWindowHandle
    Wait-For {(Find-Control $editor 'Mailing.Save').Current.IsEnabled} 'Editor not ready'
}
function Select-List([int]$Id){
    Wait-For {$manager.Current.IsEnabled -and (Find-Control $manager 'Mailing.Lists').Current.IsEnabled} 'Manager unavailable'
    Act 'select' "Mailing.Row.$Id"
    Wait-For {(Find-Control $manager 'Mailing.Status').Current.Name -like 'Участников:*'} 'Details unavailable'
}
function Save-Editor{
    Act 'invoke' 'Mailing.Save' $editorHandle
    Wait-For {$null -eq (Find-Control $manager 'Mailing.Editor') -and $manager.Current.IsEnabled} 'Save did not close editor'
    Wait-For {(Find-Control $manager 'Mailing.Refresh').Current.IsEnabled} 'Manager refresh not finished'
}
function Add-Employee([int]$Id){
    Wait-For {$null -ne (Find-Control $editor "Mailing.Found.$Id") -and (Find-Control $editor 'Mailing.Search').Current.IsEnabled} 'Directory unavailable'
    Act 'select' "Mailing.Found.$Id" $editorHandle;Act 'invoke' 'Mailing.Add' $editorHandle
    Wait-For {$null -ne (Find-Control $editor "Mailing.Member.$Id")} 'Employee not added'
}
function Screenshot([string]$Name,[long]$Handle){$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $Handle -OutputPath (Join-Path $ArtifactDirectory $Name)}
try{
    Wait-For {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'Main window missing'
    $mainHandle=[long]$process.MainWindowHandle;$root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$mainHandle)
    Wait-For {(Find-Control $root 'Archive.MailingLists').Current.IsEnabled} 'Mailing command unavailable'
    Act 'invoke' 'Archive.MailingLists' $mainHandle
    Wait-For {$null -ne (Find-Control $root 'Mailing.Window')} 'Manager missing'
    $manager=Find-Control $root 'Mailing.Window';$script:managerHandle=[long]$manager.Current.NativeWindowHandle
    Select-List 3
    foreach($id in @('Mailing.Edit','Mailing.Share','Mailing.Delete')){if((Find-Control $manager $id).Current.IsEnabled){throw 'Foreign list is writable'}}
    $checks.Add('shared-list-visible-read-only')
    Open-Editor 'Mailing.Create'
    Act 'invoke' 'Mailing.Save' $editorHandle
    Wait-For {(Find-Control $editor 'Mailing.EditorStatus').Current.Name -like '*Название*'} 'Empty name accepted'
    Act 'set-text' 'Mailing.Name' $editorHandle 'GUI список'
    Add-Employee 2;Add-Employee 3;Add-Employee 2
    Screenshot 'create-list.png' $editorHandle
    Save-Editor;Select-List 4
    if((Find-Control $manager 'Mailing.Status').Current.Name -ne 'Участников: 2.'){throw 'Duplicate employee retained'}
    $checks.Add('create-validation-members-deduplication')
    Open-Editor 'Mailing.Edit';Act 'set-text' 'Mailing.Name' $editorHandle 'GUI изменённый'
    Act 'select' 'Mailing.Member.3' $editorHandle;Act 'invoke' 'Mailing.Remove' $editorHandle;Act 'invoke' 'Mailing.RemoveDecline' $editorHandle
    if($null -eq (Find-Control $editor 'Mailing.Member.3')){throw 'Declined removal changed draft'}
    Act 'invoke' 'Mailing.Remove' $editorHandle;Act 'invoke' 'Mailing.RemoveConfirm' $editorHandle
    Save-Editor;Select-List 4
    if((Find-Control $manager 'Mailing.Status').Current.Name -ne 'Участников: 1.'){throw 'Member edit failed'}
    Open-Editor 'Mailing.Share';Add-Employee 3;Save-Editor;Select-List 4
    Open-Editor 'Mailing.Share'
    if($null -eq (Find-Control $editor 'Mailing.Member.3')){throw 'Sharing was not persisted'}
    Screenshot 'sharing.png' $editorHandle
    Act 'invoke' 'Mailing.Cancel' $editorHandle
    Wait-For {$null -eq (Find-Control $manager 'Mailing.Editor')} 'Sharing cancel failed'
    $checks.Add('rename-members-confirmation-and-independent-sharing')
    Select-List 4;Open-Editor 'Mailing.Delete';Act 'invoke' 'Mailing.Cancel' $editorHandle
    Wait-For {$null -eq (Find-Control $manager 'Mailing.Editor')} 'Delete decline failed'
    Select-List 4;Open-Editor 'Mailing.Delete';Save-Editor
    Wait-For {$null -eq (Find-Control $manager 'Mailing.Row.4')} 'Deleted list still visible'
    Screenshot 'deleted.png' $managerHandle;$checks.Add('delete-decline-confirm-and-refresh')
    Open-Editor 'Mailing.Create';Add-Employee 2
    Act 'close' '' $mainHandle
    if(-not $process.WaitForExit(10000) -or $process.ExitCode -ne 0){throw 'Owner shutdown did not drain list editor'}
    $checks.Add('owner-close-with-child-draft')
    New-Item -ItemType Directory -Path $ArtifactDirectory -Force | Out-Null
    $report=[pscustomobject]@{Scenario='Mailing lists';Success=$true;Checks=$checks.ToArray();UnexpectedDialogs=@();Artifacts=$ArtifactDirectory}
    $report | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $ArtifactDirectory 'scenario.json') -Encoding UTF8
    $report
}catch{
    Write-Warning "Scenario failed after: $script:lastAction"
    if($manager){Write-Warning ((Find-Control $manager 'Mailing.Status').Current.Name)}
    throw
}finally{if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)};$process.Dispose()}
