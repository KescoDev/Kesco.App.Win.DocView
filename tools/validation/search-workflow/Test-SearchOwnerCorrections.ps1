<#
.SYNOPSIS
One connected synthetic membership/work/child owner-close correction scenario under the accepted shared lease.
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
        $null=Invoke-DocViewStandLeaseBatch -Cases @('SearchOwnerCorrections') -Acquire $acquire -Release {$mutex.ReleaseMutex()} -GetLiveProcesses $inventory -RunCase $run -ProveOwnExit $proof -WriteReceipt $record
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
# Read-only host/selection observations. No focus or input is changed by capture.
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class DocViewHostObservation {
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint p);
    [DllImport("user32.dll")] public static extern int GetSystemMetrics(int n);
}
"@
$hostObservations=[Collections.Generic.List[object]]::new()
function CaptureHost([string]$phase){
    $foreground=[DocViewHostObservation]::GetForegroundWindow();$foregroundId=[uint32]0
    $null=[DocViewHostObservation]::GetWindowThreadProcessId($foreground,[ref]$foregroundId)
    $folder=Find 'Folder.1.11';$selected=@()
    $items=$root.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::TreeItem))
    foreach($item in $items){
        $pattern=$null
        if($item.TryGetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern,[ref]$pattern) -and $pattern.Current.IsSelected){$selected+= $item.Current.AutomationId}
    }
    $hostObservations.Add([pscustomobject]@{
        Phase=$phase;Utc=[DateTime]::UtcNow.ToString('o');ForegroundId=$foregroundId
        ForegroundIsOwned=($foregroundId -eq $process.Id);ForegroundIsMain=($foreground.ToInt64() -eq $main)
        OwnerFolderSelected=$folder.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected
        SelectedTreeIds=$selected;RefreshEnabled=(Find 'Archive.Refresh').Current.IsEnabled
        AppSession=$process.SessionId;HelperSession=[Diagnostics.Process]::GetCurrentProcess().SessionId
        RemoteSession=([DocViewHostObservation]::GetSystemMetrics(0x1000) -ne 0)
    })
    Write-DocViewScenarioJson (Join-Path $artifact 'host-selection-observations.json') @($hostObservations.ToArray())
}
function MainReady{
    $script:handle=$main
    Wait {(Find 'Archive.Refresh').Current.IsEnabled} 'owned main queue ready'
}
function Expand([string]$id){
    Step "expand $id"
    if($id.StartsWith('Menu.')){CaptureHost ('before focus '+$id);Act 'focus' $id;CaptureHost ('after focus '+$id)}
    (Find $id).GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
}
function Menu([string]$group,[string]$id){
    Expand $group
    Wait {$null -ne (Find $id)} "visible $id"
    $item=Find $id
    $folder=Find 'Folder.1.11'
    Write-DocViewScenarioJson (Join-Path $artifact 'owner-command-state.json') ([pscustomobject]@{
        SelectedOwnerFolder=$folder.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected
        RefreshEnabled=(Find 'Archive.Refresh').Current.IsEnabled
        SharedAccessEnabled=$item.Current.IsEnabled
        OpenMembership=($null -ne (Find 'SharedMembership.Window'))
        OpenLookup=($null -ne (Find 'Lookup.Window'))
        Utc=[DateTime]::UtcNow.ToString('o')
    })
    if(-not $item.Current.IsEnabled){
        CaptureHost 'disabled owner command'
        $null=& "$tools\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $main -OutputPath (Join-Path $artifact 'owner-command-failure.png') -TimeoutSeconds 8
        throw 'Captured owner command disabled'
    }
    Step "invoke captured menu $id"
    $item.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
}
. "$tools\validation\combined\Resolve-ScenarioCommand.ps1"
function OpenWork{
    # Closing a child can restore the previously focused folder on this host. Re-enter
    # the actual synthetic work root and await its row; never reuse a vanished peer.
    Step 'focus exact work root before current-document command'
    (Find 'Folder.1.0').SetFocus()
    Act 'select' 'Folder.1.0'
    MainReady
    Wait {$null -ne (Find 'Document.1')} 'current synthetic work row available'
    Step 'focus and select exact current work row'
    (Find 'Archive.Documents').SetFocus()
    $row=Find 'Document.1'
    if(-not $row){throw 'Current work row disappeared after owned grid focus'}
    $row.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
    MainReady
    Step 'invoke actual source menu work command'
    $command=Get-DocViewScenarioCommand $root 'Archive.WorkPlaces' $process.Id
    Wait {$command.Current.IsEnabled} 'actual current-document work menu command ready'
    $command.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    Dialog 'DocumentWork.Window'
}
try{
    $exe=[IO.Path]::GetFullPath((Join-Path $tools '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'))
    $start=[Diagnostics.ProcessStartInfo]::new($exe,'--demo');$start.UseShellExecute=$false
    $start.EnvironmentVariables['DOCVIEW_ENVIRONMENT']='Development'
    $start.EnvironmentVariables['DOCVIEW_LOG_DIRECTORY']=Join-Path $artifact 'logs'
    $start.EnvironmentVariables.Remove('DOCVIEW_WEB_FORM_FALLBACK');$start.EnvironmentVariables.Remove('DOCVIEW_WEB_ALLOWED_ORIGINS')
    Step 'launch owned readiness diagnostic';$script:process=[Diagnostics.Process]::Start($start);Register $process 'Application'
    Write-DocViewScenarioJson (Join-Path $artifact 'owned-process.json') ([pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks})
    Wait {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'owned main HWND'
    $main=[long]$process.MainWindowHandle;$script:handle=$main;$script:root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$main)
    Wait {$null -ne (Find 'Document.1')} 'synthetic initial work read';MainReady
    Act 'select' 'SharedFolder.Root';Expand 'SharedFolder.Root'
    Wait {$null -ne (Find 'SharedFolder.3.301')} 'shared root lazy read'
    Expand 'SharedFolder.3.301';Wait {$null -ne (Find 'SharedFolder.3.302')} 'full access child available'
    Act 'select' 'SharedFolder.3.302';MainReady
    Expand 'Menu.Document';Wait {$null -ne (Find 'SharedFolder.Add')} 'membership command visible'
    Step 'invoke captured membership menu'
    (Find 'SharedFolder.Add').GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    Dialog 'SharedMembership.Window'
    Wait {(Find 'SharedMembership.Ids' $dialog).Current.IsEnabled} 'membership initial read ready'
    Act 'invoke' 'SharedMembership.Close'
    Wait {$null -eq (Find 'SharedMembership.Window')} 'membership actual close';MainReady
    $checks.Add('membership-close-releases-owner')
    Step 'focus exact owned work root';(Find 'Folder.1.0').SetFocus()
    Act 'select' 'Folder.1.0';MainReady;Wait {$null -ne (Find 'Document.1')} 'original work page ready'
    Act 'select' 'Document.1';MainReady;OpenWork
    Wait {(Find 'DocumentWork.Load' $dialog).Current.IsEnabled} 'document work initial read drained'
    Act 'invoke' 'DocumentWork.Close'
    Wait {$null -eq (Find 'DocumentWork.Window')} 'document work actual normal close';MainReady
    $checks.Add('normal-document-work-close-releases-owner')
    OpenWork
    Wait {$null -ne (Find 'MoveTarget.1.11' $dialog)} 'document work destinations loaded'
    Act 'select' 'MoveTarget.1.11'
    Wait {(Find 'DocumentWork.CreateFolder' $dialog).Current.IsEnabled} 'captured own folder target available'
    Act 'invoke' 'DocumentWork.CreateFolder';Dialog 'FolderCreate.Window'
    Step 'capture owned child before shutdown'
    $null=& "$tools\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $artifact 'owned-folder-child.png') -TimeoutSeconds 8
    Act 'close' '' '' $main;Step 'actual owner work and folder child exits'
    if(-not $process.WaitForExit(15000) -or $process.ExitCode -ne 0){throw 'Owner did not exit normally'}
    $checks.Add('owner-shutdown-joins-work-and-folder-child')
    Write-DocViewScenarioJson (Join-Path $artifact 'result.json') ([pscustomobject]@{Scenario='A-DEV-06 owner corrections';Success=$true;Checks=@($checks.ToArray());ProductionParity=$false;DatabaseWritePerformed=$false})
}catch{
    Write-DocViewScenarioJson (Join-Path $artifact 'result.json') ([pscustomobject]@{Scenario='A-DEV-06 owner corrections';Success=$false;FailureType=$_.Exception.GetType().Name;Checks=@($checks.ToArray());ProductionParity=$false})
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
