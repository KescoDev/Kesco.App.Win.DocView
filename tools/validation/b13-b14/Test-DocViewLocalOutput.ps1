<# Finite real main-menu -> local image output proof, private files and no SQL. #>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ArtifactDirectory,[switch]$ScenarioWorker)
$ErrorActionPreference='Stop'
$tools=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
. "$tools\Write-DocViewUiScenarioState.ps1"
. "$tools\validation\workspace-composition\StandLeaseGuard.ps1"
. "$tools\validation\post-merge\OwnedProcessIdentity.ps1"
if(-not $ScenarioWorker){
    $mutex=[Threading.Mutex]::new($false,('Local\DocView.Run.'+[guid]::NewGuid().ToString('N')))
    $workerPath=$PSCommandPath
    $null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
    try{
        $acquire={ $held=$false;$abandoned=$false;try{$held=$mutex.WaitOne(0)}catch [Threading.AbandonedMutexException]{$held=$true;$abandoned=$true};[pscustomobject]@{Held=$held;Abandoned=$abandoned} }
        $run={param($case) Invoke-DocViewOwnedUiScenario -ScriptPath $workerPath -ArtifactDirectory (Join-Path $ArtifactDirectory $case) -TimeoutSeconds 240 -StepTimeoutSeconds 65}
        $prove={param($case) Test-DocViewOwnedCaseExit -CaseDirectory (Join-Path $ArtifactDirectory ($case+'-supervisor'))}
        $record={param($receipt) Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'lease-receipt.json') $receipt}
        $null=Invoke-DocViewStandLeaseBatch -Cases @('LocalOutput') -Acquire $acquire -Release {$mutex.ReleaseMutex()} -GetLiveProcesses {Get-DocViewStandProcessFacts} -RunCase $run -ProveOwnExit $prove -WriteReceipt $record
    }finally{$mutex.Dispose()}
    return
}
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
$process=$null;$script:handle=0;$script:version=0
function Step([string]$action){$script:version++;Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'state.json') ([pscustomobject]@{Version=$script:version;LastAction=$action;ExpectedState=$action;WindowHandle=$script:handle})}
function Wait([scriptblock]$condition,[string]$expected){Step $expected;$watch=[Diagnostics.Stopwatch]::StartNew();do{if(& $condition){return};if($process.HasExited){throw 'Application exited unexpectedly'};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt 35);throw $expected}
function Window([string]$id){
    $condition=[Windows.Automation.AndCondition]::new([Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$process.Id),[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$id))
    $element=[Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Descendants,$condition)
    if($element){return [long]$element.Current.NativeWindowHandle};return 0
}
function Find([string]$id){[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$script:handle).FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$id))}
function Act([string]$action,[string]$id){Step "$action $id";$null=& "$tools\Invoke-DocViewUi.ps1" -Action $action -ProcessId $process.Id -WindowHandle $script:handle -AutomationId $id -TimeoutSeconds 8}
function Text([string]$id,[string]$value){Step "set $id";$null=& "$tools\Invoke-DocViewUi.ps1" -Action set-text -ProcessId $process.Id -WindowHandle $script:handle -AutomationId $id -Text $value -TimeoutSeconds 8}
function Menu([string]$group,[string]$id){
    $script:handle=Window 'DocView.MainWindow';Step ('expand '+$group)
    (Find $group).GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    $condition=[Windows.Automation.AndCondition]::new([Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$id),[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::MenuItem))
    $entries=@([Windows.Automation.AutomationElement]::FromHandle([IntPtr]$script:handle).FindAll([Windows.Automation.TreeScope]::Descendants,$condition) | Group-Object { $_.GetRuntimeId() -join ':' } | ForEach-Object { $_.Group[0] })
    if($entries.Count -ne 1 -or -not $entries[0].Current.IsEnabled){throw 'Exact feature menu unavailable'}
    Step ('invoke '+$id);$entries[0].GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
}
function Picker{
    $condition=[Windows.Automation.AndCondition]::new([Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$process.Id),[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ClassNameProperty,'#32770'))
    $item=[Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Descendants,$condition)
    if($item){return [long]$item.Current.NativeWindowHandle};return 0
}
try{
    $fixture='C:\docView_migration\TestArchive\v1\0000\00000001.pdf';$originalHash=(Get-FileHash -LiteralPath $fixture).Hash
    $incoming=Join-Path $ArtifactDirectory 'incoming';$null=New-Item -ItemType Directory -Path $incoming
    $incomingFile=Join-Path $incoming 'incoming.pdf';Copy-Item -LiteralPath $fixture -Destination $incomingFile
    $target=Join-Path $ArtifactDirectory 'target';$null=New-Item -ItemType Directory -Path $target
    $occupied=Join-Path $target '00000001.Pdf';[IO.File]::WriteAllText($occupied,'foreign fixture');$occupiedHash=(Get-FileHash -LiteralPath $occupied).Hash
    $info=[Diagnostics.ProcessStartInfo]::new([IO.Path]::GetFullPath((Join-Path $tools '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe')))
    $info.Arguments='--demo';$info.UseShellExecute=$false
    $info.EnvironmentVariables['DOCVIEW_ENVIRONMENT']='Development';$info.EnvironmentVariables['DOCVIEW_LOG_DIRECTORY']=Join-Path $ArtifactDirectory 'logs'
    $info.EnvironmentVariables['DOCVIEW_FULL_PAGE_CACHE_ENABLED']='false'
    $info.EnvironmentVariables['DOCVIEW_DEMO_INCOMING_DIRECTORY']=$incoming
    $process=[Diagnostics.Process]::Start($info);$null=$process.Handle
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'owned-process.json') ([pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks})
    Wait {($script:handle=Window 'DocView.MainWindow') -ne 0} 'main window ready'
    Wait {$menu=Find 'Menu.Document';$menu -and $menu.Current.IsEnabled} 'document menu enabled'
    Step 'expand owned document menu';(Find 'Menu.Document').GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    Step 'invoke exact menu item'
    $menuCondition=[Windows.Automation.AndCondition]::new([Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,'Menu.LocalImageOutput'),[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::MenuItem))
    $items=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$script:handle).FindAll([Windows.Automation.TreeScope]::Descendants,$menuCondition)
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'menu-elements.json') @($items | ForEach-Object { [pscustomobject]@{RuntimeId=$_.GetRuntimeId();Name=$_.Current.Name;Offscreen=$_.Current.IsOffscreen;Bounds=$_.Current.BoundingRectangle.ToString()} })
    # WPF exposes the same popup peer through two tree routes; deduplicate only exact runtime identities.
    $items=@($items | Group-Object { $_.GetRuntimeId() -join ':' } | ForEach-Object { $_.Group[0] })
    if($items.Count -ne 1){throw ('Exact menu item count: '+$items.Count)}
    $items[0].GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    Wait {($script:handle=Window 'DiskOutput.Window') -ne 0} 'local output window opened from real main menu'
    $outputHandle=$script:handle;Act 'invoke' 'DiskOutput.Add';Wait {(Picker) -ne 0} 'source picker opened'
    $script:handle=Picker;Step 'enter source filename'
    $null=& "$tools\Invoke-DocViewUi.ps1" -Action set-text -ProcessId $process.Id -WindowHandle $script:handle -AutomationId '1148' -ControlType Edit -Text $fixture -TimeoutSeconds 8
    Step 'accept source picker'
    $null=& "$tools\Invoke-DocViewUi.ps1" -Action invoke -ProcessId $process.Id -WindowHandle $script:handle -AutomationId '1' -ControlType Button -TimeoutSeconds 8
    Wait {(Picker) -eq 0} 'source picker actually closed';$script:handle=$outputHandle
    Wait {(Find 'DiskOutput.Status').Current.Name -like 'Источник добавлен*'} 'real native source inspected'
    Text 'DiskOutput.Destination' $target;Act 'toggle' 'DiskOutput.ConfirmedUnsyncedLocal';Act 'invoke' 'DiskOutput.Save'
    Wait {(Find 'DiskOutput.Status').Current.Name -like 'Проверка:*'} 'empty reason refused'
    if(@(Get-ChildItem -LiteralPath $target -File).Count -ne 1){throw 'Reason refusal published a file'}
    Text 'DiskOutput.Reason' 'fixture export';Act 'invoke' 'DiskOutput.Save'
    Wait {(Find 'DiskOutput.Status').Current.Name -like 'Операция завершена*'} 'publication receipt shown'
    $published=@(Get-ChildItem -LiteralPath $target -File | Where-Object Name -like '*_copy_*.Pdf')
    if($published.Count -ne 1 -or $published[0].Length -le 0){throw 'Collision output receipt missing'}
    $null=& "$tools\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $script:handle -OutputPath (Join-Path $ArtifactDirectory 'local-output.png') -TimeoutSeconds 8
    Act 'invoke' 'DiskOutput.Close';Wait {(Window 'DiskOutput.Window') -eq 0} 'actual output window closed after resource drain'
    $featureChecks=@(
        @('Menu.Send','Menu.Email','B15.Compose','B15.Close'),
        @('Menu.Send','Menu.Print','B16.Print','B16.Close'),
        @('Menu.Send','Menu.MailHistory','B15.History','B15.HistoryClose'),
        @('Menu.Goto','Menu.GotoFax','B18.Faxes','B18.Close'))
    foreach($feature in $featureChecks){
        $script:handle=Window 'DocView.MainWindow'
        Step ('expand '+$feature[0]);(Find $feature[0]).GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
        $condition=[Windows.Automation.AndCondition]::new([Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$feature[1]),[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::MenuItem))
        $entries=@([Windows.Automation.AutomationElement]::FromHandle([IntPtr]$script:handle).FindAll([Windows.Automation.TreeScope]::Descendants,$condition) | Group-Object { $_.GetRuntimeId() -join ':' } | ForEach-Object { $_.Group[0] })
        if($entries.Count -ne 1 -or -not $entries[0].Current.IsEnabled){throw 'Feature entry unavailable'}
        Step ('invoke '+$feature[1]);$entries[0].GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
        Wait {($script:handle=Window $feature[2]) -ne 0} ('actual feature opened '+$feature[2])
        Act 'invoke' $feature[3];Wait {(Window $feature[2]) -eq 0} ('actual feature closed '+$feature[2])
    }
    Menu 'Menu.Folder' 'Menu.DiskFolder'
    Wait {($script:handle=Window 'B17.Incoming') -ne 0} 'incoming view opened from main menu'
    Wait {(Find 'B17.Status').Current.Name -eq 'Файлы: 1.'} 'one private incoming file listed'
    Step 'select exact incoming row'
    $rows=@((Find 'B17.Files').FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::DataItem)))
    if($rows.Count -ne 1){throw 'Incoming row is ambiguous'}
    $rows[0].GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
    Act 'invoke' 'B17.Import'
    Wait {($script:handle=Window 'Save.New.Window') -ne 0} 'actual B13 requisites capture opened'
    Wait {(Find 'Save.New.NoNumber').Current.IsEnabled} 'requisites initialization completed'
    Act 'toggle' 'Save.New.NoNumber';Step 'select explicit fixture person'
    $null=& "$tools\Invoke-DocViewUi.ps1" -Action select -ProcessId $process.Id -WindowHandle $script:handle -Name 'Тестовый отправитель' -ControlType ListItem -TimeoutSeconds 8
    Act 'invoke' 'Save.New.Accept';Wait {(Window 'Save.Warnings.Window') -ne 0} 'current requisites warnings opened'
    $saveHandle=$script:handle;$script:handle=Window 'Save.Warnings.Window';Act 'invoke' 'Save.Warnings.Accept';$script:handle=$saveHandle
    Wait {-not (Find 'Save.New.Back').Current.IsOffscreen} 'requisites accepted without saving'
    if(($pick=Find 'Save.New.PickSource') -and -not $pick.Current.IsOffscreen){throw 'Captured source can be substituted'}
    Act 'invoke' 'Save.New.Accept';Wait {(Window 'Save.New.Window') -eq 0} 'actual capture window closed before submission receipt'
    $script:handle=Window 'B17.Incoming'
    Wait {(Find 'B17.Status').Current.Name -eq 'Приём файлов подтверждён владельцем сохранения.'} 'original B13 save confirmed'
    if((Find 'B17.Import').Current.IsEnabled -or -not (Find 'B17.NewImport').Current.IsEnabled){throw 'Accepted import permits ordinary replay'}
    if((Get-FileHash -LiteralPath $incomingFile).Hash -ne $originalHash){throw 'Incoming original changed'}
    Act 'invoke' 'B17.Close';Wait {(Window 'B17.Incoming') -eq 0} 'incoming view and runtime drained'
    Menu 'Menu.Goto' 'Menu.GotoFax'
    Wait {($script:handle=Window 'B18.Faxes') -ne 0} 'fax view opened for B13 save'
    Wait {(Find 'B18.Status').Current.Name -like '*1*'} 'private fax listed'
    Step 'select exact fax row'
    $faxRows=@((Find 'B18.Rows').FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::DataItem)))
    if($faxRows.Count -ne 1){throw 'Fax row is ambiguous'}
    $faxRows[0].GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
    Act 'invoke' 'B18.Save';Wait {(Picker) -ne 0} 'explicit private fax fixture picker opened'
    $script:handle=Picker;Step 'select private fax fixture'
    $null=& "$tools\Invoke-DocViewUi.ps1" -Action set-text -ProcessId $process.Id -WindowHandle $script:handle -AutomationId '1148' -ControlType Edit -Text $incomingFile -TimeoutSeconds 8
    $null=& "$tools\Invoke-DocViewUi.ps1" -Action invoke -ProcessId $process.Id -WindowHandle $script:handle -AutomationId '1' -ControlType Button -TimeoutSeconds 8
    Wait {($script:handle=Window 'Save.New.Window') -ne 0} 'fax requisites from actual registered source'
    Wait {(Find 'Save.New.NoNumber').Current.IsEnabled} 'fax requisites initialized'
    Act 'toggle' 'Save.New.NoNumber';Act 'invoke' 'Save.New.Accept'
    Wait {(Window 'Save.Warnings.Window') -ne 0} 'fax current warnings opened'
    $saveHandle=$script:handle;$script:handle=Window 'Save.Warnings.Window';Act 'invoke' 'Save.Warnings.Accept';$script:handle=$saveHandle
    Wait {-not (Find 'Save.New.Back').Current.IsOffscreen} 'fax requisites captured without dispatch'
    Act 'invoke' 'Save.New.Accept';Wait {(Window 'Save.New.Window') -eq 0} 'fax capture window closed'
    $script:handle=Window 'B18.Faxes'
    Wait {(Find 'B18.Status').Current.Name -eq 'Сохранение в симуляторе подтверждено.'} 'actual B13 fax save confirmed'
    Act 'invoke' 'B18.Unsaved'
    Wait {(Find 'B18.Status').Current.Name -like '*0*'} 'confirmed association removes fax from unsaved list'
    if((Get-FileHash -LiteralPath $incomingFile).Hash -ne $originalHash){throw 'Fax original changed'}
    Act 'invoke' 'B18.Close';Wait {(Window 'B18.Faxes') -eq 0} 'fax view and B13 runtime actually drained'
    $script:handle=Window 'DocView.MainWindow'
    Step 'open mail child for parent shutdown';(Find 'Menu.Send').GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    (Find 'Menu.Email').GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    Wait {(Window 'B15.Compose') -ne 0} 'mail child retained before parent close'
    Act 'close' ''
    Step 'normal main process exit';if(-not $process.WaitForExit(20000) -or $process.ExitCode -ne 0){throw 'Main process did not exit normally'}
    if((Get-FileHash -LiteralPath $fixture).Hash -ne $originalHash -or (Get-FileHash -LiteralPath $occupied).Hash -ne $occupiedHash){throw 'Original or collision target changed'}
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$true;NativeExitCode=$process.ExitCode;MainMenu=$true;ReasonRefused=$true;PublishedFiles=$published.Count;OriginalAndCollisionPreserved=$true;ActualOutputClosed=$true;ActualFeatureCloses=$featureChecks.Count;ActualIncomingB13Save=$true;IncomingReplayDisabled=$true;ActualFaxB13SaveAndAssociation=$true;ParentDrainedMailChild=$true;SimulatedTransports=$true;SqlWrites=0})
}catch{
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$false;FailureType=$_.Exception.GetType().Name;Step=$script:version});throw
}finally{if($process){if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)};$process.Dispose()}}
