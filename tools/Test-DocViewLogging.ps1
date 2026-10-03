<#
.SYNOPSIS
Supervised common collector startup/async operation/actual process shutdown smoke, with no SMTP or production data.
#>
[CmdletBinding()]
param([string]$ArtifactDirectory=(Join-Path $env:TEMP ('docview-logging-ui-'+[guid]::NewGuid().ToString('N'))),[switch]$ScenarioWorker)
$ErrorActionPreference='Stop'
if(-not $ScenarioWorker){& "$PSScriptRoot\Invoke-DocViewUiScenario.ps1" -ScriptPath $PSCommandPath -ArtifactDirectory $ArtifactDirectory -TimeoutSeconds 150 -StepTimeoutSeconds 35;return}
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
Add-Type -TypeDefinition @'
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class DocViewDiagnosticConsoleGui {
    private delegate bool WindowVisitor(IntPtr window, IntPtr data);
    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowVisitor visitor, IntPtr data);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder text, int limit);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder text, int limit);
    public static IntPtr FindConsole(int processId) {
        IntPtr found=IntPtr.Zero; string suffix="DocView diagnostics - "+processId;
        EnumWindows((window, data)=> {
            var name=new StringBuilder(1024); var kind=new StringBuilder(128);
            GetClassName(window, kind, kind.Capacity);
            if(kind.ToString()!="ConsoleWindowClass")return true;
            GetWindowText(window,name,name.Capacity);
            // Elevated console hosts prefix the configured title; match only this scenario-owned app's exact suffix.
            if(name.ToString().EndsWith(suffix,StringComparison.Ordinal)){found=window;return false;}
            return true;
        },IntPtr.Zero);
        return found;
    }
}
'@
. "$PSScriptRoot\Write-DocViewUiScenarioState.ps1"
$null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
$exe=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'))
$logRoot=Join-Path $ArtifactDirectory 'logs'
$info=[Diagnostics.ProcessStartInfo]::new($exe,('--demo --full-page-cache false --log-directory "'+$logRoot+'" --log-level Information --debug-console'));$info.UseShellExecute=$false
$info.EnvironmentVariables['DOCVIEW_LOG_DIRECTORY']=Join-Path $ArtifactDirectory 'unused-env-logs'
$info.EnvironmentVariables['DOCVIEW_ENVIRONMENT']='Development'
$info.EnvironmentVariables['DOCVIEW_LOG_LEVEL']='Critical'
$info.EnvironmentVariables['DOCVIEW_FULL_PAGE_CACHE_ENABLED']='true'
$process=[Diagnostics.Process]::Start($info);$null=$process.Handle
Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'owned-process.json') ([pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks})
$script:version=0;$script:handle=0;$checks=[Collections.Generic.List[string]]::new();$script:root=$null
function Step([string]$Action){$script:version++;Write-Host "GUI logging: $Action";Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'state.json') ([pscustomobject]@{Version=$script:version;LastAction=$Action;ExpectedState=$Action;WindowHandle=$script:handle})}
function Find([string]$Id){if($null -eq $root){return $null};$root.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))}
function Wait([scriptblock]$Condition,[string]$Expected){Step $Expected;$watch=[Diagnostics.Stopwatch]::StartNew();do{if(& $Condition){return};if($process.HasExited){throw 'Application exited unexpectedly'};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt 25);throw $Expected}
function Act([string]$Action,[string]$Id){Step "$Action $Id";$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action $Action -ProcessId $process.Id -WindowHandle $handle -AutomationId $Id -TimeoutSeconds 8}
try{
    # Debug console can be the first top-level HWND: select the actual WPF window semantically, never the first process window.
    Wait {
        $condition=[Windows.Automation.AndCondition]::new(
            [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$process.Id),
            [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,'DocView.MainWindow'))
        $candidate=[Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Children,$condition)
        if($null -ne $candidate){$script:root=$candidate;$script:handle=[long]$candidate.Current.NativeWindowHandle;return $true};return $false
    } 'owned WPF main window created'
    Wait {$null -ne (Find 'Document.1') -and (Find 'Archive.Refresh').Current.IsEnabled} 'initial work page ready'
    Wait {[DocViewDiagnosticConsoleGui]::FindConsole($process.Id) -ne [IntPtr]::Zero} 'explicit owned diagnostic console opened'
    $checks.Add('actual-owned-debug-console-window')
    Act 'select' 'Document.1'
    Wait {(Find 'Archive.DocumentCard').Current.Name -match '1001'} 'async document metadata displayed'
    Step 'checkpoint main window';$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory 'main.png') -TimeoutSeconds 5
    $checks.Add('real-window-async-operation-responsive')
    Act 'close' '';Wait {$process.HasExited} 'actual process exit after owned collector drain'
    if($process.ExitCode -ne 0){throw ('Unexpected application exit code '+$process.ExitCode)};$checks.Add('actual-process-exit-zero')
    Step 'verify drained structured journal'
    $records=@(Get-ChildItem -LiteralPath $logRoot -Filter '*.jsonl' -Recurse | ForEach-Object {Get-Content -LiteralPath $_.FullName -Encoding UTF8 | ForEach-Object {$_ | ConvertFrom-Json}})
    $policy=@($records|Where-Object{$_.MessageTemplate -like 'Logging startup policy:*'})
    if($policy.Count -ne 1 -or $policy[0].Properties.MinimumLevel -ne 'Information' -or -not $policy[0].Properties.ConsoleAvailable -or $policy[0].Properties.RetentionDays -ne 14){throw 'CLI logging/console policy not applied'}
    if($records|Where-Object{$_.Level -eq 'Debug'}){throw 'Debug console widened Information file policy'}
    if(Test-Path -LiteralPath (Join-Path $ArtifactDirectory 'unused-env-logs')){throw 'CLI directory did not override environment'}
    $checks.Add('cli-logging-priority-with-independent-debug-console')
    $cache=@($records|Where-Object{$_.MessageTemplate -like 'Full-page cache configuration:*'})
    if($cache.Count -ne 1 -or $cache[0].Properties.Enabled -ne $false){throw 'CLI cache did not override environment'};$checks.Add('cli-cache-off-overrides-env-on')
    $day=@(Get-ChildItem -LiteralPath $logRoot -Directory)
    if($day.Count -ne 1 -or $day[0].Name -notmatch '^\d{4}-\d{2}-\d{2}$'){throw 'Daily log directory missing'};$checks.Add('dated-directory-log-layout')
    if([DocViewDiagnosticConsoleGui]::FindConsole($process.Id) -ne [IntPtr]::Zero){throw 'Owned console survived app close'};$checks.Add('owned-console-closed-with-application')
    foreach($event in @(1000,1010,1011,1090)){
        if(-not ($records | Where-Object {$_.Properties.EventId.Id -eq $event})){throw "Lifecycle event missing $event"}
    };$checks.Add('startup-and-shutdown-events-flushed')
    if(-not ($records | Where-Object {$_.Properties.OperationId -and $_.Properties.ElapsedMs -ge 0})){throw 'Async operation correlation/timing missing'};$checks.Add('operation-correlation-and-timing')
    if($records | Where-Object {$_.Level -in @('Error','Fatal')}){throw 'Unexpected application error/fatal diagnostic'};$checks.Add('no-unexpected-error-or-fatal')
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$true;Checks=$checks;UnexpectedDialogs=0;EmailTested='Simulated transport in automated tests';B10Acceptance=$false})
}catch{
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$false;Checks=$checks;Failure=[string]$_});throw
}finally{if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)};$process.Dispose()}
