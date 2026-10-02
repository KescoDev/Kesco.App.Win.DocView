<#
.SYNOPSIS
Checks source B08 composition, main Found results, saved navigation and owned read-only linked selection.
.DESCRIPTION
Automates only its owned --demo process. Independent supervisor bounds every scenario/state even when UIA hangs.
Screenshots and step/result reports stay in TEMP. Source geometry checks do not establish matched legacy visual parity.
#>
[CmdletBinding()]
param([string]$ArtifactDirectory=(Join-Path $env:TEMP ('docview-source-search-'+[guid]::NewGuid().ToString('N'))),[switch]$ScenarioWorker)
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
function Find($Root,[string]$Id){if($null -eq $Root){return $null};$Root.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))}
function Wait([scriptblock]$Condition,[string]$Expected){State $Expected;$watch=[Diagnostics.Stopwatch]::StartNew();do{if(& $Condition){return};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt 25);throw $Expected}
function Dialog([string]$Id,$Scope=$root){Wait {$script:dialog=Find $Scope $Id;$null -ne $dialog -and -not $dialog.Current.IsOffscreen} "Visible window missing: $Id";$script:handle=[long]$dialog.Current.NativeWindowHandle}
function Act([string]$Action,[string]$Id,[string]$Text='',[long]$Window=$script:handle){Step "$Action $Id";$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action $Action -ProcessId $process.Id -WindowHandle $Window -AutomationId $Id -Text $Text -TimeoutSeconds 10}
function Toggle([string]$Id){Step "toggle $Id";$control=Find $dialog $Id;if($null -eq $control){throw "Toggle missing: $Id"};$control.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle()}
function Checkpoint([string]$Name){Step "screenshot $Name";$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory ($Name+'.png')) -TimeoutSeconds 5}
function Ready{Wait {(Find $dialog 'Found.Search').Current.IsEnabled} 'Source search queue pending'}
function Code([string[]]$Ids){Dialog 'Found.DocumentIds.Window';foreach($id in $Ids){Act 'set-text' 'Found.DocumentIds.Input' $id;Act 'invoke' 'Found.DocumentIds.Add'};Act 'invoke' 'Found.DocumentIds.OK';Dialog 'Found.Window';Ready}
function OpenFindId{Step 'expand Menu.Document';$menu=Find $root 'Menu.Document';$menu.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand();Wait {$null -ne (Find $menu 'Menu.FindDocument')} 'Find by code menu command missing';Step 'invoke Menu.Document/Menu.FindDocument';(Find $menu 'Menu.FindDocument').GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()}
function FindId([string[]]$Ids){OpenFindId;Code $Ids}
function Search{Act 'invoke' 'Found.Search';Wait {$null -eq (Find $root 'Found.Window')} 'Search window did not close after its confirmed receipt';$script:handle=$mainHandle}
function MainHas([int]$Id){$null -ne (Find $root "Found.Document.$Id")}
try{
    Step 'launch owned source-search simulator';Wait {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'Main window missing'
    $script:mainHandle=[long]$process.MainWindowHandle;$script:handle=$mainHandle;$root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$mainHandle)
    Wait {(Find $root 'Archive.SearchFound').Current.IsEnabled} 'Main archive not ready';Act 'invoke' 'Archive.SearchFound';Dialog 'Found.Window';Ready
    $options=(Find $dialog 'Found.Options').Current.BoundingRectangle;$summary=(Find $dialog 'Found.Summary').Current.BoundingRectangle
    $search=(Find $dialog 'Found.Search').Current.BoundingRectangle;$cancel=(Find $dialog 'Found.Close').Current.BoundingRectangle;$save=(Find $dialog 'Found.SaveAs').Current.BoundingRectangle
    if($options.Bottom -gt $summary.Top+4 -or $summary.Bottom -gt $search.Bottom -or -not($search.Left -lt $cancel.Left -and $cancel.Left -lt $save.Left)){throw 'Source search panel/footer composition differs from the assignment'}
    Checkpoint '01-source-search-composition';$checks.Add('source-panels-and-search-cancel-save-order')
    Toggle 'Found.Option.КодДокумента';Code @('1001','1002');Checkpoint '02-code-query-summary';Search
    Wait {(MainHas 1001) -and (MainHas 1002)} 'Replace results did not appear in the main Found grid';$checks.Add('replace-in-shared-main-found-grid')
    Act 'invoke' 'Archive.SearchFound' '' $mainHandle;Dialog 'Found.Window';Ready
    if($null -ne (Find $root 'Found.DocumentIds.Window')){throw 'Consumed editor flag reopened unexpectedly'}
    Act 'invoke' 'Found.SaveAs';Dialog 'Found.SaveAs.Window';Wait {(Find $dialog 'Found.SaveAs.Name').Current.IsEnabled} 'Saved-name page not ready'
    Act 'set-text' 'Found.SaveAs.Name' 'GUI source search';Wait {(Find $dialog 'Found.SaveAs.Save').Current.IsEnabled} 'Save not enabled for entered name';Act 'invoke' 'Found.SaveAs.Save'
    Wait {$null -eq (Find $root 'Found.Window') -and $null -ne (Find $root 'Found.1.1')} 'Saved query did not close and select its main-tree node'
    $script:handle=$mainHandle;Checkpoint '03-saved-query-main-grid';$checks.Add('save-as-bounded-tree-location-read-only-node')
    FindId @('1003');Toggle 'Found.AddFound';Search
    Wait {(MainHas 1001) -and (MainHas 1002) -and (MainHas 1003)} 'Add mode replaced previous Found membership';$checks.Add('find-id-source-child-and-add-mode')
    FindId @('1002');Toggle 'Found.InFound';Search
    Wait {(MainHas 1002) -and -not(MainHas 1001) -and -not(MainHas 1003)} 'Intersect mode did not keep only the common ID';$checks.Add('intersection-in-main-grid')
    FindId @('999999');Search;Dialog 'Found.Decision.Window';Act 'invoke' 'Found.Decision.No'
    Wait {$null -eq (Find $root 'Found.Decision.Window') -and -not(MainHas 1002)} 'Zero/No did not leave empty Found';$checks.Add('zero-results-explicit-no')
    Act 'invoke' 'Archive.SearchFound' '' $mainHandle;Dialog 'Found.Window';Ready;Act 'select' 'Found.Category.6';Ready
    Toggle 'Found.Option.СвязанСДокументом';Dialog 'Found.Linked.Window';$linked=$dialog
    Checkpoint '04-linked-condition-source';Act 'set-text' 'Found.Linked.Text' '';Act 'invoke' 'Found.Linked.Choose'
    Dialog 'Found.Window' $linked;Ready
    foreach($modeId in @('Found.InFound','Found.AddFound')){$mode=Find $dialog $modeId;if($null -ne $mode -and -not $mode.Current.IsOffscreen){throw 'Nested read-only search exposed Found mutation modes'}}
    Act 'invoke' 'Found.Search';Dialog 'Found.Decision.Window' $linked;Act 'invoke' 'Found.Decision.Yes'
    Dialog 'Found.DocumentPicker.Window' $linked;Wait {$null -ne (Find $dialog 'Found.DocumentPicker.Document.1001')} 'Read-only chooser result page missing'
    $grid=(Find $dialog 'Found.DocumentPicker.Documents').Current.BoundingRectangle;$persons=(Find $dialog 'Found.DocumentPicker.People').Current.BoundingRectangle;$relations=(Find $dialog 'Found.DocumentPicker.Links').Current.BoundingRectangle
    if($grid.Bottom -gt $persons.Top+8 -or $persons.Bottom -gt $relations.Top+8){throw 'Chooser grid/people/link source composition differs'}
    Checkpoint '05-read-only-document-picker';Act 'select' 'Found.DocumentPicker.Document.1001';Wait {(Find $dialog 'Found.DocumentPicker.OK').Current.IsEnabled} 'Selected card not confirmed'
    Act 'invoke' 'Found.DocumentPicker.OK';Dialog 'Found.Linked.Window';Wait {(Find $dialog 'Found.Linked.Text').GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value.Length -gt 0} 'Chosen document caption missing'
    Act 'invoke' 'Found.Linked.OK';Dialog 'Found.Window';Ready;Act 'invoke' 'Found.Close'
    Wait {$null -eq (Find $root 'Found.Window') -and -not(MainHas 1001) -and -not(MainHas 1002)} 'Nested read-only search changed persisted Found';$checks.Add('nested-unrestricted-confirmation-scope-single-choice-found-unchanged')
    OpenFindId;Dialog 'Found.DocumentIds.Window';Checkpoint '06-owned-child-before-shutdown'
    Act 'close' '' '' $mainHandle;State 'Main and its source code child must exit within 10 seconds'
    if(-not $process.WaitForExit(10000) -or $process.ExitCode -ne 0){throw 'Owner shutdown failed to drain source search children'};$checks.Add('main-close-drains-owned-code-editor')
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Scenario='B08 source search and linked chooser';Success=$true;Checks=$checks;UnexpectedDialogs=@();VisualParity='Pending matched legacy baseline and B10 DocControl';Artifacts=$ArtifactDirectory})
}catch{
    $failure=$_;Write-Host "WARNING: Failed after $script:lastAction; artifacts: $ArtifactDirectory"
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Scenario='B08 source search and linked chooser';Success=$false;LastAction=$script:lastAction;Error=$failure.Exception.Message;Checks=$checks;Artifacts=$ArtifactDirectory})
    if($handle -and -not $process.HasExited){try{$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory 'failure.png') -TimeoutSeconds 3}catch{}}
    throw $failure
}finally{if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)};$process.Dispose()}
