<# Connected merge/document/electronic-data reviews; catalog/hash preserved, no native SQL. #>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ArtifactDirectory,[switch]$ScenarioWorker)
$ErrorActionPreference='Stop'
$tools=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
. "$tools\Write-DocViewUiScenarioState.ps1"
. "$tools\validation\workspace-composition\StandLeaseGuard.ps1"
. "$tools\validation\post-merge\OwnedProcessIdentity.ps1"
if(-not $ScenarioWorker){
    $mutex=[Threading.Mutex]::new($false,('Local\DocView.Run.'+[guid]::NewGuid().ToString('N')));$workerPath=$PSCommandPath
    $null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
    try{
        $acquire={ $held=$false;$abandoned=$false;try{$held=$mutex.WaitOne(0)}catch [Threading.AbandonedMutexException]{$held=$true;$abandoned=$true};[pscustomobject]@{Held=$held;Abandoned=$abandoned} }
        $run={param($case) Invoke-DocViewOwnedUiScenario -ScriptPath $workerPath -ArtifactDirectory (Join-Path $ArtifactDirectory $case) -TimeoutSeconds 360 -StepTimeoutSeconds 65}
        $prove={param($case) Test-DocViewOwnedCaseExit -CaseDirectory (Join-Path $ArtifactDirectory ($case+'-supervisor'))}
        $record={param($receipt) Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'lease-receipt.json') $receipt}
        $null=Invoke-DocViewStandLeaseBatch -Cases @('ArchiveReview') -Acquire $acquire -Release {$mutex.ReleaseMutex()} -GetLiveProcesses {Get-DocViewStandProcessFacts} -RunCase $run -ProveOwnExit $prove -WriteReceipt $record
    }finally{$mutex.Dispose()}
    return
}
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
$script:version=0;$script:handle=0;$process=$null
function Step([string]$Action){$script:version++;Write-Host "Archive review: $Action";Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'state.json') ([pscustomobject]@{Version=$script:version;LastAction=$Action;ExpectedState=$Action;WindowHandle=$script:handle})}
function Wait([scriptblock]$Condition,[string]$Expected,[int]$DeadlineSeconds=30){Step $Expected;$watch=[Diagnostics.Stopwatch]::StartNew();do{if(& $Condition){return};if($process.HasExited){throw 'Application exited unexpectedly'};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt $DeadlineSeconds);throw $Expected}
function Window([string]$Id){
    $condition=[Windows.Automation.AndCondition]::new([Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$process.Id),[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))
    $item=[Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Children,$condition)
    if(-not $item){$owned=[Windows.Automation.AutomationElement]::RootElement.FindAll([Windows.Automation.TreeScope]::Children,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$process.Id));foreach($parent in $owned){$item=$parent.FindFirst([Windows.Automation.TreeScope]::Descendants,$condition);if($item){break}}}
    if($item){return [long]$item.Current.NativeWindowHandle};return 0
}
function Find([string]$Id){[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$script:handle).FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))}
function Act([string]$Action,[string]$Id){Step "$Action $Id";$null=& "$tools\Invoke-DocViewUi.ps1" -Action $Action -ProcessId $process.Id -WindowHandle $script:handle -AutomationId $Id -TimeoutSeconds 8}
function Snapshot([string]$Name){Step "checkpoint $Name";$null=& "$tools\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $script:handle -OutputPath (Join-Path $ArtifactDirectory ($Name+'-'+$script:version+'.png')) -TimeoutSeconds 8}
function Picker{
    $condition=[Windows.Automation.AndCondition]::new([Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$process.Id),[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ClassNameProperty,'#32770'))
    $item=[Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Children,$condition)
    if(-not $item){$owned=[Windows.Automation.AutomationElement]::RootElement.FindAll([Windows.Automation.TreeScope]::Children,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$process.Id));foreach($parent in $owned){$item=$parent.FindFirst([Windows.Automation.TreeScope]::Descendants,$condition);if($item){break}}}
    if($item){return [long]$item.Current.NativeWindowHandle};return 0
}
function PickerControl([string]$Id){
    $native=Picker;if(-not $native){return $null}
    [Windows.Automation.AutomationElement]::FromHandle([IntPtr]$native).FindFirst([Windows.Automation.TreeScope]::Descendants,
        [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))
}
function SaveForm([bool]$PickSource,[string]$SourceCheckpoint='01-seed-options'){
    Wait {($script:handle=Window 'Save.New.Window') -ne 0} 'save requisites opened'
    Act 'toggle' 'Save.New.NoNumber';Step 'select synthetic person'
    $null=& "$tools\Invoke-DocViewUi.ps1" -Action select -ProcessId $process.Id -WindowHandle $script:handle -Name 'Тестовый отправитель' -ControlType ListItem -TimeoutSeconds 8
    Act 'invoke' 'Save.New.Accept';Wait {(Window 'Save.Warnings.Window') -ne 0} 'typed warnings opened'
    $save=$script:handle;$script:handle=Window 'Save.Warnings.Window';Act 'invoke' 'Save.Warnings.Accept';$script:handle=$save
    Wait {-not (Find 'Save.New.Back').Current.IsOffscreen} 'archive options displayed'
    if($PickSource){
        Act 'invoke' 'Save.New.PickSource';Wait {(Picker) -ne 0} 'owned source picker opened'
        Wait {$entry=PickerControl '1148';$entry -and $entry.Current.IsEnabled} 'native filename input ready'
        $picker=Picker;Step 'select marked synthetic PDF'
        $null=& "$tools\Invoke-DocViewUi.ps1" -Action set-text -ProcessId $process.Id -WindowHandle $picker -AutomationId '1148' -ControlType Edit -Text $fixture -TimeoutSeconds 8
        Wait {$open=PickerControl '1';$open -and $open.Current.IsEnabled} 'native open button ready after filename validation'
        Step 'accept explicit synthetic source'
        $null=& "$tools\Invoke-DocViewUi.ps1" -Action invoke -ProcessId $process.Id -WindowHandle $picker -AutomationId '1' -ControlType Button -TimeoutSeconds 8
        Wait {(Picker) -eq 0} 'picker actually closed'
    }elseif((Find 'Save.New.PickSource').Current.IsEnabled){throw 'Editing capture admitted unrelated source picker'}
    Snapshot $(if($PickSource){$SourceCheckpoint}else{'04-selected-options'})
    Act 'invoke' 'Save.New.Accept'
}
function SelectRow([string]$Grid,[int]$Index){
    Step "select exact bounded $Grid row $Index"
    $items=(Find $Grid).FindAll([Windows.Automation.TreeScope]::Children,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::DataItem))
    if($Index -lt 0 -or $Index -ge $items.Count){throw 'Captured target row is unavailable'}
    $items[$Index].GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
}

function AcceptTarget([int]$Row){
    Wait {($script:handle=Window 'Save.Target.Window') -ne 0} 'bounded target chooser opened'
    Wait {(Find 'Save.Target.Documents').Current.IsEnabled} 'document rows ready'
    SelectRow 'Save.Target.Documents' $Row
    Wait {(Find 'Save.Target.Accept').Current.IsEnabled} 'selected image metadata ready'
    SelectRow 'Save.Target.Images' 0;Act 'invoke' 'Save.Target.Accept'
    Wait {(Window 'Save.Target.Window') -eq 0} 'target chooser actually closed'
    $script:handle=Window 'Save.Stand.Window'
}
function CloseReview{
    $script:handle=Window 'Save.ArchiveReview.Window';Act 'invoke' 'Save.ArchiveReview.Cancel'
    Wait {(Window 'Save.ArchiveReview.Window') -eq 0} 'review commands and actual HWND drained'
    $script:handle=Window 'Save.Stand.Window'
    Wait {(Find 'Save.Stand.Merge').Current.IsEnabled} 'root observes completed review command'
}
try{
    $fixture='C:\docView_migration\TestArchive\v1\0000\00000001.pdf';$originalHash=(Get-FileHash -LiteralPath $fixture).Hash
    $scope=[Guid]::NewGuid().ToString('N')
    $info=[Diagnostics.ProcessStartInfo]::new([IO.Path]::GetFullPath((Join-Path $tools '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe')))
    $info.Arguments='--demo-save';$info.UseShellExecute=$false
    $info.EnvironmentVariables['DOCVIEW_ENVIRONMENT']='Development';$info.EnvironmentVariables['DOCVIEW_LOG_DIRECTORY']=Join-Path $ArtifactDirectory 'logs'
    $info.EnvironmentVariables['DOCVIEW_FULL_PAGE_CACHE_ENABLED']='false';$info.EnvironmentVariables['DOCVIEW_SAVE_SUBSET_SCOPE']=$scope
    $info.EnvironmentVariables['DOCVIEW_SAVE_SUBSET_RESPONSE_LOSS']='None';$info.EnvironmentVariables['DOCVIEW_SAVE_RENDITION_RESPONSE_LOSS']='None';$info.EnvironmentVariables['DOCVIEW_SAVE_IMAGE_RESPONSE_LOSS']='None'
    $process=[Diagnostics.Process]::Start($info);$null=$process.Handle
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'owned-process.json') ([pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks})
    Wait {($script:handle=Window 'Save.Stand.Window') -ne 0} 'stand root created' 60
    Wait {(Find 'Save.Stand.New').Current.IsEnabled} 'stand initialized' 50
    foreach($seed in 1..2){$script:handle=Window 'Save.Stand.Window';Act 'invoke' 'Save.Stand.New';SaveForm $true ('seed-'+$seed);Wait {(Window 'Save.New.Window') -eq 0} 'actual seed save completed' 60}
    $catalogPath=Join-Path $env:TEMP ('docview-save-simulator-'+$scope+'\catalog.bin')
    $catalog=Get-Content -LiteralPath $catalogPath -Raw -Encoding UTF8 | ConvertFrom-Json
    if(@($catalog.Documents).Count -ne 2 -or @($catalog.Images).Count -ne 2 -or @($catalog.Operations).Count -ne 2){throw 'Seed catalog did not contain exactly two real saves'}
    $catalogHash=(Get-FileHash -LiteralPath $catalogPath).Hash
    $script:handle=Window 'Save.Stand.Window'
    Act 'invoke' 'Save.Stand.ChooseTarget';AcceptTarget 0
    Wait {(Find 'Save.Stand.Merge').Current.IsEnabled} 'root observes fresh first target selection'
    $firstCaption=(Find 'Save.Stand.SelectedTarget').Current.Name
    Act 'invoke' 'Save.Stand.Merge';AcceptTarget 1
    Wait {($script:handle=Window 'Save.ArchiveReview.Window') -ne 0} 'merge review opened for two captured targets'
    $preview=(Find 'Save.ArchiveReview.Preview').Current.Name
    if($preview -notlike '*Сохранится документ*' -or $preview -notlike '*состав переноса неизвестен*'){throw 'Merge hid survivor or unknown transfer inventory'}
    Snapshot 'merge-known-inventory';Act 'invoke' 'Save.ArchiveReview.Confirm'
    Wait {(Find 'Save.ArchiveReview.Status').Current.Name -like '*Действие не выполнено*'} 'accepted merge explicitly unavailable'
    CloseReview
    if((Find 'Save.Stand.SelectedTarget').Current.Name -ne $firstCaption){throw 'Second chooser changed original selected target'}
    foreach($accept in @($false,$true)){
        Act 'invoke' 'Save.Stand.DeleteDocument'
        Wait {($script:handle=Window 'Save.ArchiveReview.Window') -ne 0} 'exact document deletion review opened'
        Act 'invoke' 'Save.ArchiveReview.Confirm'
        Wait {($script:handle=Window 'Save.ArchiveReview.Prompt') -ne 0} 'explicit separate document confirmation opened'
        Snapshot $(if($accept){'document-delete-yes'}else{'document-delete-no'})
        Act 'invoke' $(if($accept){'Save.ArchiveReview.Prompt.Accept'}else{'Save.ArchiveReview.Prompt.Cancel'})
        Wait {(Window 'Save.ArchiveReview.Prompt') -eq 0} 'confirmation HWND actually closed'
        $script:handle=Window 'Save.ArchiveReview.Window'
        Wait {(Find 'Save.ArchiveReview.Status').Current.Name -like $(if($accept){'*Действие не выполнено*'}else{'*Действие отменено*'})} 'captured delete terminal review observation'
        CloseReview
    }
    Act 'invoke' 'Save.Stand.DeleteElectronicForm'
    Wait {($script:handle=Window 'Save.ArchiveReview.Window') -ne 0} 'separate electronic form review opened'
    Act 'invoke' 'Save.ArchiveReview.Confirm'
    Wait {(Find 'Save.ArchiveReview.Status').Current.Name -like '*Действие не выполнено*'} 'absent electronic data refused without printed-image deletion'
    if((Window 'Save.ArchiveReview.Prompt') -ne 0){throw 'Absent electronic data opened deletion confirmation'}
    CloseReview
    if((Get-FileHash -LiteralPath $catalogPath).Hash -ne $catalogHash -or (Get-FileHash -LiteralPath $fixture).Hash -ne $originalHash){throw 'Review changed catalog or original source'}
    $script:handle=Window 'Save.Stand.Window';Act 'close' '';Step 'normal stand exit'
    if(-not $process.WaitForExit(20000) -or $process.ExitCode -ne 0){throw 'Stand failed normal owned shutdown'}
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$true;Status='Passed';Scenario='ArchiveReview';MergeChoice='ReviewedUnavailable';DocumentDelete='NoAndYesUnavailable';ElectronicForm='AbsentUnavailable';CatalogUnchanged=$true;OriginalHashPreserved=$true;SqlCalls=0;MainExitCode=$process.ExitCode;Scope=$scope})
}catch{
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$false;Status='Failed';Scenario='ArchiveReview';FailureType=$_.Exception.GetType().Name;LastStep=$script:version})
    throw
}finally{
    if($process){if(-not $process.HasExited){$null=$process.CloseMainWindow();if(-not $process.WaitForExit(12000)){$process.Kill($true);$null=$process.WaitForExit(5000)}};$process.Dispose()}
}
