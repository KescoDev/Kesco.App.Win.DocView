<#
.SYNOPSIS
Regression: a GUI worker stuck at an open dropdown fails within a deadline and leaves no owned process.
.DESCRIPTION
The worker intentionally waits indefinitely in an unhandled form state. Only the
independent supervisor may recover it; this is a negative test of the harness,
not a simulated defect in the application. No SQL or unrelated windows are used.
#>
[CmdletBinding()]
param([string]$ArtifactDirectory=(Join-Path $env:TEMP ('docview-ui-timeout-'+[guid]::NewGuid().ToString('N'))),[switch]$ScenarioWorker,[ValidateSet('Overall','Step')][string]$DeadlineKind='Overall')
$ErrorActionPreference='Stop'
if(-not $ScenarioWorker){
    $watch=[Diagnostics.Stopwatch]::StartNew();$failed=$false
    try{
        if($DeadlineKind -eq 'Step'){& "$PSScriptRoot\Invoke-DocViewUiScenario.ps1" -ScriptPath $PSCommandPath -ArtifactDirectory $ArtifactDirectory -TimeoutSeconds 60 -StepTimeoutSeconds 10 | Out-Null}
        else{& "$PSScriptRoot\Invoke-DocViewUiScenario.ps1" -ScriptPath $PSCommandPath -ArtifactDirectory $ArtifactDirectory -TimeoutSeconds 20 | Out-Null}
    }catch{$failed=$true}
    if(-not $failed){throw 'Stuck worker unexpectedly passed.'}
    $report=Get-Content (Join-Path $ArtifactDirectory 'supervisor-failure.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    if($report.Error -notlike ('*'+$DeadlineKind.ToLowerInvariant()+' deadline*') -or $report.LastAction -ne 'intentional-open-dropdown-stall'){throw 'Worker failed before reaching the intended stuck dropdown.'}
    if($watch.Elapsed.TotalSeconds -gt 45){throw 'Failure cleanup exceeded its bounded allowance.'}
    foreach($ownedId in @($report.WorkerId,$report.ApplicationId)){
        if($ownedId -and (Get-Process -Id $ownedId -ErrorAction SilentlyContinue)){throw "Owned process $ownedId survived timeout cleanup."}
    }
    [pscustomobject]@{Scenario='GUI supervisor stuck dropdown';Success=$true;ExpectedTimeout=$true;DeadlineKind=$DeadlineKind;ElapsedSeconds=$watch.Elapsed.TotalSeconds;Artifacts=$ArtifactDirectory}
    return
}
$null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
$exe=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'))
$info=[Diagnostics.ProcessStartInfo]::new($exe,'--demo');$info.UseShellExecute=$false
$process=[Diagnostics.Process]::Start($info)
$null=$process.Handle
[pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks} | ConvertTo-Json | Set-Content -Encoding UTF8 (Join-Path $ArtifactDirectory 'owned-process.json')
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
function Find($Root,[string]$Id){$Root.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))}
function Wait-For([scriptblock]$Predicate){$watch=[Diagnostics.Stopwatch]::StartNew();do{if(& $Predicate){return};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt 30);throw 'Stuck-state fixture setup failed.'}
Wait-For {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero}
$root=[Windows.Automation.AutomationElement]::FromHandle($process.MainWindowHandle)
Wait-For {$script:search=Find $root 'Archive.SearchFound';$null -ne $search -and $search.Current.IsEnabled}
$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action invoke -ProcessId $process.Id -WindowHandle ([long]$process.MainWindowHandle) -AutomationId 'Archive.SearchFound'
Wait-For {$script:dialog=Find $root 'Found.Window';$null -ne $dialog}
$handle=[long]$dialog.Current.NativeWindowHandle
$mainHandle=[long]$process.MainWindowHandle
$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action select -ProcessId $process.Id -WindowHandle $handle -AutomationId 'Found.CriteriaTab'
Wait-For {$script:combo=Find $dialog 'Found.CriterionType';$null -ne $combo -and $combo.Current.IsEnabled}
$pattern=$combo.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern);$pattern.Expand()
[pscustomobject]@{Version=1;LastAction='intentional-open-dropdown-stall';ExpectedState='The supervisor must time out this unfinished scenario and clean up its owned process tree.';WindowHandle=$mainHandle} | ConvertTo-Json | Set-Content -Encoding UTF8 (Join-Path $ArtifactDirectory 'state.json')
# Deliberate blocked-worker regression: no local wait deadline or recovery handler.
while($true){Start-Sleep -Milliseconds 500}
throw 'The stalled fixture must never report success.'
