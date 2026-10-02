<#
.SYNOPSIS
Checks packaged legacy toolbar icons, accessible command names and actual owned-window shutdown.
#>
[CmdletBinding()]
param([string]$ArtifactDirectory=(Join-Path $env:TEMP ('docview-icons-ui-'+[guid]::NewGuid().ToString('N'))),[switch]$ScenarioWorker)
$ErrorActionPreference='Stop'
if(-not $ScenarioWorker){& "$PSScriptRoot\Invoke-DocViewUiScenario.ps1" -ScriptPath $PSCommandPath -ArtifactDirectory $ArtifactDirectory -TimeoutSeconds 100 -StepTimeoutSeconds 25;return}
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
. "$PSScriptRoot\Write-DocViewUiScenarioState.ps1"
$exe=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'))
$info=[Diagnostics.ProcessStartInfo]::new($exe,'--demo');$info.UseShellExecute=$false
$process=[Diagnostics.Process]::Start($info);$null=$process.Handle
$null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
[pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks}|ConvertTo-Json|Set-Content -Encoding UTF8 (Join-Path $ArtifactDirectory 'owned-process.json')
$script:version=0;$script:handle=0;$checks=[Collections.Generic.List[string]]::new()
function Step([string]$Action){$script:version++;Write-Host "INFO: GUI icons - $Action";Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'state.json') ([pscustomobject]@{Version=$script:version;LastAction=$Action;ExpectedState=$Action;WindowHandle=$script:handle})}
function Find([string]$Id){$root.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))}
function Wait([scriptblock]$Condition,[string]$Expected){Step $Expected;$watch=[Diagnostics.Stopwatch]::StartNew();do{if(& $Condition){return};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt 20);throw $Expected}
try{
    Wait {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'owned main window created'
    $script:handle=[long]$process.MainWindowHandle;$root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$handle)
    Wait {$null -ne (Find 'Document.1') -and (Find 'Archive.Refresh').Current.IsEnabled} 'initial authorized work page ready'
    Step 'verify original toolbar images and accessible command names'
    foreach($id in @('Archive.SearchFound','Archive.Refresh','Catalog.Grouping','Catalog.Filter','Archive.ToggleMessages','Archive.SendMessage','Archive.Links','Catalog.Goto','Archive.GotoWork','Archive.UndoWork','Archive.RedoWork')){
        $button=Find $id;$image=Find ('Icon.'+$id)
        if($null -eq $button -or $null -eq $image){throw "Packaged icon missing: $id"}
        if([string]::IsNullOrWhiteSpace($button.Current.Name)){throw "Accessible name lost: $id"}
        $bounds=$image.Current.BoundingRectangle
        if($image.Current.ControlType -ne [Windows.Automation.ControlType]::Image -or $bounds.Width -le 0 -or $bounds.Height -le 0 -or [Math]::Abs($bounds.Width-$bounds.Height) -gt 1){throw "Icon bounds/control invalid: $id"}
        $checks.Add('visible-icon-and-command-name:'+ $id)
    }
    Step 'invoke refresh by semantic UI Automation with decorative icon present'
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action invoke -ProcessId $process.Id -WindowHandle $handle -AutomationId 'Archive.Refresh' -TimeoutSeconds 8
    Wait {(Find 'Archive.Refresh').Current.IsEnabled -and $null -ne (Find 'Document.1')} 'refresh completed with original icon present'
    $checks.Add('decorative-icon-retains-command-invocation')
    Step 'capture main toolbar and confirm actual exit'
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory 'main-icons.png') -TimeoutSeconds 5
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action close -ProcessId $process.Id -WindowHandle $handle -TimeoutSeconds 8
    Wait {$process.HasExited} 'owned application really exited'
    $checks.Add('actual-owned-window-exit')
    [pscustomobject]@{Success=$true;Checks=$checks;UnexpectedDialogs=0;NativeClickVerified=$false;VisualPercentageMeasured=$false}|ConvertTo-Json -Depth 5|Set-Content -Encoding UTF8 (Join-Path $ArtifactDirectory 'result.json')
}catch{
    $failure=$_;[pscustomobject]@{Success=$false;Checks=$checks;Failure=[string]$failure}|ConvertTo-Json -Depth 5|Set-Content -Encoding UTF8 (Join-Path $ArtifactDirectory 'result.json')
    if($handle -and -not $process.HasExited){try{$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory 'failure.png') -TimeoutSeconds 3}catch{}}
    throw $failure
}finally{if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)};$process.Dispose()}
