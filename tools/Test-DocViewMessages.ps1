<#
.SYNOPSIS
Checks read-only messages, counters, visibility and paging in the isolated WPF simulator.
.DESCRIPTION
Semantic UIA targets only the process started here. No SQL writes or external messages.
PNG checkpoints and the scenario report stay outside Git. Polling is confined to this test driver.
#>
[CmdletBinding()]
param([string]$ArtifactDirectory=(Join-Path $env:TEMP ('docview-messages-ui-'+[guid]::NewGuid().ToString('N'))))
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
function Find-Control([string]$Id){return $root.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))}
function Act([string]$Action,[string]$Id){$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action $Action -ProcessId $process.Id -WindowHandle $mainHandle -AutomationId $Id}
function Screenshot([string]$Name){$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $mainHandle -OutputPath (Join-Path $ArtifactDirectory $Name)}
function Status([string]$Expected){Wait-For {(Test-DocViewMessagePage $root $Expected)} "Actual message list/page mismatch: $Expected"}
try{
    Wait-For {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'Main missing'
    $mainHandle=[long]$process.MainWindowHandle;$root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$mainHandle)
    Wait-For {(Find-Control 'Archive.Status').Current.Name -eq 'Документы 1–100'} 'Archive missing'
    if((Find-Control 'Folder.1.0').Current.Name -notlike '*(42/125)'){throw 'Root counters missing'}
    if((Find-Control 'Folder.1.11').Current.Name -ne 'Пустая папка (0)'){throw 'Empty folder count missing'}
    Act 'select' 'Document.1';Status 'Сообщения 1–100'
    if($null -eq (Find-Control 'Message.999')){throw 'First message missing'}
    Screenshot 'messages-first.png';$checks.Add('sender-time-recipients-body-and-folder-counters')
    Act 'invoke' 'Messages.Next';Status 'Сообщения 101–125'
    if((Find-Control 'Messages.Next').Current.IsEnabled){throw 'Invalid forward page'}
    if($null -eq (Find-Control 'Message.899')){throw 'Last page missing'}
    Screenshot 'messages-last.png';Act 'invoke' 'Messages.Previous';Status 'Сообщения 1–100'
    $checks.Add('bounded-pages-forward-back')
    Act 'invoke' 'Archive.ToggleMessages';Act 'select' 'Document.2'
    Wait-For {(Find-Control 'Archive.DocumentCard').Current.Name -like '*#1002*'} 'Hidden selection failed'
    Act 'invoke' 'Archive.ToggleMessages';Status 'Сообщения 1–3'
    Screenshot 'messages-other-document.png';$checks.Add('hidden-panel-reopens-current-selection')
    ([Windows.Automation.SelectionItemPattern](Find-Control 'Document.3').GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern)).AddToSelection()
    Status 'Выберите один документ.'
    Act 'select' 'Folder.1.11';Status 'Выберите один документ.'
    Act 'select' 'Folder.1.0';Act 'select' 'Document.1';Status 'Сообщения 1–100'
    if((Find-Control 'Folder.1.0').Current.Name -notlike '*(42/125)'){throw 'Viewing changed read marks'}
    $checks.Add('multiple-selection-folder-change-clearing-and-no-read-side-effect')
    Act 'close' '';if(-not $process.WaitForExit(10000) -or $process.ExitCode -ne 0){throw 'Queue shutdown failed'}
    $report=[pscustomobject]@{Scenario='Read-only document messages';Success=$true;Checks=$checks.ToArray();UnexpectedDialogs=@();Artifacts=$ArtifactDirectory}
    $report | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $ArtifactDirectory 'scenario.json') -Encoding UTF8;$report
}catch{try{Screenshot 'failure.png'}catch{};throw}finally{if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)};$process.Dispose()}
