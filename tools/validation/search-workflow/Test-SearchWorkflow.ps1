<#
.SYNOPSIS
One connected synthetic search/linked-selection/Edit/reopen/owner-close scenario under the accepted shared lease.
.DESCRIPTION
No SQL, fixture mutation, browser/native activation or shared-tool changes. Fail-closed inventories are retained.
The independent existing supervisor bounds worker/UIA waits. All application/decoder identities and actual exits
are recorded; the parent verifies their absence before declaring the stand reusable. Artifacts stay in TEMP.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ArtifactDirectory,[switch]$ScenarioWorker)
$ErrorActionPreference='Stop'
$tools=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$artifact=[IO.Path]::GetFullPath($ArtifactDirectory)
$tempRoot=[IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')+'\'
if(-not $artifact.StartsWith($tempRoot,[StringComparison]::OrdinalIgnoreCase)){throw 'Private TEMP artifact directory required.'}
$null=New-Item -ItemType Directory -Path $artifact -Force
. "$tools\Write-DocViewUiScenarioState.ps1"
. "$PSScriptRoot\..\workspace-composition\StandLeaseGuard.ps1"
if(-not $ScenarioWorker){
    $mutex=[Threading.Mutex]::new($false,('Local\DocView.Run.'+[guid]::NewGuid().ToString('N')))
    $workerScript=$PSCommandPath;$inventories=[Collections.Generic.List[object]]::new()
    try{
        $acquire={try{[pscustomobject]@{Held=$mutex.WaitOne(0);Abandoned=$false}}catch [Threading.AbandonedMutexException]{[pscustomobject]@{Held=$true;Abandoned=$true}}}
        $inventory={
            $facts=@(Get-DocViewStandProcessFacts -GuiSessionOnly)
            $inventories.Add([pscustomobject]@{Utc=[DateTime]::UtcNow.ToString('o');RelevantProcesses=$facts})
            Write-DocViewScenarioJson (Join-Path $artifact 'process-inventory.json') @($inventories.ToArray())
            $facts
        }
        $run={param($case) & "$tools\Invoke-DocViewUiScenario.ps1" -ScriptPath $workerScript -ArtifactDirectory (Join-Path $artifact $case) -TimeoutSeconds 420 -StepTimeoutSeconds 60}
        $proof={param($case) Test-DocViewOwnedCaseExit -CaseDirectory (Join-Path $artifact $case)}
        $record={param($receipt) Write-DocViewScenarioJson (Join-Path $artifact 'lease-batch-receipt.json') $receipt}
        $null=Invoke-DocViewStandLeaseBatch -Cases @('SearchWorkflow') -Acquire $acquire -Release {$mutex.ReleaseMutex()} -GetLiveProcesses $inventory -RunCase $run -ProveOwnExit $proof -WriteReceipt $record
    }finally{$mutex.Dispose()}
    return
}
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
$script:process=$null;$script:handle=0;$script:root=$null;$script:version=0
$owned=[Collections.Generic.List[Diagnostics.Process]]::new();$identities=[Collections.Generic.List[object]]::new()
$checks=[Collections.Generic.List[string]]::new();$exits=[Collections.Generic.List[object]]::new()
function Register([Diagnostics.Process]$instance,[string]$kind){
    $null=$instance.Handle;$owned.Add($instance)
    $identities.Add([pscustomobject]@{Id=$instance.Id;StartTimeUtcTicks=$instance.StartTime.ToUniversalTime().Ticks;Executable=$instance.Path;Kind=$kind})
    Write-DocViewScenarioJson (Join-Path $artifact 'owned-runtime-identities.json') @($identities.ToArray())
}
function TrackChildren{
    if(-not $process -or $process.HasExited){return}
    foreach($entry in @(Get-CimInstance Win32_Process -Filter ('ParentProcessId='+$process.Id))){
        if($entry.Name -ne 'DocView.Imaging.Worker.exe' -or $owned.Id -contains [int]$entry.ProcessId){continue}
        $instance=[Diagnostics.Process]::GetProcessById([int]$entry.ProcessId);Register $instance 'Decoder'
    }
}
function Step([string]$name){
    $script:version++;Write-Host $name
    Write-DocViewScenarioJson (Join-Path $artifact 'state.json') ([pscustomobject]@{Version=$version;LastAction=$name;ExpectedState=$name;WindowHandle=$handle})
}
function Find([string]$id,$scope=$script:root){
    if($null -eq $scope){return $null}
    $scope.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$id))
}
function Wait([scriptblock]$condition,[string]$expected){
    Step $expected;$watch=[Diagnostics.Stopwatch]::StartNew()
    do{if($process.HasExited){throw 'Owned application exited unexpectedly'};TrackChildren;if(& $condition){return};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt 30)
    throw 'Expected synthetic state was not reached within deadline'
}
function Dialog([string]$id,$scope=$script:root){
    Wait {$script:dialog=Find $id $scope;$dialog -and -not $dialog.Current.IsOffscreen} "visible $id"
    $script:handle=[long]$dialog.Current.NativeWindowHandle
}
function Act([string]$action,[string]$id,[string]$text='',[long]$window=$script:handle){
    Step "$action $id"
    $null=& "$tools\Invoke-DocViewUi.ps1" -Action $action -ProcessId $process.Id -WindowHandle $window -AutomationId $id -Text $text -TimeoutSeconds 8
}
function Ready{Wait {(Find 'Found.Search' $dialog).Current.IsEnabled} 'owned search ready'}
function Choose{
    Act 'invoke' 'Found.Linked.Choose';Dialog 'Found.Window' $linked;Ready
    $script:retainedSummary=(Find 'Found.Summary' $dialog).Current.Name
    Act 'invoke' 'Found.Search';Dialog 'Found.Decision.Window' $linked;Act 'invoke' 'Found.Decision.Yes'
    Dialog 'Found.DocumentPicker.Window' $linked
    Wait {$null -ne (Find 'Found.DocumentPicker.Document.1001' $dialog)} 'bounded picker page'
}
try{
    $exe=[IO.Path]::GetFullPath((Join-Path $tools '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'))
    $start=[Diagnostics.ProcessStartInfo]::new($exe,'--demo');$start.UseShellExecute=$false
    $start.EnvironmentVariables['DOCVIEW_ENVIRONMENT']='Development'
    $start.EnvironmentVariables['DOCVIEW_LOG_DIRECTORY']=Join-Path $artifact 'logs'
    $start.EnvironmentVariables.Remove('DOCVIEW_WEB_FORM_FALLBACK');$start.EnvironmentVariables.Remove('DOCVIEW_WEB_ALLOWED_ORIGINS')
    Step 'launch owned synthetic search';$script:process=[Diagnostics.Process]::Start($start);Register $process 'Application'
    Write-DocViewScenarioJson (Join-Path $artifact 'owned-process.json') ([pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks})
    Wait {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'owned main HWND'
    $main=[long]$process.MainWindowHandle;$script:handle=$main;$script:root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$main)
    Wait {(Find 'Archive.SearchFound').Current.IsEnabled} 'main search available'
    Act 'invoke' 'Archive.SearchFound';Dialog 'Found.Window';Ready;Act 'select' 'Found.Category.6';Ready
    (Find 'Found.Option.СвязанСДокументом' $dialog).GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle()
    Dialog 'Found.Linked.Window';$linked=$dialog;Act 'set-text' 'Found.Linked.Text' '';Choose
    Act 'select' 'Found.DocumentPicker.Document.1001';Act 'select' 'Found.DocumentPicker.Document.1002'
    Wait {(Find 'Found.DocumentPicker.OK' $dialog).Current.IsEnabled} 'latest card ready'
    Act 'invoke' 'Found.DocumentPicker.Open';Dialog 'Document.Window';Act 'close' ''
    Dialog 'Found.DocumentPicker.Window' $linked
    Act 'invoke' 'Found.DocumentPicker.Refresh'
    Wait {$null -ne (Find 'Found.DocumentPicker.Document.1001' $dialog) -and -not (Find 'Found.DocumentPicker.OK' $dialog).Current.IsEnabled} 'refresh clears selection'
    Act 'select' 'Found.DocumentPicker.Document.1001';Wait {(Find 'Found.DocumentPicker.OK' $dialog).Current.IsEnabled} 'current revalidated card'
    Step 'capture synchronized picker'
    $null=& "$tools\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $artifact 'picker.png') -TimeoutSeconds 8
    Act 'invoke' 'Found.DocumentPicker.Edit';Dialog 'Found.Window' $linked;Ready
    if((Find 'Found.Summary' $dialog).Current.Name -ne $retainedSummary){throw 'Edit changed retained synthetic query summary'}
    $checks.Add('latest-choice-new-window-refresh-edit-retained-query')
    Act 'invoke' 'Found.Search';Dialog 'Found.Decision.Window' $linked;Act 'invoke' 'Found.Decision.Yes'
    Dialog 'Found.DocumentPicker.Window' $linked;Act 'invoke' 'Found.DocumentPicker.Cancel'
    Dialog 'Found.Linked.Window';$linked=$dialog;Choose
    $checks.Add('synchronous-picker-cancel-and-reopen')
    Act 'close' '' '' $main;Step 'actual owner and nested picker exits'
    if(-not $process.WaitForExit(15000) -or $process.ExitCode -ne 0){throw 'Owner did not exit normally'}
    $checks.Add('owner-shutdown-drains-nested-picker')
    Write-DocViewScenarioJson (Join-Path $artifact 'result.json') ([pscustomobject]@{Scenario='A-DEV-06 synthetic search';Success=$true;Checks=@($checks.ToArray());ProductionParity=$false})
}catch{
    Write-DocViewScenarioJson (Join-Path $artifact 'result.json') ([pscustomobject]@{Scenario='A-DEV-06 synthetic search';Success=$false;FailureType=$_.Exception.GetType().Name;Checks=@($checks.ToArray());ProductionParity=$false})
    throw
}finally{
    $proven=$true
    foreach($instance in $owned){
        try{
            if(-not $instance.HasExited){$instance.Kill()}
            $observation=Get-DocViewOwnedExitObservation -Owned $instance -Kind $(if($instance.Id -eq $process.Id){'Application'}else{'Decoder'})
            $exits.Add($observation);if(-not $observation.Exited){$proven=$false}
        }catch{$proven=$false}
    }
    Write-DocViewScenarioJson (Join-Path $artifact 'owned-exit-observations.json') ([pscustomobject]@{OwnExitProven=$proven;Processes=@($exits.ToArray())})
    foreach($instance in $owned){$instance.Dispose()}
}
