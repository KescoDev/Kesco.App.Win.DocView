#requires -Version 5.1
<# Actual published demo UI, invocation-owned job, finite deadlines, no native DB/document effects. #>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$PackageDirectory,
    [Parameter(Mandatory)][ValidatePattern('^[A-Fa-f0-9]{64}$')][string]$ExpectedManifestSha256,
    [string]$ArtifactDirectory=(Join-Path ([IO.Path]::GetTempPath()) ('DocView-B19-published-ui-'+[guid]::NewGuid().ToString('N'))),
    [switch]$ExtendedPreferences,
    [string]$AdmissionFile)
$ErrorActionPreference='Stop'
$checkout=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$artifact=[IO.Path]::GetFullPath($ArtifactDirectory)
$package=[IO.Path]::GetFullPath($PackageDirectory)
if(-not $artifact.StartsWith([IO.Path]::GetTempPath().TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'PRIVATE_TEMP_REQUIRED'}
. (Join-Path $checkout 'tools/Write-DocViewUiScenarioState.ps1')
if(-not $AdmissionFile){
    . (Join-Path $checkout 'tools/deployment/PackageIntegrity.ps1')
    if((Get-FileHash -LiteralPath (Join-Path $package 'package-manifest.json')).Hash -ne $ExpectedManifestSha256){throw 'PACKAGE_TRUST_MISMATCH'}
    $null=Test-DocViewPackageManifest $package
    if(Test-Path -LiteralPath $artifact){throw 'NEW_PRIVATE_TEMP_REQUIRED'}
    $null=New-Item -ItemType Directory -Path $artifact
    . (Join-Path $checkout 'tools/validation/post-merge/OwnedProcessIdentity.ps1')
    foreach($value in @($PSCommandPath,$artifact,$package)){if($value.Contains('"')){throw 'LITERAL_ARGUMENTS_REQUIRED'}}
    $barrier=Join-Path $artifact 'admitted'
    $arguments='-NoProfile -NonInteractive -STA -ExecutionPolicy Bypass -File "'+$PSCommandPath+'" -PackageDirectory "'+$package+'" -ExpectedManifestSha256 '+$ExpectedManifestSha256+' -ArtifactDirectory "'+$artifact+'" -AdmissionFile "'+$barrier+'"'
    if($ExtendedPreferences){$arguments+=' -ExtendedPreferences'}
    $start=[Diagnostics.ProcessStartInfo]::new((Join-Path $PSHOME 'powershell.exe'),$arguments)
    $start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
    $mutex=[Threading.Mutex]::new($false,('Local\DocView.B19.PublishedUI.'+[guid]::NewGuid().ToString('N')))
    $held=$false;$success=$false
    try{
        $held=$mutex.WaitOne(0);if(-not $held){throw 'OWN_MUTEX_UNAVAILABLE'}
        $result=Invoke-DocViewOwnedProcess -StartInfo $start -ArtifactDirectory $artifact -AdmissionFile $barrier -DeadlineSeconds 180
        $success=$result.Success;$result
    }finally{
        $returned=$false;if($held){$mutex.ReleaseMutex();$returned=$true};$mutex.Dispose()
        Write-DocViewScenarioJson (Join-Path $artifact 'invocation-release.json') ([pscustomobject]@{Success=$success;MutexReturned=$returned;SharedAdmission=$false})
    }
    return
}
$barrierWatch=[Diagnostics.Stopwatch]::StartNew()
while(-not [IO.File]::Exists($AdmissionFile)){if($barrierWatch.Elapsed.TotalSeconds -gt 30){throw 'ADMISSION_DEADLINE'};Start-Sleep -Milliseconds 20}
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
Add-Type -AssemblyName System.Windows.Forms
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class B19WindowNative {
    [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
}
'@
$checks=[Collections.Generic.List[string]]::new();$metrics=[Collections.Generic.List[object]]::new()
$process=$null;$step='launch';$normal=$false
$dpi=$null;$privateRuntime=$false
$receipt=Get-Content -LiteralPath (Join-Path $package 'publish-receipt.json') -Raw -Encoding UTF8 | ConvertFrom-Json
function Step([string]$Name){$script:step=$Name;Write-DocViewScenarioJson (Join-Path $artifact 'state.json') ([pscustomobject]@{LastAction=$Name;Utc=[DateTime]::UtcNow.ToString('o')})}
function Assert([string]$Name,[bool]$Condition){if(-not $Condition){throw ('ASSERTION_'+$Name)};$checks.Add($Name)}
function Wait([string]$Name,[scriptblock]$Condition){Step $Name;$watch=[Diagnostics.Stopwatch]::StartNew();do{if(& $Condition){return};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt 20);throw ('WAIT_'+$Name)}
function Find($Root,[string]$Id){
    foreach($element in $Root.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.Condition]::TrueCondition)){
        if($element.Current.AutomationId -eq $Id){return $element}
    }
    $condition=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id)
    $found=$Root.FindFirst([Windows.Automation.TreeScope]::Descendants,$condition)
    if($null -ne $found){return $found}
    # WPF popup roots may be outside their owner's UIA descendants. Search only this retained PID.
    if($Root -eq $script:main){
        $own=[Windows.Automation.AutomationElement]::RootElement.FindAll([Windows.Automation.TreeScope]::Children,
            [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$process.Id))
        foreach($window in $own){$found=$window.FindFirst([Windows.Automation.TreeScope]::Descendants,$condition);if($null -ne $found){return $found}}
    }
    return $null
}
function OwnWindow([string]$Id){
    $condition=[Windows.Automation.AndCondition]::new(
        [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$process.Id),
        [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))
    $found=[Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Children,$condition)
    if($null -eq $found -and $null -ne $script:main){$found=$script:main.FindFirst([Windows.Automation.TreeScope]::Descendants,$condition)}
    return $found
}
function Invoke($Element){Assert 'invoke_available' ($null -ne $Element -and $Element.Current.IsEnabled);$Element.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()}
function Menu([string]$Id){
    Step ('menu_'+$Id)
    try{$main.SetFocus()}catch [InvalidOperationException]{}
    $activated=[B19WindowNative]::SetForegroundWindow($process.MainWindowHandle)
    $focusWait=[Diagnostics.Stopwatch]::StartNew()
    while([B19WindowNative]::GetForegroundWindow() -ne $process.MainWindowHandle -and $focusWait.ElapsedMilliseconds -lt 1000){Start-Sleep -Milliseconds 20}
    if([B19WindowNative]::GetForegroundWindow() -ne $process.MainWindowHandle){
        # Existing WindowDriver.Focus recovery: only this enabled owned nonmodal window changes state.
        # No unrelated input queues or foreground-lock settings are touched.
        $ownedWindow=$main.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern)
        $prior=$ownedWindow.Current.WindowVisualState
        if($main.Current.IsEnabled -and -not $ownedWindow.Current.IsModal){
            $ownedWindow.SetWindowVisualState([Windows.Automation.WindowVisualState]::Minimized)
            $restoreState=if($prior -eq [Windows.Automation.WindowVisualState]::Minimized){[Windows.Automation.WindowVisualState]::Normal}else{$prior}
            $ownedWindow.SetWindowVisualState($restoreState)
            $activated=[B19WindowNative]::SetForegroundWindow($process.MainWindowHandle)
            $focusWait.Restart()
            while([B19WindowNative]::GetForegroundWindow() -ne $process.MainWindowHandle -and $focusWait.ElapsedMilliseconds -lt 1000){Start-Sleep -Milliseconds 20}
        }
    }
    $group=Find $main 'Menu.Settings';$expansion=$group.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern)
    Write-DocViewScenarioJson (Join-Path $artifact 'owned-window-diagnostics.json') ([pscustomobject]@{
        MainOffscreen=$main.Current.IsOffscreen;MainEnabled=$main.Current.IsEnabled;MainBounds=$main.Current.BoundingRectangle.ToString();
        MenuOffscreen=$group.Current.IsOffscreen;MenuEnabled=$group.Current.IsEnabled;MenuBounds=$group.Current.BoundingRectangle.ToString()
        ForegroundRequested=$activated;ForegroundOwned=[B19WindowNative]::GetForegroundWindow() -eq $process.MainWindowHandle
    })
    if([B19WindowNative]::GetForegroundWindow() -ne $process.MainWindowHandle){throw 'GUI_FOREGROUND_UNAVAILABLE'}
    $expansion.Expand()
    Start-Sleep -Milliseconds 250
    $menuDiagnostics=@($group.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.Condition]::TrueCondition) | ForEach-Object {
        [pscustomobject]@{Id=$_.Current.AutomationId;Enabled=$_.Current.IsEnabled;Offscreen=$_.Current.IsOffscreen;Class=$_.Current.ClassName}
    })
    Write-DocViewScenarioJson (Join-Path $artifact 'owned-menu-diagnostics.json') ([pscustomobject]@{Expanded=$expansion.Current.ExpandCollapseState.ToString();Children=$menuDiagnostics})
    $target=Find $group $Id
    Write-DocViewScenarioJson (Join-Path $artifact 'menu-lookup.json') ([pscustomobject]@{RequestedId=$Id;Found=$null -ne $target})
    Invoke $target
}
function Value($Element){$Element.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value}
function SetValue($Element,[string]$Value){$Element.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($Value)}
function Escape-OwnedDialog($Dialog){
    $handle=[IntPtr]$Dialog.Current.NativeWindowHandle
    $owner=[uint32]0;$null=[B19WindowNative]::GetWindowThreadProcessId($handle,[ref]$owner)
    Assert 'keyboard_dialog_owned' ($owner -eq $process.Id -and $handle -ne [IntPtr]::Zero)
    try{$Dialog.SetFocus()}catch [InvalidOperationException]{}
    $null=[B19WindowNative]::SetForegroundWindow($handle);Start-Sleep -Milliseconds 200
    Assert 'keyboard_foreground_is_exact_owned_dialog' ([B19WindowNative]::GetForegroundWindow() -eq $handle)
    [System.Windows.Forms.SendKeys]::SendWait('{ESC}')
}
function Metric([string]$Phase){$process.Refresh();$metrics.Add([pscustomobject]@{Phase=$Phase;WorkingSet=$process.WorkingSet64;PeakWorkingSet=$process.PeakWorkingSet64;Handles=$process.HandleCount;CpuMilliseconds=$process.TotalProcessorTime.TotalMilliseconds})}
function Select-Caption($Combo,[string]$Caption){
    $combo=$Combo
    $combo.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    $option=$combo.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty,$Caption))
    # DisplayMemberPath can expose the caption on a TextBlock inside the real ComboBoxItem.
    $selection=$null;$depth=0
    while($null -ne $option -and $option.Current.ProcessId -eq $process.Id -and $depth++ -lt 8){
        if($option.TryGetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern,[ref]$selection)){break}
        $option=[Windows.Automation.TreeWalker]::ControlViewWalker.GetParent($option)
    }
    Assert 'language_option_exists' ($null -ne $selection);$selection.Select()
}
function Language([string]$Caption,[string]$ExpectedMenu){
    Menu 'Menu.Language';Wait 'language_dialog' {$null -ne (OwnWindow 'Settings.Language.Window')}
    $dialog=OwnWindow 'Settings.Language.Window';$combo=Find $dialog 'Settings.Language.Choice'
    Select-Caption $combo $Caption
    Invoke (Find $dialog 'Settings.Language.Apply');Wait 'language_dialog_closed' {$null -eq (OwnWindow 'Settings.Language.Window')}
    Wait ('language_caption_'+$ExpectedMenu) {(Find $main 'Menu.Settings').Current.Name -eq $ExpectedMenu}
    $checks.Add('confirmed_locale_'+$ExpectedMenu)
}
try{
    $profile=Join-Path $artifact 'display.json';$log=Join-Path $artifact 'logs'
    $start=[Diagnostics.ProcessStartInfo]::new((Join-Path $package 'DocView.Presentation.Wpf.exe'),('--demo --full-page-cache false --demo-display-profile "'+$profile+'" --log-directory "'+$log+'"'))
    $start.UseShellExecute=$false;$start.WorkingDirectory=$artifact
    $start.EnvironmentVariables['DOTNET_ROOT']=Join-Path $artifact 'missing-global-runtime'
    $start.EnvironmentVariables['DOTNET_ROOT_X64']=Join-Path $artifact 'missing-global-runtime'
    $start.EnvironmentVariables['PATH']=Join-Path $env:SystemRoot 'System32'
    $bundleRoot=Join-Path $artifact 'owned bundle'
    $start.EnvironmentVariables['DOTNET_BUNDLE_EXTRACT_BASE_DIR']=$bundleRoot
    $process=[Diagnostics.Process]::Start($start);$null=$process.Handle
    Write-DocViewScenarioJson (Join-Path $artifact 'owned-process.json') ([pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks;SessionId=$process.SessionId})
    Wait 'main_created' {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero}
    $script:main=[Windows.Automation.AutomationElement]::FromHandle($process.MainWindowHandle)
    Wait 'bounded_page_ready' {$null -ne (Find $main 'Archive.Refresh') -and (Find $main 'Archive.Refresh').Current.IsEnabled}
    Wait 'first_work_rows_ready' {$null -ne (Find $main 'Document.1') -or $null -ne (Find $main 'Document.125')}
    $dpi=[B19WindowNative]::GetDpiForWindow($process.MainWindowHandle)
    $process.Refresh()
    $core=@($process.Modules | Where-Object ModuleName -eq 'coreclr.dll')
    $runtimeDirectory=if($receipt.PrivateSharedRuntime){Join-Path $package 'Runtime'}else{$bundleRoot}
    Write-DocViewScenarioJson (Join-Path $artifact 'owned-runtime-origin.json') ([pscustomobject]@{
        PrivateSharedRuntime=$receipt.PrivateSharedRuntime;ExpectedDirectory=$runtimeDirectory;LoadedCoreClr=@($core | ForEach-Object FileName);OwnedBundleRoot=$bundleRoot
    })
    $privateRuntime=$core.Count -eq 1 -and $core[0].FileName.StartsWith($runtimeDirectory+'\',[StringComparison]::OrdinalIgnoreCase)
    if(-not $receipt.PrivateSharedRuntime -and $receipt.MainSelfContained -and $receipt.MainSingleFile -and $core.Count -eq 0){
        . (Join-Path $PSScriptRoot 'SingleFileRuntime.ps1')
        $mainImage=Join-Path $package 'DocView.Presentation.Wpf.exe'
        $privateRuntime=$process.MainModule.FileName -eq $mainImage -and
            (Get-FileHash -LiteralPath $mainImage).Hash -eq $receipt.MainSha256 -and
            [DocViewB20.SingleFileImage]::HasCoreClr($mainImage)
        Assert 'actual_pinned_static_coreclr_image' $privateRuntime
    }
    Assert 'actual_private_runtime_origin' $privateRuntime
    Metric 'main-ready'
    Menu 'Menu.MessageSettings';Wait 'messages_dialog' {$null -ne (OwnWindow 'Settings.Messages.Window')}
    $dialog=OwnWindow 'Settings.Messages.Window';$delay=Find $dialog 'Settings.Messages.ReadTimeout'
    Assert 'default_5000' ((Value $delay) -eq '5000');SetValue $delay 'bad'
    Assert 'invalid_input_disables_apply' (-not (Find $dialog 'Settings.Messages.Apply').Current.IsEnabled)
    SetValue $delay '12000';Invoke (Find $dialog 'Settings.Messages.Cancel');Wait 'cancel_closed' {$null -eq (OwnWindow 'Settings.Messages.Window')}
    Menu 'Menu.MessageSettings';Wait 'reopened' {$null -ne (OwnWindow 'Settings.Messages.Window')}
    $dialog=OwnWindow 'Settings.Messages.Window';Assert 'cancel_preserved' ((Value (Find $dialog 'Settings.Messages.ReadTimeout')) -eq '5000')
    SetValue (Find $dialog 'Settings.Messages.ReadTimeout') '0';Invoke (Find $dialog 'Settings.Messages.Apply');Wait 'apply_closed' {$null -eq (OwnWindow 'Settings.Messages.Window')}
    Menu 'Menu.MessageSettings';Wait 'confirmed_reopen' {$null -ne (OwnWindow 'Settings.Messages.Window')}
    $dialog=OwnWindow 'Settings.Messages.Window';Assert 'confirmed_zero_roundtrip' ((Value (Find $dialog 'Settings.Messages.ReadTimeout')) -eq '0')
    Invoke (Find $dialog 'Settings.Messages.Defaults');Assert 'defaults_are_detached' ((Value (Find $dialog 'Settings.Messages.ReadTimeout')) -eq '5000')
    Invoke (Find $dialog 'Settings.Messages.Cancel');Wait 'defaults_cancel_closed' {$null -eq (OwnWindow 'Settings.Messages.Window')}
    Menu 'Menu.MessageSettings';Wait 'keyboard_cancel_dialog' {$null -ne (OwnWindow 'Settings.Messages.Window')}
    $dialog=OwnWindow 'Settings.Messages.Window';SetValue (Find $dialog 'Settings.Messages.ReadTimeout') '8000'
    Escape-OwnedDialog $dialog;Wait 'keyboard_cancel_closed' {$null -eq (OwnWindow 'Settings.Messages.Window')}
    Menu 'Menu.MessageSettings';Wait 'keyboard_cancel_reopen' {$null -ne (OwnWindow 'Settings.Messages.Window')}
    $dialog=OwnWindow 'Settings.Messages.Window';Assert 'escape_cancel_preserved_confirmed_zero' ((Value (Find $dialog 'Settings.Messages.ReadTimeout')) -eq '0')
    Invoke (Find $dialog 'Settings.Messages.Cancel');Wait 'keyboard_case_closed' {$null -eq (OwnWindow 'Settings.Messages.Window')}
    Language 'English' 'Settings'
    if($ExtendedPreferences){
        Assert 'typed_main_header_english' ((Find $main 'Archive.Column.Title').Current.Name -eq 'Title')
        Invoke (Find $main 'Archive.Column.Title')
        Wait 'sorted_typed_header_keeps_confirmed_english' {(Find $main 'Archive.Column.Title').Current.Name -eq 'Title [1]'}
        $checks.Add('sorted_typed_header_keeps_confirmed_english')
        Menu 'Menu.Columns';Wait 'localized_columns_dialog' {$null -ne (OwnWindow 'Columns.Window')}
        $columns=OwnWindow 'Columns.Window';Assert 'localized_columns_title' ($columns.Current.Name -eq 'Column settings')
        Escape-OwnedDialog $columns;Wait 'columns_keyboard_cancel' {$null -eq (OwnWindow 'Columns.Window')}
    }
    Language 'Eesti' 'Seaded';Language 'Русский' 'Настройки'
    if($ExtendedPreferences){
        Assert 'sorted_header_locale_switch_preserves_priority' ((Find $main 'Archive.Column.Title').Current.Name -eq 'Название [1]')
        $row=Find $main 'Document.1';if($null -eq $row){$row=Find $main 'Document.125'}
        if($null -eq $row){
            $row=@($main.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::DataItem)) |
                Where-Object {$_.Current.ProcessId -eq $process.Id -and $_.Current.AutomationId -match '^Document\.[0-9]+$'} | Select-Object -First 1)[0]
        }
        Assert 'visible_owned_document_row_available' ($null -ne $row)
        $row.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
        Wait 'document_window_command_ready' {(Find $main 'Toolbar.NewWindow').Current.IsEnabled}
        Invoke (Find $main 'Toolbar.NewWindow');Wait 'standalone_document' {$null -ne (OwnWindow 'Document.Window')}
        $child=OwnWindow 'Document.Window';$placement=Find $child 'Document.MessagePlacement'
        Select-Caption $placement 'Сообщения снизу';Wait 'standalone_messages_below' {$null -ne (Find $child 'Document.MessageSplitter')}
        $child.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).Close();Wait 'standalone_closed' {$null -eq (OwnWindow 'Document.Window')}
        Invoke (Find $main 'Toolbar.NewWindow');Wait 'standalone_reopened' {$null -ne (OwnWindow 'Document.Window')}
        $child=OwnWindow 'Document.Window';$placement=Find $child 'Document.MessagePlacement'
        $selected=$placement.GetCurrentPattern([Windows.Automation.SelectionPattern]::Pattern).GetSelection()
        Assert 'standalone_layout_roundtrip' ($selected.Count -eq 1 -and $selected[0].Current.Name -eq 'Сообщения снизу')
        $child.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).Close();Wait 'standalone_final_closed' {$null -eq (OwnWindow 'Document.Window')}
    }
    Metric 'preferences-complete'
    Step 'owned_main_close';$main.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).Close()
    Assert 'actual_normal_main_exit' ($process.WaitForExit(30000) -and $process.ExitCode -eq 0);$normal=$true
    Write-DocViewScenarioJson (Join-Path $artifact 'result.json') ([pscustomobject]@{Success=$true;Mode='Published explicit demo; no native SQL writes';Checks=$checks.ToArray();Metrics=$metrics.ToArray();NativeDpi=$dpi;PairedLegacy=$false;OrdinaryOperatorVerified=$false;SdkRequired=$false;GlobalRuntimeRequired=$false;NormalMainExit=$normal})
}catch{
    $failureCode=if($_.Exception.Message -eq 'GUI_FOREGROUND_UNAVAILABLE'){'GUI_FOREGROUND_UNAVAILABLE'}else{'UI_STEP_FAILED'}
    Write-DocViewScenarioJson (Join-Path $artifact 'result.json') ([pscustomobject]@{Success=$false;FirstFailureStep=$step;FailureCode=$failureCode;FailureType=$_.Exception.GetType().Name;NormalMainExit=$normal;ActualPrivateRuntime=$privateRuntime;NativeDpi=$dpi;Checks=$checks.ToArray();Metrics=$metrics.ToArray()})
    throw
}finally{
    if($process){if(-not $process.HasExited){$null=$process.CloseMainWindow();$null=$process.WaitForExit(3000)};$process.Dispose()}
}
