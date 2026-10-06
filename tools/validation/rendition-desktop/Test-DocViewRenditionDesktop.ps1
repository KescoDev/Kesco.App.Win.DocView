<#
.SYNOPSIS
Supervised existing-rendition desktop scenarios; actual local/UNC worker operations and no native SQL.
#>
[CmdletBinding()]
param([string]$ArtifactDirectory=(Join-Path $env:TEMP ('docview-rendition-ui-'+[guid]::NewGuid().ToString('N'))),
    [switch]$ScenarioWorker,[switch]$Unc=($env:DOCVIEW_RENDITION_UI_UNC -eq '1'),
    [ValidateSet('Full','CancelPicker','CancelForm','CancelReplacement','DirtyCancel','Unknown','CloseReview')]
    [string]$Case=$(if($env:DOCVIEW_RENDITION_UI_CASE){$env:DOCVIEW_RENDITION_UI_CASE}else{'Full'}))
$ErrorActionPreference='Stop'
$tools=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
if(-not $ScenarioWorker){
    $previousCase=[Environment]::GetEnvironmentVariable('DOCVIEW_RENDITION_UI_CASE','Process')
    $previousUnc=[Environment]::GetEnvironmentVariable('DOCVIEW_RENDITION_UI_UNC','Process')
    try{$env:DOCVIEW_RENDITION_UI_CASE=$Case;$env:DOCVIEW_RENDITION_UI_UNC=if($Unc){'1'}else{'0'}
        & "$tools\Invoke-DocViewUiScenario.ps1" -ScriptPath $PSCommandPath -ArtifactDirectory $ArtifactDirectory -TimeoutSeconds 600 -StepTimeoutSeconds 65
    }finally{[Environment]::SetEnvironmentVariable('DOCVIEW_RENDITION_UI_CASE',$previousCase,'Process');[Environment]::SetEnvironmentVariable('DOCVIEW_RENDITION_UI_UNC',$previousUnc,'Process')}
    return
}
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
. "$tools\Write-DocViewUiScenarioState.ps1"
$null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
$script:version=0;$script:handle=0;$process=$null
$children=[Collections.Generic.List[Diagnostics.Process]]::new();$checks=[Collections.Generic.List[string]]::new()
function Step([string]$Action){$script:version++;Write-Host "Rendition desktop: $Action";Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'state.json') ([pscustomobject]@{Version=$script:version;LastAction=$Action;ExpectedState=$Action;WindowHandle=$script:handle})}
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
function PickRendition([string]$Command,[bool]$MakeMain,[string]$Checkpoint){
    $script:handle=Window 'Save.Stand.Window';Act 'invoke' ('Save.Stand.'+$Command)
    Wait {(Picker) -ne 0} 'rendition owned picker opened'
    if($Case -eq 'CancelPicker'){
        Step 'cancel rendition source picker';$native=Picker
        $null=& "$tools\Invoke-DocViewUi.ps1" -Action close -ProcessId $process.Id -WindowHandle $native -TimeoutSeconds 8
        Wait {(Picker) -eq 0} 'rendition picker actually closed';return
    }
    Wait {$entry=PickerControl '1148';$entry -and $entry.Current.IsEnabled} 'rendition filename input ready'
    $native=Picker;Step 'choose synthetic rendition source'
    $null=& "$tools\Invoke-DocViewUi.ps1" -Action set-text -ProcessId $process.Id -WindowHandle $native -AutomationId '1148' -ControlType Edit -Text $fixture -TimeoutSeconds 8
    Wait {$open=PickerControl '1';$open -and $open.Current.IsEnabled} 'rendition native open ready'
    Step 'accept synthetic rendition source'
    $null=& "$tools\Invoke-DocViewUi.ps1" -Action invoke -ProcessId $process.Id -WindowHandle $native -AutomationId '1' -ControlType Button -TimeoutSeconds 8
    Wait {($script:handle=Window 'Save.Rendition.Window') -ne 0} 'captured existing target review opened'
    Wait {(Find 'Save.Rendition.Accept').Current.IsEnabled} 'rendition review ready'
    $toggle=(Find 'Save.Rendition.Main').GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern)
    if(($toggle.Current.ToggleState -eq [Windows.Automation.ToggleState]::On) -ne $MakeMain){Act 'toggle' 'Save.Rendition.Main'}
    Snapshot $Checkpoint
}
function SubmitRendition([bool]$StopAtReplacement=$false){
    Act 'invoke' 'Save.Rendition.Accept'
    Wait {(Window 'Save.Warnings.Window') -ne 0 -or (Window 'Save.Rendition.Confirmation.Window') -ne 0 -or
        (Find 'Save.Rendition.Status').Current.Name -match 'Изображение сохранено|Результат не подтверждён'} 'observed rendition result or explicit owned review' 60
    if((Window 'Save.Warnings.Window') -ne 0){
        $view=$script:handle;$script:handle=Window 'Save.Warnings.Window';Act 'invoke' 'Save.Warnings.Accept';$script:handle=$view
        Wait {(Window 'Save.Rendition.Confirmation.Window') -ne 0 -or (Find 'Save.Rendition.Status').Current.Name -match 'Изображение сохранено|Результат не подтверждён'} 'result after typed rendition warnings' 60
    }
    if($StopAtReplacement){Wait {(Window 'Save.Rendition.Confirmation.Window') -ne 0} 'replacement confirmation held';return}
    if((Window 'Save.Rendition.Confirmation.Window') -ne 0){
        $view=$script:handle;$script:handle=Window 'Save.Rendition.Confirmation.Window';Snapshot '05-replacement-confirmation';Act 'invoke' 'Save.Rendition.Confirmation.Accept';$script:handle=$view
    }
    Wait {(Find 'Save.Rendition.Status').Current.Name -match 'Изображение сохранено|Результат не подтверждён'} 'rendition actual outcome observed' 60
}
function CloseRendition{
    $script:handle=Window 'Save.Rendition.Window';Act 'close' '';Wait {(Window 'Save.Rendition.Window') -eq 0} 'rendition actual child exit'
    $script:handle=Window 'Save.Stand.Window';Wait {(Find 'Save.Stand.New').Current.IsEnabled} 'portable root command drained'
}
function PreserveCanonical{
    foreach($operation in @((Catalog).Operations)){
        $format=switch($operation.Stage.Artifact.Format){'Pdf'{'PDF'}'Tiff'{'TIF'}default{throw 'Unknown canonical format'}}
        $name=([guid]$operation.OperationId).ToString('N')+'.'+$format
        $path=Join-Path (Join-Path $archiveRoot 'Saved') $name
        if(-not (Test-Path -LiteralPath $path -PathType Leaf)){throw 'Canonical publication missing'}
        if(-not $canonical.ContainsKey($path)){$canonical[$path]=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash}
    }
}
try{
    $fixture='C:\docView_migration\TestArchive\v1\0000\00000001.pdf';$hash=(Get-FileHash -LiteralPath $fixture -Algorithm SHA256).Hash
    $scope=[guid]::NewGuid().ToString('N');$canonical=@{}
    $archiveRoot=if($Unc){'\\localhost\DocViewMigration_SaveSim'}else{'C:\docView_migration\TestArchive\SmbSaveSimulator'}
    $info=[Diagnostics.ProcessStartInfo]::new([IO.Path]::GetFullPath((Join-Path $tools '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe')))
    $info.Arguments=if($Unc){'--demo-save-unc'}else{'--demo-save'};$info.UseShellExecute=$false
    $info.EnvironmentVariables['DOCVIEW_ENVIRONMENT']='Development';$info.EnvironmentVariables['DOCVIEW_LOG_DIRECTORY']=Join-Path $ArtifactDirectory 'logs'
    $info.EnvironmentVariables['DOCVIEW_FULL_PAGE_CACHE_ENABLED']='false';$info.EnvironmentVariables['DOCVIEW_SAVE_SUBSET_SCOPE']=$scope
    $info.EnvironmentVariables['DOCVIEW_SAVE_SUBSET_RESPONSE_LOSS']='None'
    $info.EnvironmentVariables['DOCVIEW_SAVE_RENDITION_RESPONSE_LOSS']=if($Case -eq 'Unknown'){'Once'}else{'None'}
    $process=[Diagnostics.Process]::Start($info);$null=$process.Handle
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'owned-process.json') ([pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks})
    Wait {($script:handle=Window 'Save.Stand.Window') -ne 0} 'stand root created' 60
    Wait {(Find 'Save.Stand.New').Current.IsEnabled} 'stand initialized' 50
    Act 'invoke' 'Save.Stand.New';SaveForm $true
    Wait {(Window 'Save.New.Window') -eq 0} 'seed actual complete save closes form' 60
    PreserveCanonical;$seed=@((Catalog).Operations)[0];$expected=1
    PickRendition 'Rendition' $false '02-add-rendition-ready'
    if($Case -eq 'CancelPicker'){
        $script:handle=Window 'Save.Stand.Window';Wait {(Find 'Save.Stand.New').Current.IsEnabled} 'cancelled picker leaves target usable'
        if((Window 'Save.Rendition.Window') -ne 0){throw 'Cancel opened a rendition view'}
    }elseif($Case -eq 'CancelForm'){CloseRendition}
    else{
        SubmitRendition;Snapshot '03-add-rendition-result';CloseRendition;$expected=2;PreserveCanonical
        if($Case -eq 'Unknown'){
            $pending=@((Catalog).Operations)[1]
            foreach($command in @('New','Rendition','PrintedForm')){
                $script:handle=Window 'Save.Stand.Window';Act 'invoke' ('Save.Stand.'+$command)
                Wait {(Find 'Save.Stand.Status').Current.Name -match 'Новое сохранение недоступно'} 'unresolved rendition rejects interleaved writes'
                if((Picker) -ne 0 -or (Window 'Save.New.Window') -ne 0 -or @((Catalog).Operations).Count -ne 2){throw 'Unknown rendition displaced by a new write'}
            }
            Act 'invoke' 'Save.Stand.Reopen';Wait {(Find 'Save.Stand.Recovery').Current.IsEnabled} 'same-process reopen preserves rendition handle' 50
            Act 'invoke' 'Save.Stand.Recovery';Wait {($script:handle=Window 'Save.Recovery.Window') -ne 0} 'exact rendition recovery opened'
            Act 'invoke' 'Save.Recovery.Refresh';Wait {(Find 'Save.Recovery.Continue').Current.IsEnabled} 'readonly probe retains missing required groups' 50
            $ids='Документ: '+$pending.Identities.DocumentId+'; изображение: '+$pending.Identities.ImageId
            if((Find 'Save.Recovery.Identities').Current.Name -ne $ids){throw 'Reopened recovery escaped exact rendition identities'}
            Snapshot '04-rendition-readonly-recovery';Act 'invoke' 'Save.Recovery.Continue'
            Wait {($script:handle=Window 'Save.Completion.Window') -ne 0} 'fresh explicit missing-group completion'
            Act 'invoke' 'Save.Completion.Accept';Wait {($script:handle=Window 'Save.Recovery.Window') -ne 0} 'completion approval actually closed'
            Wait {(Find 'Save.Recovery.Status').Current.Name -match 'обязательные действия завершены'} 'rendition completion confirmed without file replay' 60
            Act 'close' '';Wait {(Window 'Save.Recovery.Window') -eq 0} 'exact recovery actual close'
            PickRendition 'Rendition' $false '05-next-rendition-after-resolution';CloseRendition
            $checks.Add('unknown holds all writes; exact reopen/readonly recovery/explicit completion restores admission without publication replay')
        }else{
            PickRendition 'PrintedForm' $true '04-first-printed-ready';SubmitRendition;CloseRendition;$expected=3;PreserveCanonical
            $firstPrinted=@((Catalog).Operations)[2]
            if($Case -eq 'DirtyCancel'){
                $script:handle=Window 'Save.Stand.Window';Act 'invoke' 'Save.Stand.OpenSaved'
                Wait {($script:handle=Window 'Save.Subset.Editor.Window') -ne 0} 'affected printed image shared editor opens' 50
                Wait {(Find 'Editor.RotateRight').Current.IsEnabled} 'printed shared editor ready' 50
                Act 'invoke' 'Editor.RotateRight';Wait {(Find 'Editor.Undo').Current.IsEnabled} 'affected printed draft becomes dirty'
            }
            PickRendition 'PrintedForm' $false '06-repeated-printed-ready';SubmitRendition $true
            $script:handle=Window 'Save.Rendition.Confirmation.Window';Snapshot '07-exact-all-matching-confirmation'
            if($Case -eq 'CloseReview'){$script:handle=Window 'Save.Stand.Window';TrackDecoders;Act 'close' ''}
            elseif($Case -eq 'CancelReplacement'){Act 'invoke' 'Save.Rendition.Confirmation.Cancel';CloseRendition}
            elseif($Case -eq 'DirtyCancel'){
                Act 'invoke' 'Save.Rendition.Confirmation.Accept';Wait {($script:handle=Window 'Editor.Draft.Window') -ne 0} 'replacement does not silently discard dirty editor'
                Act 'invoke' 'Editor.Draft.Cancel';Wait {(Window 'Editor.Draft.Window') -eq 0} 'dirty close explicitly cancelled'
                $script:handle=Window 'Save.Subset.Editor.Window';Wait {(Find 'Editor.Undo').Current.IsEnabled} 'cancel preserves actual dirty graph and editor';Snapshot '08-preserved-dirty-printed-editor'
                CloseRendition;CloseEditor
            }else{
                Act 'invoke' 'Save.Rendition.Confirmation.Accept';$script:handle=Window 'Save.Rendition.Window'
                Wait {(Find 'Save.Rendition.Status').Current.Name -match 'Изображение сохранено'} 'repeated replacement actual completion' 60
                CloseRendition;$expected=4;PreserveCanonical
                $state=Catalog;$images=@($state.Images|ForEach-Object {$_.Metadata});$history=@($state.PrintedReplacements)
                if($images.Count -ne 3 -or @($images|Where-Object PrintedFormId -eq 7).Count -ne 1 -or $history.Count -ne 1){throw 'Replacement did not preserve ordinary images and exact history'}
                if(@($images|Where-Object ImageId -eq $firstPrinted.Identities.ImageId).Count -ne 0 -or $state.Documents[0].MainImageId -ne $seed.Identities.ImageId){throw 'Removed printed main or non-main fallback differs from actual capture'}
                $script:handle=Window 'Save.Stand.Window'
                $list=Find 'Save.Stand.Images';$items=$list.FindAll([Windows.Automation.TreeScope]::Children,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::ListItem))
                if($items.Count -ne 3){throw 'Committed rendition list was not refreshed'}
                Snapshot '09-refreshed-committed-list'
                $checks.Add('new rendition, first printed main, repeated all-matching replacement, legacy main fallback and refreshed committed list')
            }
        }
    }
    if($Case -ne 'CloseReview'){$script:handle=Window 'Save.Stand.Window';TrackDecoders;Act 'close' ''}
    Step 'actual root and worker exits';if(-not $process.WaitForExit(30000) -or $process.ExitCode -ne 0){throw 'Root did not exit cleanly'}
    foreach($child in $children){if(-not $child.WaitForExit(5000)){throw 'Owned worker remained after root exit'}}
    if((Get-FileHash -LiteralPath $fixture -Algorithm SHA256).Hash -ne $hash){throw 'Original source changed'}
    if(@((Catalog).Operations).Count -ne $expected){throw 'Archive operation count indicates a replay or missing dispatch'}
    foreach($path in $canonical.Keys){if(-not (Test-Path -LiteralPath $path -PathType Leaf) -or (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $canonical[$path]){throw 'Old canonical content was removed or changed'}}
    $checks.Add('original and previously sealed canonical content unchanged; actual normal child/root exits; exact publication count')
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$true;Case=$Case;Checks=$checks;Unc=[bool]$Unc;Scope=$scope;ProductionParity=$false;NativeExitCode=$process.ExitCode})
}catch{
    $failure=$_
    try{if($process -and -not $process.HasExited){$inspection=& "$tools\Invoke-DocViewUi.ps1" -Action inspect -ProcessId $process.Id -WindowHandle $script:handle -TimeoutSeconds 5;Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'failure-ui.json') $inspection}}catch{}
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$false;Case=$Case;Checks=$checks;Failure=[string]$failure});throw $failure
}finally{
    if($process){if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)};$process.Dispose()}
    foreach($child in $children){try{if(-not $child.HasExited){$child.Kill();$null=$child.WaitForExit(5000)}}finally{$child.Dispose()}}
}
