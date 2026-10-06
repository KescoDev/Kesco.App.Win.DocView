<# Finite B13 exact-result recovery / same-scope runtime restart / explicit completion GUI.
Injected simulator lost response; no SQL/native mutation. Independent supervisor owns PID/start ticks.
#>
[CmdletBinding()]
param([string]$ArtifactDirectory=(Join-Path $env:TEMP ('docview-save-recovery-ui-'+[guid]::NewGuid().ToString('N'))),
    [switch]$ScenarioWorker,[switch]$Unc=($env:DOCVIEW_TEST_SAVE_UNC -eq '1'),
    [ValidateSet('None','Recovery','Root')][string]$CloseDuringPrompt=$(if($env:DOCVIEW_TEST_SAVE_RECOVERY_CLOSE){$env:DOCVIEW_TEST_SAVE_RECOVERY_CLOSE}else{'None'}))
$ErrorActionPreference='Stop'
if(-not $ScenarioWorker){
    $previous=[Environment]::GetEnvironmentVariable('DOCVIEW_TEST_SAVE_UNC','Process')
    $previousClose=[Environment]::GetEnvironmentVariable('DOCVIEW_TEST_SAVE_RECOVERY_CLOSE','Process')
    try{
        $env:DOCVIEW_TEST_SAVE_UNC=if($Unc){'1'}else{'0'};$env:DOCVIEW_TEST_SAVE_RECOVERY_CLOSE=$CloseDuringPrompt
        & "$PSScriptRoot\Invoke-DocViewUiScenario.ps1" -ScriptPath $PSCommandPath -ArtifactDirectory $ArtifactDirectory -TimeoutSeconds 360 -StepTimeoutSeconds 65
    }finally{
        [Environment]::SetEnvironmentVariable('DOCVIEW_TEST_SAVE_UNC',$previous,'Process')
        [Environment]::SetEnvironmentVariable('DOCVIEW_TEST_SAVE_RECOVERY_CLOSE',$previousClose,'Process')
    }
    return
}
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
. "$PSScriptRoot\Write-DocViewUiScenarioState.ps1"
$null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
$script:version=0;$script:handle=0;$process=$null;$children=[Collections.Generic.List[Diagnostics.Process]]::new();$checks=[Collections.Generic.List[string]]::new()
function Step([string]$Action){$script:version++;Write-Host "GUI save B13: $Action";Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'state.json') ([pscustomobject]@{Version=$script:version;LastAction=$Action;ExpectedState=$Action;WindowHandle=$script:handle})}
function Wait([scriptblock]$Condition,[string]$Expected,[int]$DeadlineSeconds=30){Step $Expected;$watch=[Diagnostics.Stopwatch]::StartNew();do{if(& $Condition){return};if($process.HasExited){throw 'Application exited unexpectedly'};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt $DeadlineSeconds);throw $Expected}
function Window([string]$Id){
    $condition=[Windows.Automation.AndCondition]::new([Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$process.Id),[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))
    $item=[Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Children,$condition)
    if(-not $item){
        $owned=[Windows.Automation.AutomationElement]::RootElement.FindAll([Windows.Automation.TreeScope]::Children,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$process.Id))
        foreach($parent in $owned){$item=$parent.FindFirst([Windows.Automation.TreeScope]::Descendants,$condition);if($item){break}}
    }
    if($item){return [long]$item.Current.NativeWindowHandle};return 0
}
function Find([string]$Id){[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$script:handle).FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))}
function Act([string]$Action,[string]$Id){Step "$Action $Id";$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action $Action -ProcessId $process.Id -WindowHandle $script:handle -AutomationId $Id -TimeoutSeconds 8}
function Snapshot([string]$Name){Step "checkpoint $Name";$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $script:handle -OutputPath (Join-Path $ArtifactDirectory ($Name+'.png')) -TimeoutSeconds 8}
function Picker{
    $condition=[Windows.Automation.AndCondition]::new([Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$process.Id),[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ClassNameProperty,'#32770'))
    $item=[Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Children,$condition)
    if(-not $item){
        $owned=[Windows.Automation.AutomationElement]::RootElement.FindAll([Windows.Automation.TreeScope]::Children,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$process.Id))
        foreach($parent in $owned){$item=$parent.FindFirst([Windows.Automation.TreeScope]::Descendants,$condition);if($item){break}}
    }
    if($item){return [long]$item.Current.NativeWindowHandle};return 0
}
function TrackDecoders{
    foreach($row in @(Get-CimInstance Win32_Process -Filter ('ParentProcessId='+$process.Id))){
        if($row.Name -eq 'DocView.Imaging.Worker.exe' -and -not ($children | Where-Object {$_.Id -eq [int]$row.ProcessId})){
            $child=[Diagnostics.Process]::GetProcessById([int]$row.ProcessId);$null=$child.Handle;$children.Add($child)
        }
    }
}
try{
    $fixture='C:\docView_migration\TestArchive\v1\0000\00000001.pdf';$hash=(Get-FileHash -LiteralPath $fixture -Algorithm SHA256).Hash
    $exe=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'))
    $info=[Diagnostics.ProcessStartInfo]::new($exe);$info.Arguments=if($Unc){'--demo-save-recovery --demo-save-unc'}else{'--demo-save-recovery'};$info.UseShellExecute=$false
    $info.EnvironmentVariables['DOCVIEW_ENVIRONMENT']='Development';$info.EnvironmentVariables['DOCVIEW_LOG_DIRECTORY']=Join-Path $ArtifactDirectory 'logs';$info.EnvironmentVariables['DOCVIEW_FULL_PAGE_CACHE_ENABLED']='false'
    $process=[Diagnostics.Process]::Start($info);$null=$process.Handle
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'owned-process.json') ([pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks})
    Wait {($script:handle=Window 'Save.Stand.Window') -ne 0} 'stand root created' 60
    Wait {(Find 'Save.Stand.New').Current.IsEnabled} 'stand initialized' 50
    if((Find 'Save.Stand.Recovery').Current.IsEnabled){throw 'Recovery was enabled without an actual result'}
    Act 'invoke' 'Save.Stand.New';Wait {($script:handle=Window 'Save.New.Window') -ne 0} 'requisites opened'
    Act 'toggle' 'Save.New.NoNumber'
    Step 'select synthetic person';$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action select -ProcessId $process.Id -WindowHandle $script:handle -Name 'Тестовый отправитель' -ControlType ListItem -TimeoutSeconds 8
    Act 'invoke' 'Save.New.Accept';Wait {(Window 'Save.Warnings.Window') -ne 0} 'save warnings opened'
    $save=$script:handle;$script:handle=Window 'Save.Warnings.Window';Act 'invoke' 'Save.Warnings.Accept';$script:handle=$save
    Wait {(Find 'Save.New.Back').Current.IsOffscreen -eq $false} 'archive options after review'
    Act 'invoke' 'Save.New.PickSource';Wait {(Picker) -ne 0} 'owned source picker opened'
    $picker=Picker;Step 'select synthetic PDF';$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action set-text -ProcessId $process.Id -WindowHandle $picker -AutomationId '1148' -ControlType Edit -Text $fixture -TimeoutSeconds 8
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action invoke -ProcessId $process.Id -WindowHandle $picker -AutomationId '1' -ControlType Button -TimeoutSeconds 8
    Wait {(Picker) -eq 0} 'source picker actually closed';Act 'invoke' 'Save.New.Accept'
    Wait {(Find 'Save.New.Status').Current.Name -match 'не подтверждён'} 'injected lost response remains Unknown' 60
    Snapshot '01-unknown';Act 'close' '';Wait {(Window 'Save.New.Window') -eq 0} 'save view actually closed'
    $script:handle=Window 'Save.Stand.Window';Wait {(Find 'Save.Stand.Recovery').Current.IsEnabled} 'root retains original handle'
    if((Find 'Save.Stand.Status').Current.Name -notmatch 'не подтверждён'){throw 'Root replaced Unknown with closed/success'}
    Snapshot '02-root-unknown';TrackDecoders;Act 'invoke' 'Save.Stand.Reopen'
    Wait {(Find 'Save.Stand.Status').Current.Name -match 'переоткрыт'} 'same-scope runtime reopening completes' 50
    foreach($child in $children){if(-not $child.WaitForExit(5000)){throw 'Original runtime worker remained after reopen'}}
    Act 'invoke' 'Save.Stand.Recovery';Wait {($script:handle=Window 'Save.Recovery.Window') -ne 0} 'exact-result recovery opened'
    if((Find 'Save.Recovery.Continue').Current.IsEnabled){throw 'Completion was enabled before current readonly check'}
    Snapshot '03-recovery-before-check';Act 'invoke' 'Save.Recovery.Refresh'
    Wait {(Find 'Save.Recovery.Continue').Current.IsEnabled} 'readonly check exposes actual missing groups' 50
    $identities=(Find 'Save.Recovery.Identities').Current.Name
    if($identities -notmatch 'Документ: [1-9][0-9]*; изображение: [1-9][0-9]*'){throw 'Actual positive identities were not displayed'}
    Snapshot '04-partial';Act 'invoke' 'Save.Recovery.Continue'
    Wait {($script:handle=Window 'Save.Completion.Window') -ne 0} 'fresh explicit approval prompt opened'
    $details=Find 'Save.Completion.Details'
    if(-not $details -or -not $details.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty,'Лицо: 1'))){throw 'Fresh confirmation did not show the actual missing person identity'}
    Snapshot '05-confirmation';Act 'invoke' 'Save.Completion.Cancel'
    Wait {(Window 'Save.Completion.Window') -eq 0} 'cancelled prompt actually closed'
    $script:handle=Window 'Save.Recovery.Window';Wait {(Find 'Save.Recovery.Continue').Current.IsEnabled} 'cancelled approval retains incomplete state'
    if((Find 'Save.Recovery.Status').Current.Name -notmatch 'отменено'){throw 'Cancellation did not preserve incomplete state'}
    Act 'invoke' 'Save.Recovery.Continue';Wait {(Window 'Save.Completion.Window') -ne 0} 'second fresh review prompt opened'
    if($CloseDuringPrompt -ne 'None'){
        $script:handle=if($CloseDuringPrompt -eq 'Root'){Window 'Save.Stand.Window'}else{Window 'Save.Recovery.Window'}
        TrackDecoders;Act 'close' ''
        if($CloseDuringPrompt -eq 'Recovery'){
            Wait {(Window 'Save.Recovery.Window') -eq 0 -and (Window 'Save.Completion.Window') -eq 0} 'owner cancellation joins actual prompt and recovery closure'
            $script:handle=Window 'Save.Stand.Window';Wait {(Find 'Save.Stand.Recovery').Current.IsEnabled} 'root remains usable after recovery close'
            Act 'invoke' 'Save.Stand.Recovery';Wait {($script:handle=Window 'Save.Recovery.Window') -ne 0} 'same exact operation reopened after prompt close'
            Act 'invoke' 'Save.Recovery.Refresh';Wait {(Find 'Save.Recovery.Continue').Current.IsEnabled} 'closed prompt had no completion effects' 45
            if((Find 'Save.Recovery.Identities').Current.Name -ne $identities){throw 'Reopened recovery retargeted identities'}
            Snapshot '06-cancelled-owner';Act 'close' '';Wait {(Window 'Save.Recovery.Window') -eq 0} 'reopened recovery drains'
            $script:handle=Window 'Save.Stand.Window';Act 'close' ''
        }
        $checks.Add('closing '+$CloseDuringPrompt+' during active approval cancels and joins; no approval/effects')
    }else{
        $script:handle=Window 'Save.Completion.Window';Step 'Escape cancels fresh confirmation'
        $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action key -ProcessId $process.Id -WindowHandle $script:handle -Key ESC -TimeoutSeconds 8
        Wait {(Window 'Save.Completion.Window') -eq 0} 'Escape actually closes without approval'
        $script:handle=Window 'Save.Recovery.Window';Wait {(Find 'Save.Recovery.Continue').Current.IsEnabled} 'Escape retains incomplete state'
        Act 'invoke' 'Save.Recovery.Continue';Wait {($script:handle=Window 'Save.Completion.Window') -ne 0} 'fresh review after Escape opened'
        Act 'close' '';Wait {(Window 'Save.Completion.Window') -eq 0} 'title close is cancellation'
        $script:handle=Window 'Save.Recovery.Window';Wait {(Find 'Save.Recovery.Continue').Current.IsEnabled} 'title close retains incomplete state'
        Act 'invoke' 'Save.Recovery.Continue';Wait {($script:handle=Window 'Save.Completion.Window') -ne 0} 'fresh review after title close opened'
        Act 'invoke' 'Save.Completion.Accept';Wait {(Window 'Save.Completion.Window') -eq 0} 'approved prompt actually closed'
        $script:handle=Window 'Save.Recovery.Window';Wait {(Find 'Save.Recovery.Status').Current.Name -match 'обязательные действия завершены'} 'actual completion result displayed' 50
        if((Find 'Save.Recovery.Continue').Current.IsEnabled){throw 'Terminal completion allowed replay'}
        if((Find 'Save.Recovery.Identities').Current.Name -ne $identities){throw 'Completion changed canonical identities'}
        Snapshot '06-completed';Act 'invoke' 'Save.Recovery.Refresh';Wait {(Find 'Save.Recovery.Refresh').Current.IsEnabled} 'terminal readonly recheck completes' 45
        if((Find 'Save.Recovery.Continue').Current.IsEnabled){throw 'Recheck enabled duplicate completion'}
        TrackDecoders;Act 'close' '';Wait {(Window 'Save.Recovery.Window') -eq 0} 'completed recovery actually closed'
        $script:handle=Window 'Save.Stand.Window';Wait {(Find 'Save.Stand.Status').Current.Name -match 'обязательные действия завершены'} 'root receives exact complete result'
        Act 'close' ''; $checks.Add('fresh explicit approval completes original missing groups; same identities; terminal replay disabled')
    }
    Step 'actual root and decoder exit';if(-not $process.WaitForExit(20000) -or $process.ExitCode -ne 0){throw 'Root did not exit cleanly'}
    foreach($child in $children){if(-not $child.WaitForExit(5000)){throw 'Owned worker remained after root exit'}}
    if((Get-FileHash -LiteralPath $fixture -Algorithm SHA256).Hash -ne $hash){throw 'Original source changed'}
    $checks.Add('Unknown retained; same-scope runtime reopened readonly; source hash unchanged; root/worker clean exit')
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$true;Checks=$checks;Unc=[bool]$Unc;CloseDuringPrompt=$CloseDuringPrompt;InjectedFault=$true;ProductionParity=$false;NativeExitCode=$process.ExitCode})
}catch{
    try{if($process -and -not $process.HasExited){$inspection=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action inspect -ProcessId $process.Id -WindowHandle $script:handle -TimeoutSeconds 5;Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'failure-ui.json') $inspection}}catch{}
    $failure=$_;Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$false;Checks=$checks;Failure=[string]$failure});throw $failure
}finally{
    # Forced cleanup is failure-only and never counted as a successful shutdown. Validate exact process identity first.
    if($process){if(-not $process.HasExited){$actual=[Diagnostics.Process]::GetProcessById($process.Id);try{if($actual.StartTime.ToUniversalTime().Ticks -eq $process.StartTime.ToUniversalTime().Ticks){$process.Kill();$null=$process.WaitForExit(5000)}}finally{$actual.Dispose()}};$process.Dispose()}
    foreach($child in $children){try{if(-not $child.HasExited){$actual=[Diagnostics.Process]::GetProcessById($child.Id);try{if($actual.StartTime.ToUniversalTime().Ticks -eq $child.StartTime.ToUniversalTime().Ticks){$child.Kill();$null=$child.WaitForExit(5000)}}finally{$actual.Dispose()}}}finally{$child.Dispose()}}
}