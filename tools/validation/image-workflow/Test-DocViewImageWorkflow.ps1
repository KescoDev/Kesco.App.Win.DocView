<#
.SYNOPSIS
Connected trusted target/edit/SaveAll/replacement/deletion/recovery; actual local/UNC IO and no native SQL.
#>
[CmdletBinding()]
param([string]$ArtifactDirectory=(Join-Path $env:TEMP ('docview-image-ui-'+[guid]::NewGuid().ToString('N'))),
    [switch]$ScenarioWorker,[switch]$Unc=($env:DOCVIEW_IMAGE_UI_UNC -eq '1'),
    [ValidateSet('Full','LostSave','LostDelete')]
    [string]$Case=$(if($env:DOCVIEW_IMAGE_UI_CASE){$env:DOCVIEW_IMAGE_UI_CASE}else{'Full'}))
$ErrorActionPreference='Stop'
$tools=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
if(-not $ScenarioWorker){
    $previousCase=[Environment]::GetEnvironmentVariable('DOCVIEW_IMAGE_UI_CASE','Process')
    $previousUnc=[Environment]::GetEnvironmentVariable('DOCVIEW_IMAGE_UI_UNC','Process')
    try{$env:DOCVIEW_IMAGE_UI_CASE=$Case;$env:DOCVIEW_IMAGE_UI_UNC=if($Unc){'1'}else{'0'}
        & "$tools\Invoke-DocViewUiScenario.ps1" -ScriptPath $PSCommandPath -ArtifactDirectory $ArtifactDirectory -TimeoutSeconds 600 -StepTimeoutSeconds 65
    }finally{[Environment]::SetEnvironmentVariable('DOCVIEW_IMAGE_UI_CASE',$previousCase,'Process');[Environment]::SetEnvironmentVariable('DOCVIEW_IMAGE_UI_UNC',$previousUnc,'Process')}
    return
}
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
Add-Type -AssemblyName PresentationCore,WindowsBase
. "$tools\Write-DocViewUiScenarioState.ps1"
. "$tools\validation\post-merge\OwnedProcessIdentity.ps1"
$null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
$script:version=0;$script:handle=0;$process=$null
$children=[Collections.Generic.List[Diagnostics.Process]]::new();$checks=[Collections.Generic.List[string]]::new()
function Step([string]$Action){$script:version++;Write-Host "Image workflow: $Action";Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'state.json') ([pscustomobject]@{Version=$script:version;LastAction=$Action;ExpectedState=$Action;WindowHandle=$script:handle})}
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
function Snapshot([string]$Name){Step "checkpoint $Name";$null=& "$tools\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $script:handle -OutputPath (Join-Path $ArtifactDirectory ($Name+'-'+$script:version+'.png')) -TimeoutSeconds 8}
function TrackDecoders{
    foreach($row in @(Get-CimInstance Win32_Process -Filter ('ParentProcessId='+$process.Id))){
        if($row.Name -ne 'DocView.Imaging.Worker.exe' -or ($children.Id -contains [int]$row.ProcessId)){continue}
        try{$child=[Diagnostics.Process]::GetProcessById([int]$row.ProcessId);$null=$child.Handle;$children.Add($child)}
        catch{
            # A completed one-shot file job may exit between CIM enumeration and native handle acquisition.
            # It is not claimed as an observed decoder exit; persistent observed children remain mandatory.
            if(Get-Process -Id ([int]$row.ProcessId) -ErrorAction SilentlyContinue){throw}
        }
    }
}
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
function Catalog{$state=Get-Content (Join-Path $env:TEMP ('docview-save-simulator-'+$scope+'\catalog.bin')) -Raw -Encoding UTF8 | ConvertFrom-Json;if(-not $state.PSObject.Properties['DeletedImages']){throw 'Current catalog has no deletion history contract'};return $state}
function PickRendition([string]$Command,[bool]$MakeMain,[string]$Checkpoint){
    $script:handle=Window 'Save.Stand.Window';Act 'invoke' ('Save.Stand.'+$Command)
    Wait {(Picker) -ne 0} 'rendition owned picker opened'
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
function SelectRow([string]$Grid,[int]$Index){
    Step "select exact bounded $Grid row $Index"
    $items=(Find $Grid).FindAll([Windows.Automation.TreeScope]::Children,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::DataItem))
    if($Index -lt 0 -or $Index -ge $items.Count){throw 'Captured target row is unavailable'}
    $items[$Index].GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
}
function ChooseTarget([int]$ImageRow=0){
    $script:handle=Window 'Save.Stand.Window';Act 'invoke' 'Save.Stand.ChooseTarget'
    Wait {($script:handle=Window 'Save.Target.Window') -ne 0} 'trusted catalog selector actually opened'
    Wait {(Find 'Save.Target.Documents').Current.IsEnabled} 'bounded document metadata ready'
    $rows=(Find 'Save.Target.Documents').FindAll([Windows.Automation.TreeScope]::Children,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::DataItem))
    $chosen=-1
    for($index=0;$index -lt $rows.Count;$index++){
        $match=$rows[$index].FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty,[string]$seed.Identities.DocumentId))
        if($match){$chosen=$index;break}
    }
    if($chosen -lt 0){throw 'Original trusted document is absent from bounded page'}
    SelectRow 'Save.Target.Documents' $chosen
    Wait {(Find 'Save.Target.Accept').Current.IsEnabled} 'selected document images loaded lazily'
    SelectRow 'Save.Target.Images' $ImageRow;Snapshot ('target-'+$script:version)
    Act 'invoke' 'Save.Target.Accept';Wait {(Window 'Save.Target.Window') -eq 0} 'fresh exact target accepted and selector drained'
    $script:handle=Window 'Save.Stand.Window';Wait {(Find 'Save.Stand.OpenTarget').Current.IsEnabled} 'chosen target command admitted'
}
function OpenTarget{
    $script:handle=Window 'Save.Stand.Window';Act 'invoke' 'Save.Stand.OpenTarget'
    Wait {($script:handle=Window 'Save.Subset.Editor.Window') -ne 0} 'actual shared target editor opened' 50
    Wait {(Find 'Editor.RotateRight').Current.IsEnabled} 'current editor graph ready' 50
    WaitRenderedFixture
    TrackDecoders
}
function WaitRenderedFixture{
    Step 'actual synthetic page pixels visible, not only enabled editing commands'
    $watch=[Diagnostics.Stopwatch]::StartNew();$attempt=0
    do{
        $attempt++;$file=Join-Path $ArtifactDirectory ('render-check-'+$script:version+'-'+$attempt+'.png')
        $null=& "$tools\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $script:handle -OutputPath $file -TimeoutSeconds 8
        $stream=[IO.File]::OpenRead($file)
        try{$frame=[Windows.Media.Imaging.BitmapFrame]::Create($stream,[Windows.Media.Imaging.BitmapCreateOptions]::PreservePixelFormat,[Windows.Media.Imaging.BitmapCacheOption]::OnLoad)}finally{$stream.Dispose()}
        $bitmap=[Windows.Media.Imaging.FormatConvertedBitmap]::new($frame,[Windows.Media.PixelFormats]::Bgra32,$null,0)
        $stride=$bitmap.PixelWidth*4;$pixels=[byte[]]::new($stride*$bitmap.PixelHeight);$bitmap.CopyPixels($pixels,$stride,0);$blue=0;$green=0
        # Fixture-specific ink inside the full-page body, excluding thumbnails/toolbars/window chrome.
        for($y=120;$y -lt $bitmap.PixelHeight-60;$y+=4){for($x=200;$x -lt $bitmap.PixelWidth-50;$x+=4){
            $position=$y*$stride+$x*4;$b=$pixels[$position];$g=$pixels[$position+1];$r=$pixels[$position+2]
            if($b -gt 80 -and $b -lt 130 -and $g -gt 35 -and $g -lt 80 -and $r -lt 50){$blue++}
            if($g -gt 120 -and $g -lt 180 -and $r -lt 65 -and $b -lt 80){$green++}
        }}
        # The green footer is below the visible area in default fit-width mode; only the visible header is required.
        if($blue -gt 30){return}
        if($process.HasExited){throw 'Application exited before rendered viewport'}
        Start-Sleep -Milliseconds 150
    }while($watch.Elapsed.TotalSeconds -lt 50)
    throw 'Actual full-page synthetic pixels never appeared within the viewport deadline'
}
function DirtyCloseCancel{
    $script:handle=Window 'Save.Subset.Editor.Window';Act 'close' ''
    Wait {($script:handle=Window 'Editor.Draft.Window') -ne 0} 'dirty graph requires explicit disposition'
    Act 'invoke' 'Editor.Draft.Cancel';Wait {(Window 'Editor.Draft.Window') -eq 0} 'Cancel retains draft and original window'
    $script:handle=Window 'Save.Subset.Editor.Window';Wait {(Find 'Editor.Undo').Current.IsEnabled} 'same dirty graph retains undo';Snapshot 'dirty-retained'
}
function PreserveCanonical{
    foreach($operation in @((Catalog).Operations)){
        $format=switch($operation.Stage.Artifact.Format){'Pdf'{'PDF'}'Tiff'{'TIF'}default{throw 'Unknown canonical format'}}
        $path=Join-Path (Join-Path $archiveRoot 'Saved') (([guid]$operation.OperationId).ToString('N')+'.'+$format)
        if(-not (Test-Path -LiteralPath $path -PathType Leaf)){throw 'Canonical publication missing'}
        if(-not $canonical.ContainsKey($path)){$canonical[$path]=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash}
    }
}
function CloseReplacement{
    $script:handle=Window 'Save.Rendition.Window';Act 'close' '';Wait {(Window 'Save.Rendition.Window') -eq 0} 'replacement review actually closed'
    $script:handle=Window 'Save.Stand.Window';Wait {(Find 'Save.Stand.New').Current.IsEnabled} 'save command completion observed'
}
function ExactSaveRecovery{
    $script:handle=Window 'Save.Stand.Window';Act 'invoke' 'Save.Stand.Reopen'
    Wait {(Find 'Save.Stand.Recovery').Current.IsEnabled} 'runtime reopened while exact save handle retained' 50
    Act 'invoke' 'Save.Stand.Recovery';Wait {($script:handle=Window 'Save.Recovery.Window') -ne 0} 'original save recovery opened'
    Act 'invoke' 'Save.Recovery.Refresh';Wait {(Find 'Save.Recovery.Continue').Current.IsEnabled} 'readonly probe exposes missing groups without replay' 50
    $pending=@((Catalog).Operations)[-1]
    $expected='Документ: '+$pending.Identities.DocumentId+'; изображение: '+$pending.Identities.ImageId
    if((Find 'Save.Recovery.Identities').Current.Name -ne $expected){throw 'Recovery escaped original identity'}
    Snapshot 'exact-save-recovery';Act 'invoke' 'Save.Recovery.Continue'
    Wait {($script:handle=Window 'Save.Completion.Window') -ne 0} 'explicit completion approval opened'
    Act 'invoke' 'Save.Completion.Accept';Wait {($script:handle=Window 'Save.Recovery.Window') -ne 0} 'completion approval actually closed'
    Wait {(Find 'Save.Recovery.Status').Current.Name -match 'обязательные действия завершены'} 'required groups completed without repeated file save' 60
    Act 'close' '';Wait {(Window 'Save.Recovery.Window') -eq 0} 'exact recovery actually closed'
}
try{
    if(@(Get-Process DocView.Presentation.Wpf,testhost -ErrorAction SilentlyContinue | Where-Object { $_.SessionId -eq [Diagnostics.Process]::GetCurrentProcess().SessionId }).Count -ne 0){throw 'Dedicated stand already occupied; concurrent GUI/SQL stage forbidden'}
    $fixture='C:\docView_migration\TestArchive\v1\0000\00000001.pdf';$hash=(Get-FileHash -LiteralPath $fixture -Algorithm SHA256).Hash
    $scope=[guid]::NewGuid().ToString('N');$canonical=@{};$expected=1
    $archiveRoot=if($Unc){'\\localhost\DocViewMigration_SaveSim'}else{'C:\docView_migration\TestArchive\SmbSaveSimulator'}
    $info=[Diagnostics.ProcessStartInfo]::new([IO.Path]::GetFullPath((Join-Path $tools '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe')))
    $info.Arguments=if($Unc){'--demo-save-unc'}else{'--demo-save'};$info.UseShellExecute=$false
    $info.EnvironmentVariables['DOCVIEW_ENVIRONMENT']='Development';$info.EnvironmentVariables['DOCVIEW_LOG_DIRECTORY']=Join-Path $ArtifactDirectory 'logs'
    $info.EnvironmentVariables['DOCVIEW_FULL_PAGE_CACHE_ENABLED']='false';$info.EnvironmentVariables['DOCVIEW_SAVE_SUBSET_SCOPE']=$scope
    $info.EnvironmentVariables['DOCVIEW_SAVE_SUBSET_RESPONSE_LOSS']='None';$info.EnvironmentVariables['DOCVIEW_SAVE_RENDITION_RESPONSE_LOSS']='None'
    $info.EnvironmentVariables['DOCVIEW_SAVE_IMAGE_RESPONSE_LOSS']=switch($Case){'LostSave'{'Save'}'LostDelete'{'Delete'}default{'None'}}
    $process=[Diagnostics.Process]::Start($info);$null=$process.Handle
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'owned-process.json') ([pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks})
    Wait {($script:handle=Window 'Save.Stand.Window') -ne 0} 'stand root created' 60
    Wait {(Find 'Save.Stand.New').Current.IsEnabled} 'stand initialized' 50
    Act 'invoke' 'Save.Stand.New';SaveForm $true;Wait {(Window 'Save.New.Window') -eq 0} 'actual seed save complete' 60
    PreserveCanonical;$seed=@((Catalog).Operations)[0]
    $script:handle=Window 'Save.Stand.Window';Act 'invoke' 'Save.Stand.ChooseTarget'
    Wait {($script:handle=Window 'Save.Target.Window') -ne 0} 'idle selector opened before explicit cancellation'
    Wait {(Find 'Save.Target.Documents').Current.IsEnabled} 'idle selector read drained'
    Snapshot 'idle-selector-cancel';Act 'invoke' 'Save.Target.Cancel';Wait {(Window 'Save.Target.Window') -eq 0} 'idle selector HWND actually closes without WPF reentrant Close'
    if(@((Catalog).Operations).Count -ne 1){throw 'Cancelled selector mutated catalog'}
    ChooseTarget;OpenTarget;Act 'invoke' 'Editor.RotateRight';Wait {(Find 'Editor.Undo').Current.IsEnabled} 'captured graph became dirty'
    if($Case -eq 'Full'){
        $script:handle=Window 'Save.Stand.Window';Act 'invoke' 'Save.Stand.ReplaceImage'
        Wait {($script:handle=Window 'Save.Rendition.Window') -ne 0} 'same-image replacement review opened'
        Act 'invoke' 'Save.Rendition.Accept';Wait {($script:handle=Window 'Save.Image.Confirmation.Window') -ne 0} 'explicit captured replacement confirmation'
        Snapshot 'replacement-cancel';Act 'invoke' 'Save.Image.Confirmation.Cancel';CloseReplacement
        if(@((Catalog).Operations).Count -ne 1){throw 'Cancel dispatched a replacement'}
        $script:handle=Window 'Save.Subset.Editor.Window';Wait {(Find 'Editor.Undo').Current.IsEnabled} 'cancelled replacement retained dirty graph'
        $script:handle=Window 'Save.Stand.Window';Act 'invoke' 'Save.Stand.SaveAll';SaveForm $false
        Wait {(Window 'Save.New.Window') -eq 0} 'live SaveAll committed new document' 60
        $expected=2;PreserveCanonical;DirtyCloseCancel;CloseEditor
        ChooseTarget;OpenTarget;Act 'invoke' 'Editor.RotateRight';Wait {(Find 'Editor.Undo').Current.IsEnabled} 'second live capture dirty'
    }
    if($Case -ne 'LostDelete'){
        $script:handle=Window 'Save.Stand.Window';Act 'invoke' 'Save.Stand.ReplaceImage'
        Wait {($script:handle=Window 'Save.Rendition.Window') -ne 0} 'supported exact same-image replacement review'
        Act 'invoke' 'Save.Rendition.Accept';Wait {($script:handle=Window 'Save.Image.Confirmation.Window') -ne 0} 'fresh destination review before dispatch'
        Snapshot 'replacement-ready';Act 'invoke' 'Save.Image.Confirmation.Accept';$script:handle=Window 'Save.Rendition.Window'
        Wait {(Find 'Save.Rendition.Status').Current.Name -match 'Изображение сохранено|Результат не подтверждён'} 'actual replacement response observed' 60
        Snapshot 'replacement-result';CloseReplacement;$expected++;PreserveCanonical
        if($Case -eq 'LostSave'){
            $script:handle=Window 'Save.Stand.Window';Act 'invoke' 'Save.Stand.DeleteImage'
            Wait {(Find 'Save.Stand.Status').Current.Name -match 'Удаление недоступно'} 'unknown save blocks deletion before a new operation'
            CloseEditor;ExactSaveRecovery
        }else{DirtyCloseCancel;CloseEditor}
        if(@((Catalog).Operations).Count -ne $expected){throw 'SaveAll/replacement recovery repeated dispatch'}
        if(@((Catalog).Images|Where-Object {$_.Metadata.ImageId -eq $seed.Identities.ImageId}).Count -ne 1){throw 'Replacement changed source image identity'}
        ChooseTarget;OpenTarget;Snapshot 'reopened-current-content';CloseEditor
        $checks.Add('live SaveAll/replacement uses shared capture; cancel retains dirty/undo; exact IDs/current reopen and old canonical history retained')
    }else{CloseEditor}
    ChooseTarget
    $script:handle=Window 'Save.Stand.Window';Act 'invoke' 'Save.Stand.DeleteImage'
    Wait {($script:handle=Window 'Save.ImageDeletion.Window') -ne 0} 'main-image guarded deletion view opened'
    if((Find 'Save.ImageDeletion.Delete').Current.IsEnabled){throw 'Main image deletion admitted'}
    Snapshot 'main-delete-refused';Act 'close' '';Wait {(Window 'Save.ImageDeletion.Window') -eq 0} 'refused deletion actual close'
    PickRendition 'Rendition' $false 'ordinary-rendition-ready';Act 'invoke' 'Save.Rendition.Accept'
    Wait {(Window 'Save.Warnings.Window') -ne 0 -or (Find 'Save.Rendition.Status').Current.Name -match 'Изображение сохранено'} 'typed rendition review or observed completion' 60
    if((Window 'Save.Warnings.Window') -ne 0){$script:handle=Window 'Save.Warnings.Window';Act 'invoke' 'Save.Warnings.Accept';$script:handle=Window 'Save.Rendition.Window'}
    Wait {(Find 'Save.Rendition.Status').Current.Name -match 'Изображение сохранено'} 'ordinary rendition committed' 60
    CloseReplacement;$expected++;PreserveCanonical;ChooseTarget 1
    if($Case -eq 'Full'){
        OpenTarget;Act 'invoke' 'Editor.RotateRight';Wait {(Find 'Editor.Undo').Current.IsEnabled} 'deletion source has a dirty shared draft'
        $script:handle=Window 'Save.Stand.Window';Act 'invoke' 'Save.Stand.DeleteImage'
        Wait {($script:handle=Window 'Save.ImageDeletion.Window') -ne 0} 'delete owns current target review'
        Act 'invoke' 'Save.ImageDeletion.Delete';Wait {($script:handle=Window 'Save.Image.Confirmation.Window') -ne 0} 'delete confirmation does not discard editor'
        Act 'invoke' 'Save.Image.Confirmation.Accept';Wait {($script:handle=Window 'Editor.Draft.Window') -ne 0} 'affected draft requires its separate disposition'
        Act 'invoke' 'Editor.Draft.Cancel';Wait {(Window 'Editor.Draft.Window') -eq 0} 'dirty deletion cancellation actually closed prompt'
        if(@((Catalog).DeletedImages).Count -ne 0){throw 'Dirty Cancel dispatched deletion'}
        $script:handle=Window 'Save.Subset.Editor.Window';Wait {(Find 'Editor.Undo').Current.IsEnabled} 'deletion Cancel retains original dirty/undo state';Snapshot 'delete-dirty-retained'
        $script:handle=Window 'Save.ImageDeletion.Window';Act 'close' '';Wait {(Window 'Save.ImageDeletion.Window') -eq 0} 'cancelled deletion view drained'
        CloseEditor;ChooseTarget 1
    }
    $script:handle=Window 'Save.Stand.Window';Act 'invoke' 'Save.Stand.DeleteImage'
    Wait {($script:handle=Window 'Save.ImageDeletion.Window') -ne 0} 'allowed non-main deletion view opened'
    Act 'invoke' 'Save.ImageDeletion.Delete';Wait {($script:handle=Window 'Save.Image.Confirmation.Window') -ne 0} 'explicit metadata-only delete review'
    Snapshot 'delete-cancel';Act 'invoke' 'Save.Image.Confirmation.Cancel';$script:handle=Window 'Save.ImageDeletion.Window'
    Wait {(Find 'Save.ImageDeletion.Delete').Current.IsEnabled} 'Cancel leaves delete unsubmitted'
    if(@((Catalog).DeletedImages).Count -ne 0){throw 'Cancelled deletion wrote history'}
    Act 'invoke' 'Save.ImageDeletion.Delete';Wait {($script:handle=Window 'Save.Image.Confirmation.Window') -ne 0} 'reconfirmed same current image'
    Act 'invoke' 'Save.Image.Confirmation.Accept';$script:handle=Window 'Save.ImageDeletion.Window'
    Wait {(Find 'Save.ImageDeletion.Status').Current.Name -match 'Изображение удалено|Удаление не подтверждено'} 'actual one-shot delete response' 60
    Snapshot 'delete-result';Act 'close' '';Wait {(Window 'Save.ImageDeletion.Window') -eq 0} 'delete result retained through child closure'
    if($Case -eq 'LostDelete'){
        $script:handle=Window 'Save.Stand.Window';Act 'invoke' 'Save.Stand.New'
        Wait {(Find 'Save.Stand.Status').Current.Name -match 'Новое сохранение недоступно'} 'unknown deletion blocks new save'
        Act 'invoke' 'Save.Stand.Reopen';Wait {(Find 'Save.Stand.DeletionRecovery').Current.IsEnabled} 'reopen retains original deletion handle' 50
        Act 'invoke' 'Save.Stand.DeletionRecovery';Wait {($script:handle=Window 'Save.ImageDeletion.Window') -ne 0} 'exact readonly deletion recovery opened'
        Wait {(Find 'Save.ImageDeletion.Status').Current.Name -match 'Изображение удалено'} 'immutable original deletion proof recovered' 50
        Snapshot 'exact-delete-recovery';Act 'close' '';Wait {(Window 'Save.ImageDeletion.Window') -eq 0} 'readonly recovery actually closed'
    }
    $state=Catalog
    if(@($state.DeletedImages).Count -ne 1 -or @($state.Images|Where-Object {$_.Metadata.DocumentId -eq $seed.Identities.DocumentId}).Count -ne 1){throw 'Delete repeated effects or removed the wrong metadata'}
    $checks.Add('main guard; allowed non-main explicit cancel and one-shot removal; historical save files preserved; exact lost-response recovery where armed')
    $script:handle=Window 'Save.Stand.Window';Snapshot 'final-current-list';TrackDecoders;Act 'close' ''
    Step 'actual root and owned worker exits'
    if(-not $process.WaitForExit(30000) -or $process.ExitCode -ne 0){throw 'Root failed normal exit'}
    $decoderExits=@(foreach($child in $children){
        $signaled=$child.WaitForExit(5000)
        [pscustomobject]@{Id=$child.Id;Signaled=$signaled;FrameworkExitCode=if($signaled){$child.ExitCode}else{$null};NativeExitCode=if($signaled){[DocViewValidation.FrameworkProcessExit]::Read($child)}else{$null}}
    })
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'decoder-exits.json') $decoderExits
    if(@($decoderExits|Where-Object {-not $_.Signaled -or $_.NativeExitCode -ne 0}).Count){throw 'Owned decoder failed normal exit'}
    if((Get-FileHash -LiteralPath $fixture -Algorithm SHA256).Hash -ne $hash){throw 'Original source changed'}
    if(@((Catalog).Operations).Count -ne $expected){throw 'Archive publication count differs from explicit accepted actions'}
    foreach($path in $canonical.Keys){if(-not (Test-Path -LiteralPath $path -PathType Leaf) -or (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $canonical[$path]){throw 'Historical canonical bytes changed or disappeared'}}
    $checks.Add('source and canonical hashes unchanged; no automatic replay; actual normal root/owned decoder exits')
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$true;Case=$Case;Checks=$checks;Unc=[bool]$Unc;Scope=$scope;ProductionParity=$false;NativeExitCode=$process.ExitCode;OwnedDecoderExitCodes=@($decoderExits|ForEach-Object NativeExitCode)})
}catch{
    $failure=$_
    try{if($process -and -not $process.HasExited){$inspection=& "$tools\Invoke-DocViewUi.ps1" -Action inspect -ProcessId $process.Id -WindowHandle $script:handle -TimeoutSeconds 5;Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'failure-ui.json') $inspection}}catch{}
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$false;Case=$Case;Unc=[bool]$Unc;Scope=$scope;Checks=$checks;Failure=[string]$failure});throw $failure
}finally{
    if($process){if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)};$process.Dispose()}
    foreach($child in $children){try{if(-not $child.HasExited){$child.Kill();$null=$child.WaitForExit(5000)}}finally{$child.Dispose()}}
}
