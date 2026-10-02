<#
.SYNOPSIS
Supervised common collector startup/async operation/actual process shutdown smoke, with no SMTP or production data.
#>
[CmdletBinding()]
param([string]$ArtifactDirectory=(Join-Path $env:TEMP ('docview-logging-ui-'+[guid]::NewGuid().ToString('N'))),[switch]$ScenarioWorker)
$ErrorActionPreference='Stop'
if(-not $ScenarioWorker){& "$PSScriptRoot\Invoke-DocViewUiScenario.ps1" -ScriptPath $PSCommandPath -ArtifactDirectory $ArtifactDirectory -TimeoutSeconds 150 -StepTimeoutSeconds 35;return}
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
. "$PSScriptRoot\Write-DocViewUiScenarioState.ps1"
$null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
$exe=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'))
$info=[Diagnostics.ProcessStartInfo]::new($exe,'--demo');$info.UseShellExecute=$false
$info.EnvironmentVariables['DOCVIEW_LOG_DIRECTORY']=Join-Path $ArtifactDirectory 'logs'
$info.EnvironmentVariables['DOCVIEW_ENVIRONMENT']='Development'
$info.EnvironmentVariables['DOCVIEW_LOG_LEVEL']='Information'
$process=[Diagnostics.Process]::Start($info);$null=$process.Handle
Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'owned-process.json') ([pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks})
$script:version=0;$script:handle=0;$checks=[Collections.Generic.List[string]]::new();$script:root=$null
function Step([string]$Action){$script:version++;Write-Host "GUI logging: $Action";Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'state.json') ([pscustomobject]@{Version=$script:version;LastAction=$Action;ExpectedState=$Action;WindowHandle=$script:handle})}
function Find([string]$Id){if($null -eq $root){return $null};$root.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))}
function Wait([scriptblock]$Condition,[string]$Expected){Step $Expected;$watch=[Diagnostics.Stopwatch]::StartNew();do{if(& $Condition){return};if($process.HasExited){throw 'Application exited unexpectedly'};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt 25);throw $Expected}
function Act([string]$Action,[string]$Id){Step "$Action $Id";$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action $Action -ProcessId $process.Id -WindowHandle $handle -AutomationId $Id -TimeoutSeconds 8}
try{
    Wait {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'owned main window created'
    $script:handle=[long]$process.MainWindowHandle;$script:root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$handle)
    Wait {$null -ne (Find 'Document.1') -and (Find 'Archive.Refresh').Current.IsEnabled} 'initial work page ready'
    Act 'select' 'Document.1'
    Wait {(Find 'Archive.DocumentCard').Current.Name -match '1001'} 'async document metadata displayed'
    Step 'checkpoint main window';$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory 'main.png') -TimeoutSeconds 5
    $checks.Add('real-window-async-operation-responsive')
    Act 'close' '';Wait {$process.HasExited} 'actual process exit after owned collector drain'
    if($process.ExitCode -ne 0){throw ('Unexpected application exit code '+$process.ExitCode)};$checks.Add('actual-process-exit-zero')
    Step 'verify drained structured journal'
    $records=@(Get-ChildItem -LiteralPath (Join-Path $ArtifactDirectory 'logs') -Filter '*.jsonl' | ForEach-Object {Get-Content -LiteralPath $_.FullName -Encoding UTF8 | ForEach-Object {$_ | ConvertFrom-Json}})
    foreach($event in @(1000,1010,1011,1090)){
        if(-not ($records | Where-Object {$_.Properties.EventId.Id -eq $event})){throw "Lifecycle event missing $event"}
    };$checks.Add('startup-and-shutdown-events-flushed')
    if(-not ($records | Where-Object {$_.Properties.OperationId -and $_.Properties.ElapsedMs -ge 0})){throw 'Async operation correlation/timing missing'};$checks.Add('operation-correlation-and-timing')
    if($records | Where-Object {$_.Level -in @('Error','Fatal')}){throw 'Unexpected application error/fatal diagnostic'};$checks.Add('no-unexpected-error-or-fatal')
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$true;Checks=$checks;UnexpectedDialogs=0;EmailTested='Simulated transport in automated tests';B10Acceptance=$false})
}catch{
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$false;Checks=$checks;Failure=[string]$_});throw
}finally{if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)};$process.Dispose()}
