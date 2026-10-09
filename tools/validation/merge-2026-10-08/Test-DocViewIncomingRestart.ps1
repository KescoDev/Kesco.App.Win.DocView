<# MERGE-VAL-04 harness-only copy of exact 614c811 Test-DocViewIncomingRestart. Adds bounded menu readiness observation; product/assertions/ownership unchanged. #>
<# Original B13 recovery through main menu after normal process restart; unique private scope, no SQL. #>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ArtifactDirectory,[switch]$ScenarioWorker)
$ErrorActionPreference='Stop'
$tools=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
. "$tools\Write-DocViewUiScenarioState.ps1"
. "$tools\validation\workspace-composition\StandLeaseGuard.ps1"
. "$tools\validation\post-merge\OwnedProcessIdentity.ps1"
if(-not $ScenarioWorker){
    $mutex=[Threading.Mutex]::new($false,'Local\DocView.AgentAB.StandLease');$workerPath=$PSCommandPath
    $null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
    try{
        $acquire={ $held=$false;$abandoned=$false;try{$held=$mutex.WaitOne(0)}catch [Threading.AbandonedMutexException]{$held=$true;$abandoned=$true};[pscustomobject]@{Held=$held;Abandoned=$abandoned} }
        $run={param($case) Invoke-DocViewOwnedUiScenario -ScriptPath $workerPath -ArtifactDirectory (Join-Path $ArtifactDirectory $case) -TimeoutSeconds 300 -StepTimeoutSeconds 65}
        $prove={param($case) Test-DocViewOwnedCaseExit -CaseDirectory (Join-Path $ArtifactDirectory ($case+'-supervisor'))}
        $record={param($receipt) Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'lease-receipt.json') $receipt}
        $null=Invoke-DocViewStandLeaseBatch -Cases @('IncomingRestart') -Acquire $acquire -Release {$mutex.ReleaseMutex()} -GetLiveProcesses {Get-DocViewStandProcessFacts} -RunCase $run -ProveOwnExit $prove -WriteReceipt $record
    }finally{$mutex.Dispose()}
    return
}
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
$script:process=$null;$script:handle=0;$script:version=0
function Step([string]$action){$script:version++;Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'state.json') ([pscustomobject]@{Version=$script:version;LastAction=$action;ExpectedState=$action;WindowHandle=$script:handle})}
function Wait([scriptblock]$condition,[string]$expected){Step $expected;$watch=[Diagnostics.Stopwatch]::StartNew();do{if(& $condition){return};if($script:process.HasExited){throw 'Application exited unexpectedly'};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt 40);throw $expected}
function Window([string]$id){
    $condition=[Windows.Automation.AndCondition]::new([Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$script:process.Id),[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$id))
    $element=[Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Descendants,$condition)
    if($element){return [long]$element.Current.NativeWindowHandle};return 0
}
function Find([string]$id){[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$script:handle).FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$id))}
function Act([string]$action,[string]$id){Step "$action $id";$null=& "$tools\Invoke-DocViewUi.ps1" -Action $action -ProcessId $script:process.Id -WindowHandle $script:handle -AutomationId $id -TimeoutSeconds 8}
function Start-App([bool]$loseReply){
    $info=[Diagnostics.ProcessStartInfo]::new((Join-Path (Get-Location) 'src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'))
    $info.Arguments='--demo';$info.UseShellExecute=$false
    $info.EnvironmentVariables['DOCVIEW_ENVIRONMENT']='Development';$info.EnvironmentVariables['DOCVIEW_LOG_DIRECTORY']=Join-Path $ArtifactDirectory 'logs'
    $info.EnvironmentVariables['DOCVIEW_FULL_PAGE_CACHE_ENABLED']='false'
    $info.EnvironmentVariables['DOCVIEW_DEMO_INCOMING_DIRECTORY']=$incoming
    $info.EnvironmentVariables['DOCVIEW_DEMO_INCOMING_SCOPE']=$scope
    $info.EnvironmentVariables['DOCVIEW_DEMO_INCOMING_LOSE_REPLY']=if($loseReply){'true'}else{'false'}
    $script:process=[Diagnostics.Process]::Start($info);$null=$script:process.Handle
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'owned-process.json') ([pscustomobject]@{Id=$script:process.Id;StartTimeUtcTicks=$script:process.StartTime.ToUniversalTime().Ticks})
    Wait {($script:handle=Window 'DocView.MainWindow') -ne 0} 'main window ready'
    Wait {$menu=Find 'Menu.Folder';$menu -and $menu.Current.IsEnabled} 'folder menu enabled'
}
function Open-Incoming{
    $script:handle=Window 'DocView.MainWindow';Step 'open exact incoming menu'
    (Find 'Menu.Folder').GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    $condition=[Windows.Automation.AndCondition]::new([Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,'Menu.DiskFolder'),[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::MenuItem))
    $menuWatch=[Diagnostics.Stopwatch]::StartNew();$firstObservation=$null
    do {
    $entries=@([Windows.Automation.AutomationElement]::FromHandle([IntPtr]$script:handle).FindAll([Windows.Automation.TreeScope]::Descendants,$condition) | Group-Object { $_.GetRuntimeId() -join ':' } | ForEach-Object { $_.Group[0] })
        if($null -eq $firstObservation){$firstObservation=[pscustomobject]@{Count=$entries.Count;Enabled=@($entries|ForEach-Object {$_.Current.IsEnabled})}}
        if($entries.Count -eq 1 -and $entries[0].Current.IsEnabled){break}
        if($entries.Count -gt 1 -or $menuWatch.Elapsed.TotalSeconds -ge 10){
            Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'menu-observation.json') ([pscustomobject]@{First=$firstObservation;FinalCount=$entries.Count;Enabled=@($entries|ForEach-Object {$_.Current.IsEnabled});ElapsedMs=$menuWatch.Elapsed.TotalMilliseconds;Success=$false})
            throw 'Exact incoming menu unavailable after bounded UI readiness wait'
        }
        Start-Sleep -Milliseconds 40
    } while($true)
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory ('menu-observation-'+$script:version+'.json')) ([pscustomobject]@{First=$firstObservation;FinalCount=$entries.Count;Enabled=@($entries|ForEach-Object {$_.Current.IsEnabled});ElapsedMs=$menuWatch.Elapsed.TotalMilliseconds;Success=$true})
    $entries[0].GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    Wait {($script:handle=Window 'B17.Incoming') -ne 0} 'incoming window opened'
}
function Close-App{
    $script:handle=Window 'B17.Incoming';Act 'invoke' 'B17.Close';Wait {(Window 'B17.Incoming') -eq 0} 'actual incoming/runtime close'
    $script:handle=Window 'DocView.MainWindow';Act 'close' '';Step 'normal main exit'
    if(-not $script:process.WaitForExit(20000) -or $script:process.ExitCode -ne 0){throw 'Main process did not exit normally'}
    $script:process.Dispose();$script:process=$null
}
try{
    $scope=[Guid]::NewGuid().ToString('N');$incoming=Join-Path $ArtifactDirectory 'incoming';$null=New-Item -ItemType Directory -Path $incoming
    $fixture=Join-Path $incoming 'incoming.pdf';Copy-Item -LiteralPath 'C:\docView_migration\TestArchive\v1\0000\00000001.pdf' -Destination $fixture
    $originalHash=(Get-FileHash -LiteralPath $fixture).Hash
    Start-App $true;Open-Incoming
    Wait {(Find 'B17.Status').Current.Name -eq 'Файлы: 1.'} 'private source listed'
    Step 'select one exact incoming row'
    $rows=@((Find 'B17.Files').FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::DataItem)))
    if($rows.Count -ne 1){throw 'Ambiguous incoming row'}
    $rows[0].GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select();Act 'invoke' 'B17.Import'
    Wait {($script:handle=Window 'Save.New.Window') -ne 0} 'actual B13 requisites capture'
    Wait {(Find 'Save.New.NoNumber').Current.IsEnabled} 'requisites ready';Act 'toggle' 'Save.New.NoNumber'
    Step 'select fixture person';$null=& "$tools\Invoke-DocViewUi.ps1" -Action select -ProcessId $script:process.Id -WindowHandle $script:handle -Name 'Тестовый отправитель' -ControlType ListItem -TimeoutSeconds 8
    Act 'invoke' 'Save.New.Accept';Wait {(Window 'Save.Warnings.Window') -ne 0} 'current warnings'
    $saveHandle=$script:handle;$script:handle=Window 'Save.Warnings.Window';Act 'invoke' 'Save.Warnings.Accept';$script:handle=$saveHandle
    Wait {-not (Find 'Save.New.Back').Current.IsOffscreen} 'requisites approved';Act 'invoke' 'Save.New.Accept'
    Wait {(Window 'Save.New.Window') -eq 0} 'capture actually closed';$script:handle=Window 'B17.Incoming'
    Wait {(Find 'B17.Status').Current.Name -like 'Исход неизвестен*'} 'lost reply retains original intent'
    if((Find 'B17.Import').Current.IsEnabled -or (Find 'B17.NewImport').Current.IsEnabled){throw 'Unknown admits a repeated import'}
    Close-App
    $retained=Join-Path $incoming 'incoming.retained';Move-Item -LiteralPath $fixture -Destination $retained
    Start-App $false;Open-Incoming
    Wait {($script:handle=Window 'Save.Recovery.Window') -ne 0} 'original recovery discovered in new process without source name'
    Act 'invoke' 'Save.Recovery.Refresh'
    Wait {(Find 'Save.Recovery.Continue').Current.IsEnabled} 'remaining original completion reviewed'
    Act 'invoke' 'Save.Recovery.Continue';Wait {(Window 'Save.Completion.Window') -ne 0} 'explicit original missing-group approval'
    $recoveryHandle=$script:handle;$script:handle=Window 'Save.Completion.Window';Act 'invoke' 'Save.Completion.Accept';$script:handle=$recoveryHandle
    Wait {(Find 'Save.Recovery.Status').Current.Name -like 'Документ сохранён*'} 'original operation completed without resubmission'
    Act 'invoke' 'Save.Recovery.Close';Wait {(Window 'Save.Recovery.Window') -eq 0} 'actual recovery close'
    $script:handle=Window 'B17.Incoming';Wait {(Find 'B17.Status').Current.Name -eq 'Файлы: 0.'} 'new list admitted only after original result and cleanup'
    Close-App
    if((Get-FileHash -LiteralPath $retained).Hash -ne $originalHash){throw 'Original incoming bytes changed'}
    $archive=Join-Path $env:TEMP ('docview-save-archive-'+$scope)
    $canonical=@(Get-ChildItem -LiteralPath $archive -Recurse -File | Where-Object { $_.Extension -eq '.PDF' -and $_.Directory.Name -ne 'Temp' })
    if($canonical.Count -ne 1){throw 'Recovery published more than one canonical image'}
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$true;NormalProcessExits=2;OriginalCaptureDiscovered=$true;OriginalNameUnavailable=$true;CanonicalImages=1;OriginalPreserved=$true;SqlWrites=0})
}catch{Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$false;FailureType=$_.Exception.GetType().Name;Step=$script:version});throw}
finally{if($script:process){if(-not $script:process.HasExited){$script:process.Kill();$null=$script:process.WaitForExit(5000)};$script:process.Dispose()}}
