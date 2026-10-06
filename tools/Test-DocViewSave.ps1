<#
.SYNOPSIS
Finite supervised standalone new-document save and actual process/worker shutdown.
.DESCRIPTION
Uses a synthetic PDF and the already marked local/UNC simulator archive. No SQL,
schema checks or native save RPC. Forced cleanup and unexpected open forms fail.
#>
[CmdletBinding()]
param([string]$ArtifactDirectory=(Join-Path $env:TEMP ('docview-save-ui-'+[guid]::NewGuid().ToString('N'))),[switch]$ScenarioWorker,
    [switch]$Unc=($env:DOCVIEW_TEST_SAVE_UNC -eq '1'),[switch]$Fax=($env:DOCVIEW_TEST_SAVE_FAX -eq '1'))
$ErrorActionPreference='Stop'
if(-not $ScenarioWorker){
    $previous=[Environment]::GetEnvironmentVariable('DOCVIEW_TEST_SAVE_UNC','Process')
    $previousFax=[Environment]::GetEnvironmentVariable('DOCVIEW_TEST_SAVE_FAX','Process')
    try{$env:DOCVIEW_TEST_SAVE_UNC=if($Unc){'1'}else{'0'};$env:DOCVIEW_TEST_SAVE_FAX=if($Fax){'1'}else{'0'};& "$PSScriptRoot\Invoke-DocViewUiScenario.ps1" -ScriptPath $PSCommandPath -ArtifactDirectory $ArtifactDirectory -TimeoutSeconds 300 -StepTimeoutSeconds 65}
    finally{[Environment]::SetEnvironmentVariable('DOCVIEW_TEST_SAVE_UNC',$previous,'Process');[Environment]::SetEnvironmentVariable('DOCVIEW_TEST_SAVE_FAX',$previousFax,'Process')}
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
try{
    $fixture='C:\docView_migration\TestArchive\v1\0000\00000001.pdf'
    $hash=(Get-FileHash -LiteralPath $fixture -Algorithm SHA256).Hash
    $exe=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'))
    $info=[Diagnostics.ProcessStartInfo]::new($exe);$info.Arguments=if($Unc){'--demo-save-unc'}else{'--demo-save'};$info.UseShellExecute=$false
    $info.EnvironmentVariables['DOCVIEW_ENVIRONMENT']='Development';$info.EnvironmentVariables['DOCVIEW_LOG_DIRECTORY']=Join-Path $ArtifactDirectory 'logs';$info.EnvironmentVariables['DOCVIEW_FULL_PAGE_CACHE_ENABLED']='false'
    $process=[Diagnostics.Process]::Start($info);$null=$process.Handle
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'owned-process.json') ([pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks})
    Wait {($script:handle=Window 'Save.Stand.Window') -ne 0} 'stand root created' 60
    Wait {(Find 'Save.Stand.New').Current.IsEnabled} 'stand initialized' 50
    Snapshot '01-root'
    if($Fax){
        Act 'invoke' 'Save.Stand.OpenFax'
        Wait {(Picker) -ne 0 -or (Window 'Editor.Window') -ne 0} 'fax picker or registered editor opened' 45
        if((Picker) -ne 0){
            $picker=Picker;Step 'select explicit synthetic fax PDF';$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action set-text -ProcessId $process.Id -WindowHandle $picker -AutomationId '1148' -ControlType Edit -Text $fixture -TimeoutSeconds 8
            $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action invoke -ProcessId $process.Id -WindowHandle $picker -AutomationId '1' -ControlType Button -TimeoutSeconds 8
        }
        Wait {($script:handle=Window 'Editor.Window') -ne 0} 'actual acquisition editor created' 45
        Wait {(Find 'Editor.RotateRight').Current.IsEnabled} 'acquisition editor ready' 45
        Act 'invoke' 'Editor.RotateRight';Wait {(Find 'Editor.Undo').Current.IsEnabled} 'acquisition graph becomes dirty'
        Snapshot 'fax-dirty';$editor=$script:handle;$script:handle=Window 'Save.Stand.Window';Act 'close' ''
        Wait {($script:handle=Window 'Editor.Draft.Window') -ne 0} 'root shutdown reviews actual acquisition draft'
        Act 'invoke' 'Editor.Draft.Cancel';Wait {(Window 'Editor.Draft.Window') -eq 0} 'cancelled root review closes prompt'
        $script:handle=$editor;Wait {(Find 'Editor.RotateRight').Current.IsEnabled} 'cancelled root close preserves usable dirty editor'
        Act 'close' '';Wait {($script:handle=Window 'Editor.Draft.Window') -ne 0} 'editor close reviews same draft'
        Act 'invoke' 'Editor.Draft.Discard';Wait {(Window 'Editor.Window') -eq 0} 'explicit discard actually closes acquisition view'
        $script:handle=Window 'Save.Stand.Window';$checks.Add('shared acquisition dirty close cancellation retains owner; explicit discard closes actual child')
    }else{
    Act 'invoke' 'Save.Stand.New'
    Wait {($script:handle=Window 'Save.New.Window') -ne 0} 'narrow requisites window created'
    Snapshot '02-requisites'
    Act 'toggle' 'Save.New.NoNumber'
    Step 'select synthetic person';$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action select -ProcessId $process.Id -WindowHandle $script:handle -Name 'Тестовый отправитель' -ControlType ListItem -TimeoutSeconds 8
    Act 'invoke' 'Save.New.Accept'
    Wait {(Window 'Save.Warnings.Window') -ne 0} 'explicit typed warnings opened'
    $save=$script:handle;$script:handle=Window 'Save.Warnings.Window';Snapshot '03-warnings';Act 'invoke' 'Save.Warnings.Accept';$script:handle=$save
    Wait {(Find 'Save.New.Back').Current.IsOffscreen -eq $false} 'expanded archive options after review'
    Snapshot '04-options'
    Act 'invoke' 'Save.New.PickSource';Wait {(Picker) -ne 0} 'owned native file picker opened'
    $picker=Picker;Step 'cancel picker';$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action key -ProcessId $process.Id -WindowHandle $picker -Key ESC -TimeoutSeconds 8
    Wait {(Picker) -eq 0} 'cancelled picker actually closed';$checks.Add('picker cancellation retains save form')
    Act 'invoke' 'Save.New.PickSource';Wait {(Picker) -ne 0} 'second explicit picker opened'
    $picker=Picker;Step 'select synthetic PDF';$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action set-text -ProcessId $process.Id -WindowHandle $picker -AutomationId '1148' -ControlType Edit -Text $fixture -TimeoutSeconds 8
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action invoke -ProcessId $process.Id -WindowHandle $picker -AutomationId '1' -ControlType Button -TimeoutSeconds 8
    Wait {(Picker) -eq 0} 'selected picker actually closed'
    Act 'invoke' 'Save.New.Accept'
    Wait {(Window 'Save.New.Window') -eq 0} 'complete save receipt closes actual child' 60
    $script:handle=Window 'Save.Stand.Window';Snapshot '05-saved'
    if((Find 'Save.Stand.Status').Current.Name -notmatch 'сохран'){throw 'Root did not report a save outcome'}
    $checks.Add('one complete simulator new-document save')
    }
    foreach($row in @(Get-CimInstance Win32_Process -Filter ('ParentProcessId='+$process.Id))){if($row.Name -eq 'DocView.Imaging.Worker.exe'){$child=[Diagnostics.Process]::GetProcessById([int]$row.ProcessId);$null=$child.Handle;$children.Add($child)}}
    Act 'close' '';Step 'actual root and decoder exit';if(-not $process.WaitForExit(20000) -or $process.ExitCode -ne 0){throw 'Stand owner did not exit cleanly'}
    foreach($child in $children){if(-not $child.WaitForExit(5000)){throw 'Owned decoder remained after root exit'}}
    if((Get-FileHash -LiteralPath $fixture -Algorithm SHA256).Hash -ne $hash){throw 'Original synthetic source changed'}
    $checks.Add('source hash unchanged; actual root and tracked decoder exit')
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$true;Checks=$checks;Unc=[bool]$Unc;Fax=[bool]$Fax;ProductionParity=$false})
}catch{
    try{$inspection=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action inspect -ProcessId $process.Id -WindowHandle $script:handle -TimeoutSeconds 5;Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'failure-ui.json') $inspection}catch{}
    $failure=$_;Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$false;Checks=$checks;Failure=[string]$failure});throw $failure
}finally{
    if($process){if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)};$process.Dispose()}
    foreach($child in $children){try{if(-not $child.HasExited){$child.Kill();$null=$child.WaitForExit(5000)}}finally{$child.Dispose()}}
}
