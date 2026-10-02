<#
.SYNOPSIS
Exercises saved query edit, rename, overwrite, delete and owner shutdown through the source main-tree context menu.
.DESCRIPTION
Uses an owned --demo process with finite supervisor/step deadlines. SHIFT+F10 is scoped to the verified foreground application.
Keeps screenshots/reports outside Git. Native input failure is a failure, never a silently skipped step.
#>
[CmdletBinding()]
param([string]$ArtifactDirectory=(Join-Path $env:TEMP ('docview-saved-tree-'+[guid]::NewGuid().ToString('N'))),[switch]$ScenarioWorker)
$ErrorActionPreference='Stop'
if(-not $ScenarioWorker){& "$PSScriptRoot\Invoke-DocViewUiScenario.ps1" -ScriptPath $PSCommandPath -ArtifactDirectory $ArtifactDirectory -TimeoutSeconds 300 -StepTimeoutSeconds 35;return}
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
. "$PSScriptRoot\Write-DocViewUiScenarioState.ps1"
$exe=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'))
$info=[Diagnostics.ProcessStartInfo]::new($exe,'--demo');$info.UseShellExecute=$false
$process=[Diagnostics.Process]::Start($info);$null=$process.Handle
$null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'owned-process.json') ([pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks})
$checks=[Collections.Generic.List[string]]::new();$steps=[Collections.Generic.List[object]]::new();$script:version=0;$script:handle=0
function State([string]$Expected){$script:version++;Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'state.json') ([pscustomobject]@{Version=$script:version;LastAction=$script:lastAction;ExpectedState=$Expected;WindowHandle=$script:handle})}
function Step([string]$Action){$script:lastAction=$Action;$steps.Add([pscustomobject]@{Utc=[DateTime]::UtcNow.ToString('o');Action=$Action});Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'steps.json') $steps;State $Action;Write-Host "INFO: GUI — $Action"}
function Find($Scope,[string]$Id){if($null -ne $Scope){$Scope.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))}}
function Wait([scriptblock]$Condition,[string]$Expected){State $Expected;$watch=[Diagnostics.Stopwatch]::StartNew();do{if(& $Condition){return};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt 25);throw $Expected}
function Dialog([string]$Id){Wait {$script:dialog=Find $root $Id;$null -ne $dialog -and -not $dialog.Current.IsOffscreen} "Visible window missing: $Id";$script:handle=[long]$dialog.Current.NativeWindowHandle}
function Act([string]$Action,[string]$Id,[string]$Text=''){Step "$Action $Id";$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action $Action -ProcessId $process.Id -WindowHandle $handle -AutomationId $Id -Text $Text -TimeoutSeconds 10}
function Checkpoint([string]$Name){Step "screenshot $Name";$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory ($Name+'.png')) -TimeoutSeconds 5}
function MainReady{$script:handle=$mainHandle;Wait {(Find $root 'Archive.SearchFound').Current.IsEnabled -and $null -eq (Find $root 'Found.Window') -and $null -eq (Find $root 'Found.QueryName.Window')} 'Main did not regain saved-query ownership'}
function MainHas([int]$Id){$null -ne (Find $root "Found.Document.$Id")}
function Code([string]$Id){Dialog 'Found.DocumentIds.Window';Act 'set-text' 'Found.DocumentIds.Input' $Id;Act 'invoke' 'Found.DocumentIds.Add';Act 'invoke' 'Found.DocumentIds.OK';Dialog 'Found.Window';Wait {(Find $dialog 'Found.ClearCriteria').Current.IsEnabled} 'Criteria queue pending'}
function SetCode([string]$Id){Act 'invoke' 'Found.ClearCriteria';Wait {(Find $dialog 'Found.ClearCriteria').Current.IsEnabled} 'Clear pending';Step 'enable document code';(Find $dialog 'Found.Option.КодДокумента').GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle();Code $Id}
function CreateSaved([string]$Name,[string]$Id){MainReady;Act 'invoke' 'Archive.SearchFound';Dialog 'Found.Window';Wait {(Find $dialog 'Found.ClearCriteria').Current.IsEnabled} 'Search not initialized';SetCode $Id;Act 'invoke' 'Found.SaveAs';Dialog 'Found.SaveAs.Window';Wait {(Find $dialog 'Found.SaveAs.Name').Current.IsEnabled} 'Name list pending';Act 'set-text' 'Found.SaveAs.Name' $Name;Act 'invoke' 'Found.SaveAs.Save';MainReady}
function NodeAction([int]$Id,[string]$Action){
    MainReady;Act 'select' "Found.1.$Id";Wait {(Find $root 'Archive.SearchFound').Current.IsEnabled} 'Query selection pending'
    Step "context menu Found.1.$Id via SHIFT+F10";$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action key -ProcessId $process.Id -WindowHandle $mainHandle -AutomationId "Found.1.$Id" -Key 'SHIFT+F10' -TimeoutSeconds 10
    Wait {$null -ne (Find $root "Found.Node.$Action")} "Saved tree menu missing: $Action"
    Step "invoke saved tree $Action";(Find $root "Found.Node.$Action").GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
}
try{
    Step 'launch owned saved-tree simulator';Wait {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'Main missing'
    $script:mainHandle=[long]$process.MainWindowHandle;$script:handle=$mainHandle;$root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$handle)
    CreateSaved 'GUI stored A' '1001';CreateSaved 'GUI stored B' '1003';Wait {$null -ne (Find $root 'Found.1.1') -and $null -ne (Find $root 'Found.1.2')} 'Created query nodes missing'
    Act 'select' 'Found.1.Root';Wait {-not(MainHas 1001) -and -not(MainHas 1003)} 'Saving a query unexpectedly wrote Found';$checks.Add('create-select-saved-nodes-without-found-write')
    NodeAction 1 'Edit';Dialog 'Found.Window';Wait {(Find $dialog 'Found.Save').Current.IsEnabled} 'Saved editor not ready'
    foreach($id in @('Found.Search','Found.InFound','Found.AddFound')){$control=Find $dialog $id;if($null -ne $control -and -not $control.Current.IsOffscreen){throw 'Saved editor exposed search/mutation controls'}}
    SetCode '1002';Checkpoint '01-saved-edit-source';Act 'invoke' 'Found.Close';MainReady;Wait {(MainHas 1001) -and -not(MainHas 1002)} 'Cancelled saved edit changed persisted query';$checks.Add('source-edit-mode-and-detached-cancel')
    NodeAction 1 'Edit';Dialog 'Found.Window';Wait {(Find $dialog 'Found.Save').Current.IsEnabled} 'Saved editor not ready';SetCode '1002';Act 'invoke' 'Found.Save';MainReady;Wait {(MainHas 1002) -and -not(MainHas 1001)} 'Saved edit did not refresh same query node';$checks.Add('edit-saves-same-node-and-refreshes-results')
    NodeAction 1 'Rename';Dialog 'Found.QueryName.Window';Act 'set-text' 'Found.QueryName.Text' 'GUI stored B';Act 'invoke' 'Found.QueryName.OK';Dialog 'Found.Decision.Window';Checkpoint '02-rename-conflict';Act 'invoke' 'Found.Decision.No';Dialog 'Found.QueryName.Window'
    if($null -eq (Find $root 'Found.1.2')){throw 'Declined overwrite removed the target'}
    Act 'set-text' 'Found.QueryName.Text' 'GUI stored renamed';Act 'invoke' 'Found.QueryName.OK';MainReady;Wait {(Find $root 'Found.1.1').Current.Name -eq 'GUI stored renamed'} 'Rename did not publish the new name';$checks.Add('declined-overwrite-and-new-name-invalidates-confirmation')
    NodeAction 1 'Rename';Dialog 'Found.QueryName.Window';Act 'set-text' 'Found.QueryName.Text' 'GUI stored B';Act 'invoke' 'Found.QueryName.OK';Dialog 'Found.Decision.Window';Act 'invoke' 'Found.Decision.Yes';MainReady
    Wait {$null -eq (Find $root 'Found.1.2') -and (Find $root 'Found.1.1').Current.Name -eq 'GUI stored B' -and (MainHas 1002)} 'Confirmed overwrite did not retain source identity and content';Checkpoint '03-overwritten-tree';$checks.Add('explicit-overwrite-removes-target-retains-source-id-and-xml')
    NodeAction 1 'Delete';Dialog 'Found.Decision.Window';Act 'invoke' 'Found.Decision.No';MainReady;if($null -eq (Find $root 'Found.1.1')){throw 'Declined delete removed the query'}
    NodeAction 1 'Delete';Dialog 'Found.Decision.Window';Act 'invoke' 'Found.Decision.Yes';MainReady;Wait {$null -eq (Find $root 'Found.1.1') -and -not(MainHas 1002)} 'Confirmed delete did not return to unchanged empty Found';$checks.Add('delete-confirmation-and-return-to-found')
    CreateSaved 'GUI shutdown query' '1003';NodeAction 3 'Rename';Dialog 'Found.QueryName.Window';Act 'set-text' 'Found.QueryName.Text' 'uncommitted rename';Checkpoint '04-rename-before-owner-close'
    $script:handle=$mainHandle;Act 'close' '';State 'Main and owned rename window must exit within 10 seconds'
    if(-not $process.WaitForExit(10000) -or $process.ExitCode -ne 0){throw 'Main did not drain rename workflow'};$checks.Add('owner-close-drains-rename-window')
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Scenario='B08 source saved-query tree';Success=$true;Checks=$checks;UnexpectedDialogs=@();VisualParity='Source workflow checked; matched legacy baseline pending';Artifacts=$ArtifactDirectory})
}catch{
    $failure=$_;Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Scenario='B08 source saved-query tree';Success=$false;LastAction=$script:lastAction;Error=$failure.Exception.Message;Checks=$checks;Artifacts=$ArtifactDirectory})
    if($handle -and -not $process.HasExited){try{$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory 'failure.png') -TimeoutSeconds 3}catch{}}
    throw $failure
}finally{if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)};$process.Dispose()}
