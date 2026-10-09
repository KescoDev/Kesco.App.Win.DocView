<# MERGE-VAL-04 harness-only copy: merged CleanupRequired has priority over Unknown status text. Preserve disabled submit/enabled recovery and all downstream journal/catalog/remainder assertions. #>
<#
.SYNOPSIS
Finite real-worker subset/remainder desktop scenarios in an isolated marked save-stand scope.
.DESCRIPTION
The existing independent supervisor owns deadlines and exact process cleanup. UIA targets only
this launch. Native source/SQL protocols remain disabled; no schema/import/fixture changes.
#>
[CmdletBinding()]
param([string]$ArtifactDirectory=(Join-Path $env:TEMP ('docview-subset-ui-'+[guid]::NewGuid().ToString('N'))),
    [switch]$ScenarioWorker,[switch]$Unc=($env:DOCVIEW_SUBSET_UI_UNC -eq '1'),
    [ValidateSet('Save','Discard','Copy','UnknownFirst','UnknownSecond','InterleavedFirst','CloseChooser','CloseSave','CloseConfirm','CloseSubmit')]
    [string]$Case=$(if($env:DOCVIEW_SUBSET_UI_CASE){$env:DOCVIEW_SUBSET_UI_CASE}else{'Save'}))
$ErrorActionPreference='Stop'
$tools=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
if(-not $ScenarioWorker){
    $previousCase=[Environment]::GetEnvironmentVariable('DOCVIEW_SUBSET_UI_CASE','Process')
    $previousUnc=[Environment]::GetEnvironmentVariable('DOCVIEW_SUBSET_UI_UNC','Process')
    try{$env:DOCVIEW_SUBSET_UI_CASE=$Case;$env:DOCVIEW_SUBSET_UI_UNC=if($Unc){'1'}else{'0'}
        & "$tools\Invoke-DocViewUiScenario.ps1" -ScriptPath $PSCommandPath -ArtifactDirectory $ArtifactDirectory -TimeoutSeconds 600 -StepTimeoutSeconds 65
    }finally{[Environment]::SetEnvironmentVariable('DOCVIEW_SUBSET_UI_CASE',$previousCase,'Process');[Environment]::SetEnvironmentVariable('DOCVIEW_SUBSET_UI_UNC',$previousUnc,'Process')}
    return
}
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
. "$tools\Write-DocViewUiScenarioState.ps1"
$null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
$script:version=0;$script:handle=0;$process=$null
$children=[Collections.Generic.List[Diagnostics.Process]]::new();$checks=[Collections.Generic.List[string]]::new()
function Step([string]$Action){$script:version++;Write-Host "Subset desktop: $Action";Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'state.json') ([pscustomobject]@{Version=$script:version;LastAction=$Action;ExpectedState=$Action;WindowHandle=$script:handle})}
function Wait([scriptblock]$Condition,[string]$Expected,[int]$DeadlineSeconds=30){Step $Expected;$watch=[Diagnostics.Stopwatch]::StartNew();do{if(& $Condition){return};if($process.HasExited){throw 'Application exited unexpectedly'};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt $DeadlineSeconds);throw $Expected}
function Window([string]$Id){
    $condition=[Windows.Automation.AndCondition]::new([Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$process.Id),[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))
    $item=[Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Children,$condition)
    if(-not $item){$owned=[Windows.Automation.AutomationElement]::RootElement.FindAll([Windows.Automation.TreeScope]::Children,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$process.Id));foreach($parent in $owned){$item=$parent.FindFirst([Windows.Automation.TreeScope]::Descendants,$condition);if($item){break}}}
    if($item){return [long]$item.Current.NativeWindowHandle};return 0
}
function Find([string]$Id){[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$script:handle).FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))}
function Act([string]$Action,[string]$Id){Step "$Action $Id";$null=& "$tools\Invoke-DocViewUi.ps1" -Action $Action -ProcessId $process.Id -WindowHandle $script:handle -AutomationId $Id -TimeoutSeconds 8}
function Text([string]$Id,[string]$Value){Step "set $Id";$null=& "$tools\Invoke-DocViewUi.ps1" -Action set-text -ProcessId $process.Id -WindowHandle $script:handle -AutomationId $Id -Text $Value -TimeoutSeconds 8}
function Snapshot([string]$Name){Step "checkpoint $Name";$null=& "$tools\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $script:handle -OutputPath (Join-Path $ArtifactDirectory ($Name+'.png')) -TimeoutSeconds 8}
function TrackDecoders{foreach($row in @(Get-CimInstance Win32_Process -Filter ('ParentProcessId='+$process.Id))){if($row.Name -eq 'DocView.Imaging.Worker.exe' -and -not ($children.Id -contains [int]$row.ProcessId)){$child=[Diagnostics.Process]::GetProcessById([int]$row.ProcessId);$null=$child.Handle;$children.Add($child)}}}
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
function CloseEditor{
    if((Window 'Save.Subset.Editor.Window') -ne 0){$script:handle=Window 'Save.Subset.Editor.Window';Act 'close' ''
        Wait {(Window 'Save.Subset.Editor.Window') -eq 0 -or (Window 'Editor.Draft.Window') -ne 0} 'original editor closes or explicitly reviews dirty draft'
        if((Window 'Editor.Draft.Window') -ne 0){$script:handle=Window 'Editor.Draft.Window';Act 'invoke' 'Editor.Draft.Discard';Wait {(Window 'Save.Subset.Editor.Window') -eq 0} 'explicit original draft discard drains editor'}
    }
}
function Catalog{Get-Content (Join-Path $env:TEMP ('docview-save-simulator-'+$scope+'\catalog.bin')) -Raw -Encoding UTF8 | ConvertFrom-Json}
function RefuseNew([string]$Checkpoint){
    $script:handle=Window 'Save.Stand.Window';Act 'invoke' 'Save.Stand.New'
    Wait {(Find 'Save.Stand.Status').Current.Name -match 'Новое сохранение недоступно'} 'portable admission explains refusal'
    if((Window 'Save.New.Window') -ne 0 -or @( (Catalog).Operations).Count -ne 2){throw 'New save displaced unresolved P or published Q'}
    Snapshot $Checkpoint
}
try{
    $fixture='C:\docView_migration\TestArchive\v1\0000\00000001.pdf';$hash=(Get-FileHash -LiteralPath $fixture -Algorithm SHA256).Hash
    $scope=[guid]::NewGuid().ToString('N')
    $info=[Diagnostics.ProcessStartInfo]::new([IO.Path]::GetFullPath((Join-Path $tools '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe')))
    $info.Arguments=if($Unc){'--demo-save-unc'}else{'--demo-save'};$info.UseShellExecute=$false
    $info.EnvironmentVariables['DOCVIEW_ENVIRONMENT']='Development';$info.EnvironmentVariables['DOCVIEW_LOG_DIRECTORY']=Join-Path $ArtifactDirectory 'logs'
    $info.EnvironmentVariables['DOCVIEW_FULL_PAGE_CACHE_ENABLED']='false';$info.EnvironmentVariables['DOCVIEW_SAVE_SUBSET_SCOPE']=$scope
    $info.EnvironmentVariables['DOCVIEW_SAVE_SUBSET_RESPONSE_LOSS']=switch($Case){'UnknownFirst'{'First'}'InterleavedFirst'{'First'}'UnknownSecond'{'Second'}default{'None'}}
    $process=[Diagnostics.Process]::Start($info);$null=$process.Handle
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'owned-process.json') ([pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks})
    Wait {($script:handle=Window 'Save.Stand.Window') -ne 0} 'stand root created' 60
    Wait {(Find 'Save.Stand.New').Current.IsEnabled} 'stand initialized' 50
    Act 'invoke' 'Save.Stand.New';SaveForm $true
    Wait {(Window 'Save.New.Window') -eq 0} 'seed complete save closes actual form' 60
    if($Case -eq 'InterleavedFirst'){$seedOperation=@((Catalog).Operations)[0].OperationId}
    $script:handle=Window 'Save.Stand.Window';Act 'invoke' 'Save.Stand.OpenSaved'
    Wait {(Window 'Save.Subset.Editor.Window') -ne 0} 'saved image opened in shared editor' 50
    Wait {(Find 'Save.Stand.SavePart').Current.IsEnabled} 'real multi-page graph is ready' 50
    $script:handle=Window 'Save.Subset.Editor.Window';Snapshot '02-original'
    if($Case -in @('Save','Copy')){Act 'invoke' 'Editor.RotateRight';Wait {(Find 'Editor.Undo').Current.IsEnabled} 'actual source transform recorded'}
    $script:handle=Window 'Save.Stand.Window';Act 'invoke' 'Save.Stand.SavePart'
    Wait {($script:handle=Window 'Save.Part.Window') -ne 0} 'source-layout page chooser opened'
    Act 'select' 'Save.Part.Range'
    Text 'Save.Part.From' '';Wait {-not (Find 'Save.Part.Accept').Current.IsEnabled} 'empty range rejected'
    Text 'Save.Part.From' '1';Text 'Save.Part.To' '3';Wait {-not (Find 'Save.Part.Accept').Current.IsEnabled} 'all pages rejected'
    Text 'Save.Part.To' '99';Wait {-not (Find 'Save.Part.Accept').Current.IsEnabled} 'out-of-range input rejected'
    Act 'select' 'Save.Part.Multiple';Text 'Save.Part.Pages' '1,0';Wait {-not (Find 'Save.Part.Accept').Current.IsEnabled} 'invalid multiple input rejected without clipping'
    Text 'Save.Part.Pages' '1-3';Wait {-not (Find 'Save.Part.Accept').Current.IsEnabled} 'all-page union rejected'
    Text 'Save.Part.Pages' '3,1,1';Wait {(Find 'Save.Part.Accept').Current.IsEnabled} 'proper unordered duplicate union resolves stable pages'
    Act 'select' 'Save.Part.Range'
    Text 'Save.Part.To' '1';Wait {(Find 'Save.Part.Accept').Current.IsEnabled} 'proper one-page subset accepted';Snapshot '03-chooser'
    $checks.Add('empty/all/out-of-range rejected; proper subset enabled')
    if($Case -eq 'CloseChooser'){$script:handle=Window 'Save.Stand.Window';TrackDecoders;Act 'close' ''}
    else{
        Act 'invoke' 'Save.Part.Accept';Wait {($script:handle=Window 'Save.New.Window') -ne 0} 'editing save form created'
        if($Case -eq 'CloseSave'){$script:handle=Window 'Save.Stand.Window';TrackDecoders;Act 'close' ''}
        else{
            SaveForm $false
            if($Case -eq 'CloseSubmit'){
                Wait {(Window 'Save.New.Window') -ne 0 -and -not (Find 'Save.New.Accept').Current.IsEnabled -and
                    @(Get-CimInstance Win32_Process -Filter ('ParentProcessId='+$process.Id) | Where-Object Name -eq 'DocView.Imaging.Worker.exe').Count -gt 0} 'actual owned save worker active before root close'
                $script:handle=Window 'Save.Stand.Window';TrackDecoders;Act 'close' ''
            }
            else{
                if($Case -in @('UnknownFirst','InterleavedFirst')){
                    Wait {(Find 'Save.New.Status').Current.Name -in @('Результат сохранения не подтверждён. Выполните проверку.','Результат сохранения получен. Освобождение рабочих файлов не завершено; повторите проверку.') -and
                        (Find 'Save.New.Recover').Current.IsEnabled -and -not (Find 'Save.New.Accept').Current.IsEnabled} 'first unknown observation displayed' 60
                    Snapshot '05-first-unknown';Act 'close' '';Wait {(Window 'Save.New.Window') -eq 0} 'uncertain first form closes without replay'
                    $script:handle=Window 'Save.Stand.Window';if((Find 'Save.Stand.Remainder').Current.IsEnabled){throw 'Unknown first admitted remainder'}
                    if($Case -eq 'InterleavedFirst'){
                        $firstOperation=@((Catalog).Operations | Where-Object OperationId -ne $seedOperation)
                        if($firstOperation.Count -ne 1){throw 'First exact publication is absent'}
                        $firstOperation=$firstOperation[0]
                        RefuseNew '05a-new-save-refused-before-reopen'
                    }
                    Act 'invoke' 'Save.Stand.Reopen';Wait {(Find 'Save.Stand.Recovery').Current.IsEnabled} 'same-scope runtime reopened readonly' 50
                    if($Case -eq 'InterleavedFirst'){RefuseNew '05b-new-save-refused-after-reopen'}
                    Act 'invoke' 'Save.Stand.Recovery';Wait {($script:handle=Window 'Save.Recovery.Window') -ne 0} 'exact first recovery opened'
                    Act 'invoke' 'Save.Recovery.Refresh';Wait {(Find 'Save.Recovery.Continue').Current.IsEnabled} 'actual missing first groups recovered' 50
                    if($Case -eq 'InterleavedFirst'){
                        $firstIdentities='Документ: '+$firstOperation.Identities.DocumentId+'; изображение: '+$firstOperation.Identities.ImageId
                        if((Find 'Save.Recovery.Identities').Current.Name -ne $firstIdentities){throw 'Recovery selected a different publication'}
                        Act 'close' '';Wait {(Window 'Save.Recovery.Window') -eq 0} 'partial readonly P closes without losing handle'
                        RefuseNew '05c-new-save-refused-after-partial-recovery'
                        Act 'invoke' 'Save.Stand.Recovery';Wait {($script:handle=Window 'Save.Recovery.Window') -ne 0} 'same partial P recovery reopened'
                        Act 'invoke' 'Save.Recovery.Refresh';Wait {(Find 'Save.Recovery.Continue').Current.IsEnabled} 'same P missing groups checked again' 50
                        if((Find 'Save.Recovery.Identities').Current.Name -ne $firstIdentities){throw 'Partial reopen changed exact identities'}
                    }
                    Act 'invoke' 'Save.Recovery.Continue';Wait {($script:handle=Window 'Save.Completion.Window') -ne 0} 'fresh completion approval opened'
                    if($Case -eq 'InterleavedFirst'){
                        Act 'invoke' 'Save.Completion.Cancel';Wait {(Window 'Save.Completion.Window') -eq 0} 'cancelled P approval retains uncertainty'
                        $script:handle=Window 'Save.Recovery.Window';Act 'close' '';Wait {(Window 'Save.Recovery.Window') -eq 0} 'cancelled completion view closes'
                        RefuseNew '05d-new-save-refused-after-cancelled-completion'
                        Act 'invoke' 'Save.Stand.Recovery';Wait {($script:handle=Window 'Save.Recovery.Window') -ne 0} 'exact P recovery after cancelled approval'
                        Act 'invoke' 'Save.Recovery.Refresh';Wait {(Find 'Save.Recovery.Continue').Current.IsEnabled} 'same P completion remains available' 50
                        Act 'invoke' 'Save.Recovery.Continue';Wait {($script:handle=Window 'Save.Completion.Window') -ne 0} 'fresh explicit P approval repeated'
                    }
                    Act 'invoke' 'Save.Completion.Accept';Wait {(Window 'Save.Completion.Window') -eq 0} 'approved completion closes'
                    $script:handle=Window 'Save.Recovery.Window';Wait {(Find 'Save.Recovery.Status').Current.Name -match 'обязательные действия завершены'} 'original first result completed' 50
                    if($Case -eq 'InterleavedFirst' -and (Find 'Save.Recovery.Identities').Current.Name -ne $firstIdentities){throw 'Completion changed P identities'}
                    Act 'close' '';Wait {(Window 'Save.Recovery.Window') -eq 0} 'recovery drains';$checks.Add('first unknown retained; runtime reopen readonly; original completion without first resubmit')
                    if($Case -eq 'InterleavedFirst'){RefuseNew '05e-new-save-refused-until-remainder-disposition'}
                }else{Wait {(Window 'Save.New.Window') -eq 0} 'first selected save actually completes' 60}
                $script:handle=Window 'Save.Stand.Window';Wait {(Find 'Save.Stand.Remainder').Current.IsEnabled} 'confirmed retained remainder enabled'
                Act 'invoke' 'Save.Stand.Remainder';Wait {($script:handle=Window 'Save.Remainder.Window') -ne 0} 'source-layout remainder decisions opened'
                Wait {(Find 'Save.Remainder.Discard').Current.IsEnabled} 'fresh first proof checked';Snapshot '06-remainder'
                if($Case -in @('Discard','InterleavedFirst')){
                    Act 'invoke' 'Save.Remainder.Cancel';Wait {(Window 'Save.Remainder.Window') -eq 0} 'cancelled remainder retains owner without effects'
                    if($Case -eq 'InterleavedFirst'){RefuseNew '06a-new-save-refused-after-cancelled-remainder'}
                    $script:handle=Window 'Save.Stand.Window';Act 'invoke' 'Save.Stand.Remainder';Wait {($script:handle=Window 'Save.Remainder.Window') -ne 0} 'same retained remainder reopened'
                    Wait {(Find 'Save.Remainder.Discard').Current.IsEnabled} 'reopened first proof checked'
                    $checks.Add('cancelled remainder reopened without first save replay')
                }
                if($Case -in @('Discard','Copy','UnknownFirst','InterleavedFirst')){
                    Act 'select' 'Save.Remainder.Discard';if($Case -eq 'Copy'){Act 'toggle' 'Save.Remainder.Copy'}
                    Act 'invoke' 'Save.Remainder.Accept'
                    Wait {(Find 'Save.Remainder.Cancel').Current.Name -eq 'Закрыть'} 'explicit discard/copy acknowledgment and cleanup completed' 60
                    if($Case -eq 'Copy'){
                        $remainder=$script:handle;$script:handle=Window 'Save.Copy.Window';Wait {(Find 'Save.Copy.Status').Current.Name -eq 'Страница 1 из 2'} 'real remainder copy rendition ready' 60
                        Snapshot '07-copy';CloseEditor;$script:handle=Window 'Save.Copy.Window'
                        Step 'select only second copy page after original closure';$null=& "$tools\Invoke-DocViewUi.ps1" -Action select -ProcessId $process.Id -WindowHandle $script:handle -Name '2' -ControlType ListItem -TimeoutSeconds 8
                        Wait {(Find 'Save.Copy.Status').Current.Name -eq 'Страница 2 из 2'} 'copy still renders after original lease closes' 50
                        Snapshot '08-independent-copy';Act 'invoke' 'Save.Copy.Close';Wait {(Window 'Save.Copy.Window') -eq 0} 'copy independently drains';$script:handle=$remainder
                        $checks.Add('independent real copy remains usable after original closure; lazy selected page; own disposal')
                    }
                }else{
                    Act 'invoke' 'Save.Remainder.Accept';Wait {($script:handle=Window 'Save.Remainder.Confirmation.Window') -ne 0} 'fresh original replacement review opened';Snapshot '07-replacement-review'
                    if($Case -eq 'CloseConfirm'){$script:handle=Window 'Save.Stand.Window';TrackDecoders;Act 'close' ''}
                    else{
                        Act 'invoke' 'Save.Remainder.Confirmation.Cancel';Wait {(Window 'Save.Remainder.Confirmation.Window') -eq 0} 'cancel review has no second effects'
                        $script:handle=Window 'Save.Remainder.Window';Wait {(Find 'Save.Remainder.Accept').Current.IsEnabled} 'explicit cancellation retains remainder'
                        Act 'invoke' 'Save.Remainder.Accept';Wait {($script:handle=Window 'Save.Remainder.Confirmation.Window') -ne 0} 'fresh second review opened'
                        Act 'invoke' 'Save.Remainder.Confirmation.Accept'
                        Wait {(Window 'Editor.Draft.Window') -ne 0 -or (Window 'Save.Remainder.Confirmation.Window') -eq 0} 'original owner drains or prompts before replacement' 50
                        if((Window 'Editor.Draft.Window') -ne 0){$script:handle=Window 'Editor.Draft.Window';Act 'invoke' 'Editor.Draft.Discard'}
                        Wait {(Window 'Save.Remainder.Confirmation.Window') -eq 0} 'second approval joins original close' 50
                        $script:handle=Window 'Save.Remainder.Window'
                        if($Case -eq 'UnknownSecond'){
                            Wait {(Find 'Save.Remainder.Status').Current.Name -match 'Второе сохранение не подтверждено'} 'second uncertainty preserves first completed result' 60
                            if((Find 'Save.Remainder.Accept').Current.IsEnabled){throw 'Unknown second allows repeat submit'}
                            Snapshot '08-second-unknown';Act 'invoke' 'Save.Remainder.Cancel';Wait {(Window 'Save.Remainder.Window') -eq 0} 'second unknown window drains'
                            $script:handle=Window 'Save.Stand.Window';Act 'invoke' 'Save.Stand.Reopen';Wait {(Find 'Save.Stand.Remainder').Current.IsEnabled} 'same-scope runtime reopens exact remainder' 50
                            Act 'invoke' 'Save.Stand.Remainder';Wait {($script:handle=Window 'Save.Remainder.Window') -ne 0} 'pinned second handle restored'
                            Wait {(Find 'Save.Remainder.Recover').Current.IsEnabled} 'only exact second readonly recovery available'
                            Act 'invoke' 'Save.Remainder.Recover';Wait {(Find 'Save.Remainder.Complete').Current.IsEnabled} 'readonly second check exposes actual missing groups' 60
                            if((Find 'Save.Remainder.Accept').Current.IsEnabled){throw 'Partial second allows image replay'}
                            Act 'invoke' 'Save.Remainder.Complete';Wait {($script:handle=Window 'Save.Recovery.Window') -ne 0} 'pinned second completion view opened'
                            Act 'invoke' 'Save.Recovery.Refresh';Wait {(Find 'Save.Recovery.Continue').Current.IsEnabled} 'fresh missing second groups checked' 50
                            $identities=(Find 'Save.Recovery.Identities').Current.Name
                            Act 'invoke' 'Save.Recovery.Continue';Wait {($script:handle=Window 'Save.Completion.Window') -ne 0} 'fresh second completion approval opened'
                            Snapshot '09-second-completion-approval';Act 'invoke' 'Save.Completion.Cancel';Wait {(Window 'Save.Completion.Window') -eq 0} 'cancelled second approval does not complete'
                            $script:handle=Window 'Save.Recovery.Window';Wait {(Find 'Save.Recovery.Continue').Current.IsEnabled} 'partial second retained after approval cancellation'
                            Act 'invoke' 'Save.Recovery.Continue';Wait {($script:handle=Window 'Save.Completion.Window') -ne 0} 'second fresh completion approval opened'
                            Act 'invoke' 'Save.Completion.Accept';Wait {(Window 'Save.Completion.Window') -eq 0} 'approved second completion joins prompt'
                            $script:handle=Window 'Save.Recovery.Window';Wait {(Find 'Save.Recovery.Status').Current.Name -match 'обязательные действия завершены'} 'second missing groups completed' 50
                            if((Find 'Save.Recovery.Identities').Current.Name -ne $identities){throw 'Second completion changed canonical identities'}
                            Act 'close' '';Wait {(Window 'Save.Recovery.Window') -eq 0} 'second completion view drains'
                            $script:handle=Window 'Save.Remainder.Window';Wait {(Find 'Save.Remainder.Cancel').Current.Name -eq 'Закрыть'} 'pinned canonical second completion checked before cleanup' 60
                            $checks.Add('unknown second preserves first; pinned readonly recovery survives runtime reopen; no replay')
                        }else{Wait {(Find 'Save.Remainder.Cancel').Current.Name -eq 'Закрыть'} 'actual original replacement completed' 60}
                        Snapshot '09-second-complete'
                    }
                }
                if($Case -ne 'CloseConfirm'){
                    Act 'invoke' 'Save.Remainder.Cancel';Wait {(Window 'Save.Remainder.Window') -eq 0} 'resolved remainder window actually closes'
                    if($Case -eq 'InterleavedFirst'){
                        $script:handle=Window 'Save.Stand.Window';Act 'invoke' 'Save.Stand.New';SaveForm $true '09-q-options'
                        Wait {(Window 'Save.New.Window') -eq 0} 'actual Q is admitted only after P and remainder resolve' 60
                        $operations=@((Catalog).Operations)
                        $second=@($operations | Where-Object {$_.OperationId -ne $seedOperation -and $_.OperationId -ne $firstOperation.OperationId})
                        if($operations.Count -ne 3 -or $second.Count -ne 1){throw 'Expected exactly one new Q without replay of P'}
                        $script:handle=Window 'Save.Stand.Window';Act 'invoke' 'Save.Stand.New';Wait {($script:handle=Window 'Save.New.Window') -ne 0} 'next permitted review can be cancelled'
                        Act 'close' '';Wait {(Window 'Save.New.Window') -eq 0} 'cancelled next save creates no new operation'
                        $script:handle=Window 'Save.Stand.Window';Act 'invoke' 'Save.Stand.Recovery';Wait {($script:handle=Window 'Save.Recovery.Window') -ne 0} 'cancelled later review preserves Q recovery'
                        Act 'invoke' 'Save.Recovery.Refresh';Wait {(Find 'Save.Recovery.Status').Current.Name -match 'обязательные действия завершены'} 'exact completed Q recovered readonly' 50
                        $secondIdentities='Документ: '+$second[0].Identities.DocumentId+'; изображение: '+$second[0].Identities.ImageId
                        if((Find 'Save.Recovery.Identities').Current.Name -ne $secondIdentities){throw 'Recovery after cancelled next review did not retain Q'}
                        Snapshot '10-distinct-q-after-resolution';Act 'close' '';Wait {(Window 'Save.Recovery.Window') -eq 0} 'Q recovery actually closes'
                        $checks.Add('P survives refused interleaved Q, partial/cancel/reopen; explicit P and remainder resolution admits distinct Q exactly once')
                    }
                    CloseEditor;$script:handle=Window 'Save.Stand.Window';TrackDecoders;Act 'close' ''
                }
            }
        }
    }
    Step 'actual root and worker exit';if(-not $process.WaitForExit(30000) -or $process.ExitCode -ne 0){throw 'Root did not exit cleanly'}
    foreach($child in $children){if(-not $child.WaitForExit(5000)){throw 'Owned worker remained after root exit'}}
    if((Get-FileHash -LiteralPath $fixture -Algorithm SHA256).Hash -ne $hash){throw 'Original source changed'}
    $catalog=Get-Content (Join-Path $env:TEMP ('docview-save-simulator-'+$scope+'\catalog.bin')) -Raw -Encoding UTF8 | ConvertFrom-Json
    $images=@($catalog.Images | ForEach-Object {$_.Metadata})
    $expectedOperations=switch($Case){'Save'{3}'UnknownSecond'{3}'InterleavedFirst'{3}'CloseChooser'{1}'CloseSave'{1}'CloseSubmit'{0}default{2}}
    if($expectedOperations -gt 0 -and @($catalog.Operations).Count -ne $expectedOperations){throw 'Archive operation count indicates missing or repeated dispatch'}
    if($Case -in @('Save','UnknownSecond')){
        if(@($images | Where-Object Pages -eq 1).Count -ne 1 -or @($images | Where-Object Pages -eq 2).Count -ne 1){throw 'Actual selected/remainder page composition changed'}
    }
    if($Case -in @('Discard','Copy','UnknownFirst')){
        if(@($images | Where-Object Pages -eq 1).Count -ne 1 -or @($images | Where-Object Pages -eq 3).Count -ne 1){throw 'Original was changed by private discard/copy'}
    }
    if($Case -eq 'InterleavedFirst'){
        if(@($images | Where-Object Pages -eq 1).Count -ne 1 -or @($images | Where-Object Pages -eq 3).Count -ne 2){throw 'Interleaved P/Q changed original or replayed subset'}
        Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'interleaved-identities.json') ([pscustomobject]@{First=$firstOperation;Next=$second[0];Operations=$catalog.Operations;SourceUnchanged=$true})
    }
    $checks.Add('actual private catalog counts and selected/original page metadata checked after process exit')
    $checks.Add('unchanged source; actual root exit zero; tracked workers exit without forced cleanup')
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$true;Case=$Case;Checks=$checks;Unc=[bool]$Unc;Scope=$scope;ProductionParity=$false;NativeExitCode=$process.ExitCode})
}catch{
    $failure=$_
    try{if($process -and -not $process.HasExited){$inspection=& "$tools\Invoke-DocViewUi.ps1" -Action inspect -ProcessId $process.Id -WindowHandle $script:handle -TimeoutSeconds 5;Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'failure-ui.json') $inspection}}catch{}
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$false;Case=$Case;Checks=$checks;Failure=[string]$failure});throw $failure
}finally{
    # Failure-only exact-owner cleanup is never a successful scenario receipt.
    if($process){if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)};$process.Dispose()}
    foreach($child in $children){try{if(-not $child.HasExited){$child.Kill();$null=$child.WaitForExit(5000)}}finally{$child.Dispose()}}
}
