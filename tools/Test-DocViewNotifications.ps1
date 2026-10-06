<#
.SYNOPSIS
Exercises external rename through real loopback UDP and the WPF reconciliation queue.
.DESCRIPTION
Owns one --demo-notifications process. No SQL/production delivery. Checks preserved
document/message selection and async shutdown; screenshots remain outside Git.
#>
[CmdletBinding()]
param([string]$ArtifactDirectory=(Join-Path $env:TEMP ('docview-notifications-ui-'+[guid]::NewGuid().ToString('N'))))
. "$PSScriptRoot\validation\combined\Resolve-ScenarioCommand.ps1"
$ErrorActionPreference='Stop'
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
$exe=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'))
$info=[Diagnostics.ProcessStartInfo]::new($exe,'--demo-notifications');$info.UseShellExecute=$false
$process=[Diagnostics.Process]::Start($info)
function Wait-For([scriptblock]$Condition,[string]$Failure){
    $watch=[Diagnostics.Stopwatch]::StartNew()
    do{if(& $Condition){return};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt 20)
    throw $Failure
}
function Find-Control([string]$Id){
    $command=Get-DocViewScenarioCommand $root $Id $process.Id;if($command){return $command}
return $root.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))}
function Act([string]$Action,[string]$Id){
    if($Action -eq 'invoke' -and (Invoke-DocViewScenarioCommand $root $Id $process.Id)){return}
$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action $Action -ProcessId $process.Id -WindowHandle $mainHandle -AutomationId $Id}
try{
    Wait-For {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'Main window missing'
    $mainHandle=[long]$process.MainWindowHandle;$root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$mainHandle)
    try { Act 'focus' '' } catch { Write-Warning 'Foreground activation unavailable; continuing semantic UIA checks. Active-window scheduling is not validated by this fallback.' }
    Wait-For {(Find-Control 'Archive.Status').Current.Name -eq 'Документы 1–100'} 'Archive missing'
    Act 'select' 'Document.1'
    Wait-For {(Test-DocViewMessagePage $root 'Сообщения 1–100')} 'Messages missing'
    Act 'invoke' 'Messages.Next'
    Wait-For {(Test-DocViewMessagePage $root 'Сообщения 101–125')} 'Message page missing'
    Act 'invoke' 'Notifications.Simulate'
    Wait-For {(Find-Control 'Folder.1.11').Current.Name -eq 'Изменено извне (0)'} 'External rename not reconciled'
    Wait-For {(Test-DocViewMessagePage $root 'Сообщения 101–125')} 'Message paging changed'
    if((Find-Control 'Archive.DocumentCard').Current.Name -notlike '*#1001*'){throw 'Document selection lost'}
    if((Find-Control 'Folder.1.0').Current.Name -notlike '*(42/125)'){throw 'Background refresh changed read marks'}
    $null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $mainHandle -OutputPath (Join-Path $ArtifactDirectory 'external-rename.png')
    Act 'close' ''
    if(-not $process.WaitForExit(10000) -or $process.ExitCode -ne 0){throw 'Notification shutdown failed'}
    $report=[pscustomobject]@{Scenario='UDP external rename and preserved WPF context';Success=$true;Checks=@('loopback-rename','document-selection','message-page','no-read-side-effect','owned-shutdown');UnexpectedDialogs=@();Artifacts=$ArtifactDirectory}
    $report | ConvertTo-Json -Depth 4 | Set-Content (Join-Path $ArtifactDirectory 'scenario.json') -Encoding UTF8
    $report
}finally{if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)};$process.Dispose()}
