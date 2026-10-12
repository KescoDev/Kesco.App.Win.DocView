#requires -Version 5.1
<# Actual published or explicitly selected developer-build demo UI. Finite owned job, no native DB/document effects. #>
[CmdletBinding()]
param([Parameter(Mandatory)][Alias('BuildDirectory')][string]$PackageDirectory,
    [ValidatePattern('^[A-Fa-f0-9]{64}$')][string]$ExpectedManifestSha256,
    [switch]$DevelopmentBuild,
    [ValidatePattern('^[A-Fa-f0-9]{64}$')][string]$ExpectedMainSha256,
    [ValidatePattern('^[A-Fa-f0-9]{64}$')][string]$ExpectedManagedAssemblySha256,
    [string]$ArtifactDirectory=(Join-Path ([IO.Path]::GetTempPath()) ('DocView-B19-published-ui-'+[guid]::NewGuid().ToString('N'))),
    [switch]$ExtendedPreferences,
    [switch]$ThumbnailPreferences,
    [switch]$IndependentWindowOnly,
    [switch]$LinkPreferencesOnly,
    [switch]$LoadPreferencesOnly,
    [switch]$KeyboardReopen,
    [switch]$DiagnosticUiCommands,
    [string]$AdmissionFile)
$ErrorActionPreference='Stop'
if($IndependentWindowOnly -and -not $ExtendedPreferences){throw 'INDEPENDENT_CASE_REQUIRES_EXTENDED_PREFERENCES'}
$checkout=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$artifact=[IO.Path]::GetFullPath($ArtifactDirectory)
$package=[IO.Path]::GetFullPath($PackageDirectory)
$mainFileName=if(Test-Path -LiteralPath (Join-Path $package 'DocView.exe')){'DocView.exe'}else{'DocView.Presentation.Wpf.exe'}
if(-not $artifact.StartsWith([IO.Path]::GetTempPath().TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'PRIVATE_TEMP_REQUIRED'}
. (Join-Path $checkout 'tools/Write-DocViewUiScenarioState.ps1')
if(-not $AdmissionFile){
    if($DevelopmentBuild){
        if(-not $ExpectedMainSha256 -or -not $ExpectedManagedAssemblySha256 -or
            (Get-FileHash -LiteralPath (Join-Path $package $mainFileName)).Hash -ne $ExpectedMainSha256 -or
            (Get-FileHash -LiteralPath (Join-Path $package 'DocView.Presentation.Wpf.dll')).Hash -ne $ExpectedManagedAssemblySha256){throw 'BUILD_TRUST_MISMATCH'}
    }else{
        if(-not $ExpectedManifestSha256){throw 'PACKAGE_TRUST_REQUIRED'}
        . (Join-Path $checkout 'tools/deployment/PackageIntegrity.ps1')
        if((Get-FileHash -LiteralPath (Join-Path $package 'package-manifest.json')).Hash -ne $ExpectedManifestSha256){throw 'PACKAGE_TRUST_MISMATCH'}
        $null=Test-DocViewPackageManifest $package
    }
    if(Test-Path -LiteralPath $artifact){throw 'NEW_PRIVATE_TEMP_REQUIRED'}
    $null=New-Item -ItemType Directory -Path $artifact
    . (Join-Path $checkout 'tools/validation/post-merge/OwnedProcessIdentity.ps1')
    foreach($value in @($PSCommandPath,$artifact,$package)){if($value.Contains('"')){throw 'LITERAL_ARGUMENTS_REQUIRED'}}
    $barrier=Join-Path $artifact 'admitted'
    $arguments='-NoProfile -NonInteractive -STA -ExecutionPolicy Bypass -File "'+$PSCommandPath+'" -PackageDirectory "'+$package+'" -ArtifactDirectory "'+$artifact+'" -AdmissionFile "'+$barrier+'"'
    if($DevelopmentBuild){$arguments+=' -DevelopmentBuild -ExpectedMainSha256 '+$ExpectedMainSha256+' -ExpectedManagedAssemblySha256 '+$ExpectedManagedAssemblySha256}
    else{$arguments+=' -ExpectedManifestSha256 '+$ExpectedManifestSha256}
    if($ExtendedPreferences){$arguments+=' -ExtendedPreferences'}
    if($ThumbnailPreferences){$arguments+=' -ThumbnailPreferences'}
    if($IndependentWindowOnly){$arguments+=' -IndependentWindowOnly'}
    if($LinkPreferencesOnly){$arguments+=' -LinkPreferencesOnly'}
    if($LoadPreferencesOnly){$arguments+=' -LoadPreferencesOnly'}
    if($KeyboardReopen){$arguments+=' -KeyboardReopen'}
    if($DiagnosticUiCommands){$arguments+=' -DiagnosticUiCommands'}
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
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);
}
'@
$checks=[Collections.Generic.List[string]]::new();$metrics=[Collections.Generic.List[object]]::new()
$process=$null;$step='launch';$normal=$false
$dpi=$null;$privateRuntime=$false
$receipt=if($DevelopmentBuild){[pscustomobject]@{PrivateSharedRuntime=$false;MainSelfContained=$false;MainSingleFile=$false}}else{Get-Content -LiteralPath (Join-Path $package 'publish-receipt.json') -Raw -Encoding UTF8 | ConvertFrom-Json}
$mode=if($DevelopmentBuild){'Developer Release build explicit demo; installed .NET required; no publication or native SQL writes'}else{'Published explicit demo; no native SQL writes'}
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
    if([B19WindowNative]::GetForegroundWindow() -ne $process.MainWindowHandle){
        # A retained own-PID UIA Invoke sends no keyboard/mouse input to the foreground.
        # This scoped case can continue only with the exact owned preference command.
        if(($LinkPreferencesOnly -and $Id -in @('Menu.LinkSettings','Menu.Language')) -or
            ($LoadPreferencesOnly -and $Id -in @('Menu.DocumentLoadSettings','Menu.Language'))){
            $expansion.Expand();Start-Sleep -Milliseconds 250
            $target=Find $main $Id
            Write-DocViewScenarioJson (Join-Path $artifact 'menu-lookup.json') ([pscustomobject]@{RequestedId=$Id;Found=$null -ne $target;ForegroundOwned=$false;Expanded=$expansion.Current.ExpandCollapseState.ToString()})
            if($null -ne $target -and $target.Current.ProcessId -eq $process.Id -and $target.Current.AutomationId -eq $Id){
                $checks.Add('menu_exact_owned_uia_without_foreground_'+$Id);Invoke $target;return
            }
        }
        throw 'GUI_FOREGROUND_UNAVAILABLE'
    }
    $expansion.Expand()
    Start-Sleep -Milliseconds 250
    $menuDiagnostics=@($group.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.Condition]::TrueCondition) | ForEach-Object {
        [pscustomobject]@{Id=$_.Current.AutomationId;Enabled=$_.Current.IsEnabled;Offscreen=$_.Current.IsOffscreen;Class=$_.Current.ClassName}
    })
    Write-DocViewScenarioJson (Join-Path $artifact 'owned-menu-diagnostics.json') ([pscustomobject]@{Expanded=$expansion.Current.ExpandCollapseState.ToString();Children=$menuDiagnostics})
    $target=Find $main $Id
    Write-DocViewScenarioJson (Join-Path $artifact 'menu-lookup.json') ([pscustomobject]@{RequestedId=$Id;Found=$null -ne $target})
    Invoke $target
}
function Value($Element){$Element.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value}
function Thumbnail-LaneShown($Root){$lane=Find $Root 'Preview.Thumbnails';return $null -ne $lane -and -not $lane.Current.IsOffscreen}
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
function Close-OwnedDocumentWindow($Dialog){
    $handle=[IntPtr]$Dialog.Current.NativeWindowHandle
    $owner=[uint32]0;$null=[B19WindowNative]::GetWindowThreadProcessId($handle,[ref]$owner)
    Assert 'closing_document_native_window_owned' ($owner -eq $process.Id -and $handle -ne [IntPtr]::Zero -and $Dialog.Current.AutomationId -eq 'Document.Window')
    # Normal WM_CLOSE enters the real cancellable WPF Closing/drain path without
    # sending foreground keyboard input or terminating the process.
    Assert 'owned_document_close_posted' ([B19WindowNative]::PostMessage($handle,0x0010,[IntPtr]::Zero,[IntPtr]::Zero))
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
    # UIA selection does not necessarily close the popup. Finish the owned gesture
    # before issuing WindowPattern.Close or the window's system command can be intercepted.
    $combo.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse()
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
    if($DevelopmentBuild){
        Assert 'actual_pinned_developer_main_image' ((Get-FileHash -LiteralPath (Join-Path $package $mainFileName)).Hash -eq $ExpectedMainSha256)
        Assert 'actual_pinned_developer_managed_image' ((Get-FileHash -LiteralPath (Join-Path $package 'DocView.Presentation.Wpf.dll')).Hash -eq $ExpectedManagedAssemblySha256)
    }
    $profile=Join-Path $artifact 'display.json';$log=Join-Path $artifact 'logs'
    $start=[Diagnostics.ProcessStartInfo]::new((Join-Path $package $mainFileName),('--demo --synthetic-invocation '+[guid]::NewGuid().ToString('N')+' --full-page-cache false --demo-display-profile "'+$profile+'" --log-directory "'+$log+'"'))
    if($DiagnosticUiCommands){$start.Arguments+=' --log-level Debug'}
    $start.UseShellExecute=$false;$start.WorkingDirectory=$artifact
    if(-not $DevelopmentBuild){
        $start.EnvironmentVariables['DOTNET_ROOT']=Join-Path $artifact 'missing-global-runtime'
        $start.EnvironmentVariables['DOTNET_ROOT_X64']=Join-Path $artifact 'missing-global-runtime'
    }
    $start.EnvironmentVariables['PATH']=Join-Path $env:SystemRoot 'System32'
    $bundleRoot=Join-Path $artifact 'owned bundle'
    $start.EnvironmentVariables['DOTNET_BUNDLE_EXTRACT_BASE_DIR']=$bundleRoot
    $process=[Diagnostics.Process]::Start($start);$null=$process.Handle
    Write-DocViewScenarioJson (Join-Path $artifact 'owned-process.json') ([pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks;SessionId=$process.SessionId})
    Wait 'main_created' {$process.Refresh();-not $process.HasExited -and $null -ne $process.MainWindowHandle -and $process.MainWindowHandle -ne [IntPtr]::Zero}
    $script:main=[Windows.Automation.AutomationElement]::FromHandle($process.MainWindowHandle)
    Wait 'bounded_page_ready' {$null -ne (Find $main 'Archive.Refresh') -and (Find $main 'Archive.Refresh').Current.IsEnabled}
    Wait 'first_work_rows_ready' {$null -ne (Find $main 'Document.1') -or $null -ne (Find $main 'Document.125')}
    $dpi=[B19WindowNative]::GetDpiForWindow($process.MainWindowHandle)
    $process.Refresh()
    $core=@($process.Modules | Where-Object ModuleName -eq 'coreclr.dll')
    $runtimeDirectory=if($DevelopmentBuild){[IO.Path]::GetFullPath((Join-Path $env:ProgramFiles 'dotnet/shared/Microsoft.NETCore.App'))}elseif($receipt.PrivateSharedRuntime){Join-Path $package 'Runtime'}else{$bundleRoot}
    Write-DocViewScenarioJson (Join-Path $artifact 'owned-runtime-origin.json') ([pscustomobject]@{
        DevelopmentBuild=[bool]$DevelopmentBuild;PrivateSharedRuntime=$receipt.PrivateSharedRuntime;ExpectedDirectory=$runtimeDirectory;LoadedCoreClr=@($core | ForEach-Object FileName);OwnedBundleRoot=$bundleRoot
    })
    $privateRuntime=-not $DevelopmentBuild -and $core.Count -eq 1 -and $core[0].FileName.StartsWith($runtimeDirectory+'\',[StringComparison]::OrdinalIgnoreCase)
    if(-not $receipt.PrivateSharedRuntime -and $receipt.MainSelfContained -and $receipt.MainSingleFile -and $core.Count -eq 0){
        . (Join-Path $PSScriptRoot 'SingleFileRuntime.ps1')
        $mainImage=Join-Path $package $mainFileName
        $privateRuntime=$process.MainModule.FileName -eq $mainImage -and
            (Get-FileHash -LiteralPath $mainImage).Hash -eq $receipt.MainSha256 -and
            [DocViewB20.SingleFileImage]::HasCoreClr($mainImage)
        Assert 'actual_pinned_static_coreclr_image' $privateRuntime
    }
    if($DevelopmentBuild){
        $installedRuntime=[IO.Path]::GetFullPath((Join-Path $env:ProgramFiles 'dotnet/shared/Microsoft.NETCore.App'))
        Assert 'actual_installed_runtime_developer_build' ($core.Count -eq 1 -and $core[0].FileName.StartsWith($installedRuntime+'\',[StringComparison]::OrdinalIgnoreCase))
    }else{Assert 'actual_private_runtime_origin' $privateRuntime}
    Metric 'main-ready'
    if(-not $IndependentWindowOnly -and -not $LinkPreferencesOnly -and -not $LoadPreferencesOnly){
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
    }
    if($LoadPreferencesOnly){
        Menu 'Menu.DocumentLoadSettings';Wait 'load_settings_open' {$null -ne (OwnWindow 'Settings.Load.Window')}
        $dialog=OwnWindow 'Settings.Load.Window'
        $first=Find $dialog 'Settings.Load.MessagesFirst'
        Assert 'load_default_image_first' ($first.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -eq [Windows.Automation.ToggleState]::Off)
        Select-Caption (Find $dialog 'Settings.Load.MainPlacement') 'Под документом'
        $first.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle()
        Invoke (Find $dialog 'Settings.Load.Cancel');Wait 'load_cancel_closed' {$null -eq (OwnWindow 'Settings.Load.Window')}
        Menu 'Menu.DocumentLoadSettings';Wait 'load_cancel_reopen' {$null -ne (OwnWindow 'Settings.Load.Window')}
        $dialog=OwnWindow 'Settings.Load.Window'
        $selected=(Find $dialog 'Settings.Load.MainPlacement').GetCurrentPattern([Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()
        Assert 'load_cancel_preserves_main_default' ($selected.Count -eq 1 -and $selected[0].Current.Name -eq 'Под каталогом')
        Assert 'load_cancel_preserves_order' ((Find $dialog 'Settings.Load.MessagesFirst').GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -eq [Windows.Automation.ToggleState]::Off)
        Select-Caption (Find $dialog 'Settings.Load.MainPlacement') 'Под документом'
        Select-Caption (Find $dialog 'Settings.Load.ChildPlacement') 'Под документом'
        (Find $dialog 'Settings.Load.MessagesFirst').GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle()
        Invoke (Find $dialog 'Settings.Load.Apply');Wait 'load_apply_closed' {$null -eq (OwnWindow 'Settings.Load.Window')}
        Menu 'Menu.DocumentLoadSettings';Wait 'load_confirmed_reopen' {$null -ne (OwnWindow 'Settings.Load.Window')}
        $dialog=OwnWindow 'Settings.Load.Window'
        $selected=(Find $dialog 'Settings.Load.MainPlacement').GetCurrentPattern([Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()
        Assert 'load_apply_main_roundtrip' ($selected.Count -eq 1 -and $selected[0].Current.Name -eq 'Под документом')
        Assert 'load_apply_order_roundtrip' ((Find $dialog 'Settings.Load.MessagesFirst').GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -eq [Windows.Automation.ToggleState]::On)
        Invoke (Find $dialog 'Settings.Load.Defaults')
        Assert 'load_defaults_detached' ((Find $dialog 'Settings.Load.MessagesFirst').GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -eq [Windows.Automation.ToggleState]::Off)
        Invoke (Find $dialog 'Settings.Load.Cancel');Wait 'load_defaults_cancel' {$null -eq (OwnWindow 'Settings.Load.Window')}
        Language 'English' 'Settings'
        Menu 'Menu.DocumentLoadSettings';Wait 'load_english_dialog' {$null -ne (OwnWindow 'Settings.Load.Window')}
        $dialog=OwnWindow 'Settings.Load.Window';Assert 'load_english_title' ($dialog.Current.Name -eq 'Document loading')
        Assert 'load_english_label' ((Find $dialog 'Settings.Load.MessagesFirst').Current.Name -eq 'Load messages first')
        Assert 'load_defaults_cancel_retains_order' ((Find $dialog 'Settings.Load.MessagesFirst').GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -eq [Windows.Automation.ToggleState]::On)
        Invoke (Find $dialog 'Settings.Load.Cancel');Wait 'load_english_cancel' {$null -eq (OwnWindow 'Settings.Load.Window')}
        Language 'Eesti' 'Seaded'
        Menu 'Menu.DocumentLoadSettings';Wait 'load_estonian_dialog' {$null -ne (OwnWindow 'Settings.Load.Window')}
        $dialog=OwnWindow 'Settings.Load.Window';Assert 'load_estonian_title' ($dialog.Current.Name -eq 'Dokumentide laadimine')
        Invoke (Find $dialog 'Settings.Load.Cancel');Wait 'load_estonian_cancel' {$null -eq (OwnWindow 'Settings.Load.Window')}
        Language 'Русский' 'Настройки'
    }
    if($LinkPreferencesOnly){
        Menu 'Menu.LinkSettings';Wait 'link_settings_open' {$null -ne (OwnWindow 'Settings.Links.Window')}
        $dialog=OwnWindow 'Settings.Links.Window'
        Assert 'link_default_threshold_15' ((Value (Find $dialog 'Settings.Links.Threshold')) -eq '15')
        Assert 'link_source_mode_readonly' (-not (Find $dialog 'Settings.Links.Mode').Current.IsEnabled)
        Select-Caption (Find $dialog 'Settings.Links.Sort') 'По порядку связи'
        SetValue (Find $dialog 'Settings.Links.Threshold') '-1'
        Assert 'link_invalid_count_disables_apply' (-not (Find $dialog 'Settings.Links.Apply').Current.IsEnabled)
        SetValue (Find $dialog 'Settings.Links.Threshold') '7'
        Invoke (Find $dialog 'Settings.Links.Cancel');Wait 'link_cancel_closed' {$null -eq (OwnWindow 'Settings.Links.Window')}
        Menu 'Menu.LinkSettings';Wait 'link_cancel_reopen' {$null -ne (OwnWindow 'Settings.Links.Window')}
        $dialog=OwnWindow 'Settings.Links.Window'
        Assert 'link_cancel_preserves_15' ((Value (Find $dialog 'Settings.Links.Threshold')) -eq '15')
        $selected=(Find $dialog 'Settings.Links.Sort').GetCurrentPattern([Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()
        Assert 'link_cancel_preserves_sort_2' ($selected.Count -eq 1 -and $selected[0].Current.Name -eq 'По дате (по убыванию)')
        Select-Caption (Find $dialog 'Settings.Links.Sort') 'По порядку связи'
        SetValue (Find $dialog 'Settings.Links.Threshold') '7';Invoke (Find $dialog 'Settings.Links.Apply')
        Wait 'link_apply_closed' {$null -eq (OwnWindow 'Settings.Links.Window')}
        Menu 'Menu.LinkSettings';Wait 'link_confirmed_reopen' {$null -ne (OwnWindow 'Settings.Links.Window')}
        $dialog=OwnWindow 'Settings.Links.Window'
        Assert 'link_confirmed_threshold_7' ((Value (Find $dialog 'Settings.Links.Threshold')) -eq '7')
        $selected=(Find $dialog 'Settings.Links.Sort').GetCurrentPattern([Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()
        Assert 'link_confirmed_sort_0' ($selected.Count -eq 1 -and $selected[0].Current.Name -eq 'По порядку связи')
        Invoke (Find $dialog 'Settings.Links.Defaults')
        Assert 'link_defaults_are_detached_15' ((Value (Find $dialog 'Settings.Links.Threshold')) -eq '15')
        Invoke (Find $dialog 'Settings.Links.Cancel');Wait 'link_defaults_cancel' {$null -eq (OwnWindow 'Settings.Links.Window')}
        Menu 'Menu.LinkSettings';Wait 'link_keyboard_case' {$null -ne (OwnWindow 'Settings.Links.Window')}
        $dialog=OwnWindow 'Settings.Links.Window'
        Assert 'link_defaults_cancel_retains_7' ((Value (Find $dialog 'Settings.Links.Threshold')) -eq '7')
        SetValue (Find $dialog 'Settings.Links.Threshold') '9';Escape-OwnedDialog $dialog
        Wait 'link_escape_closed' {$null -eq (OwnWindow 'Settings.Links.Window')}
        Language 'English' 'Settings'
        Menu 'Menu.LinkSettings';Wait 'link_english_dialog' {$null -ne (OwnWindow 'Settings.Links.Window')}
        $dialog=OwnWindow 'Settings.Links.Window'
        Assert 'link_english_title' ($dialog.Current.Name -eq 'Link display settings')
        Assert 'link_english_input_name' ((Find $dialog 'Settings.Links.Threshold').Current.Name -eq 'Group by type at document count:')
        Assert 'link_escape_retains_7' ((Value (Find $dialog 'Settings.Links.Threshold')) -eq '7')
        Invoke (Find $dialog 'Settings.Links.Cancel');Wait 'link_english_cancel' {$null -eq (OwnWindow 'Settings.Links.Window')}
        Language 'Eesti' 'Seaded'
        Menu 'Menu.LinkSettings';Wait 'link_estonian_dialog' {$null -ne (OwnWindow 'Settings.Links.Window')}
        $dialog=OwnWindow 'Settings.Links.Window';Assert 'link_estonian_title' ($dialog.Current.Name -eq 'Seoste kuvamise seaded')
        Invoke (Find $dialog 'Settings.Links.Cancel');Wait 'link_estonian_cancel' {$null -eq (OwnWindow 'Settings.Links.Window')}
        Language 'Русский' 'Настройки'
    }
    if($ExtendedPreferences){
        if(-not $IndependentWindowOnly -and -not $LoadPreferencesOnly){Assert 'sorted_header_locale_switch_preserves_priority' ((Find $main 'Archive.Column.Title').Current.Name -eq 'Название [1]')}
        $row=Find $main 'Document.1';if($null -eq $row){$row=Find $main 'Document.125'}
        if($null -eq $row){
            $row=@($main.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::DataItem)) |
                Where-Object {$_.Current.ProcessId -eq $process.Id -and $_.Current.AutomationId -match '^Document\.[0-9]+$'} | Select-Object -First 1)[0]
        }
        Assert 'visible_owned_document_row_available' ($null -ne $row)
        $selectedRowId=$row.Current.AutomationId
        $row.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
        Wait 'document_window_command_ready' {(Find $main 'Toolbar.NewWindow').Current.IsEnabled}
        if($LoadPreferencesOnly){
            Wait 'main_render_ready_for_last_viewport' {(Find $main 'Preview.Next').Current.IsEnabled}
            Invoke (Find $main 'Preview.Next')
            Wait 'main_second_page' {(Value (Find $main 'Preview.PageNumber')) -eq '2'}
            Wait 'main_last_viewport_persisted' {
                if(-not [IO.File]::Exists($profile)){return $false}
                try{$saved=Get-Content -LiteralPath $profile -Raw -Encoding UTF8 | ConvertFrom-Json;return $saved.LastViewport.Page -eq 1}catch{return $false}
            }
            $checks.Add('main_last_viewport_persisted')
            # Owned WPF child windows can appear under their owner's UIA tree with identical preview IDs.
            # Retain the main element before opening the child; do not resolve the duplicate ID again.
            $loadMainPage=Find $main 'Preview.PageNumber'
        }
        if($ThumbnailPreferences){
            Wait 'main_image_toolbar_ready' {(Find $main 'Preview.ShowThumbnails').Current.IsEnabled}
            $mainThumbnails=Find $main 'Preview.Thumbnails'
            Assert 'main_initial_thumbnails_visible' ($null -ne $mainThumbnails -and -not $mainThumbnails.Current.IsOffscreen)
        }
        Invoke (Find $main 'Toolbar.NewWindow');Wait 'standalone_document' {$null -ne (OwnWindow 'Document.Window')}
        $child=OwnWindow 'Document.Window';$placement=Find $child 'Document.MessagePlacement'
        if($LoadPreferencesOnly){
            Wait 'new_child_own_first_page' {(Value (Find $child 'Preview.PageNumber')) -eq '1'}
            Assert 'child_does_not_adopt_main_saved_page' ((Value $loadMainPage) -eq '2')
            $selected=$placement.GetCurrentPattern([Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()
            Assert 'load_child_default_applied' ($selected.Count -eq 1 -and $selected[0].Current.Name -eq 'Сообщения снизу')
        }
        if($ThumbnailPreferences){
            Wait 'child_image_toolbar_ready' {(Find $child 'Preview.ShowThumbnails').Current.IsEnabled}
            Assert 'child_initial_thumbnails_visible' (Thumbnail-LaneShown $child)
            $pageBefore=Value (Find $child 'Preview.PageNumber')
            Invoke (Find $child 'Preview.ShowThumbnails');Wait 'child_thumbnails_hidden' {-not (Thumbnail-LaneShown $child)}
            Assert 'thumbnail_toggle_keeps_main_window_independent' (-not $mainThumbnails.Current.IsOffscreen)
            Assert 'thumbnail_toggle_keeps_current_page' ((Value (Find $child 'Preview.PageNumber')) -eq $pageBefore)
        }
        Select-Caption $placement 'Сообщения снизу';Wait 'standalone_messages_below' {$null -ne (Find $child 'Document.MessageSplitter')}
        Close-OwnedDocumentWindow $child;Wait 'standalone_closed' {$null -eq (OwnWindow 'Document.Window')}
        try{$main.SetFocus()}catch [InvalidOperationException]{}
        $null=[B19WindowNative]::SetForegroundWindow($process.MainWindowHandle)
        Wait 'owned_root_row_after_close' {$null -ne (Find $main $selectedRowId)}
        (Find $main $selectedRowId).GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
        Wait 'document_window_command_ready_after_close' {(Find $main 'Toolbar.NewWindow').Current.IsEnabled}
        Write-DocViewScenarioJson (Join-Path $artifact 'owned-reopen-diagnostics.json') ([pscustomobject]@{
            ForegroundOwned=[B19WindowNative]::GetForegroundWindow() -eq $process.MainWindowHandle;
            MainEnabled=$main.Current.IsEnabled;NewWindowCommandEnabled=(Find $main 'Toolbar.NewWindow').Current.IsEnabled
        })
        if($KeyboardReopen){
            Assert 'reopen_keyboard_foreground_owned' ([B19WindowNative]::GetForegroundWindow() -eq $process.MainWindowHandle)
            [System.Windows.Forms.SendKeys]::SendWait('^w')
        }else{Invoke (Find $main 'Toolbar.NewWindow')}
        Wait 'standalone_reopened' {$null -ne (OwnWindow 'Document.Window')}
        $child=OwnWindow 'Document.Window';$placement=Find $child 'Document.MessagePlacement'
        Step 'standalone_layout_roundtrip'
        $selected=$placement.GetCurrentPattern([Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()
        Assert 'standalone_layout_roundtrip' ($selected.Count -eq 1 -and $selected[0].Current.Name -eq 'Сообщения снизу')
        if($ThumbnailPreferences){
            Wait 'reopened_child_image_ready' {(Find $child 'Preview.ShowThumbnails').Current.IsEnabled}
            Assert 'reopened_child_restores_hidden_thumbnails' (-not (Thumbnail-LaneShown $child))
            Invoke (Find $child 'Preview.ShowThumbnails');Wait 'reopened_child_thumbnails_shown' {Thumbnail-LaneShown $child}
        }
        Close-OwnedDocumentWindow $child;Wait 'standalone_final_closed' {$null -eq (OwnWindow 'Document.Window')}
    }
    Metric 'preferences-complete'
    Step 'owned_main_close';$main.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).Close()
    Assert 'actual_normal_main_exit' ($process.WaitForExit(30000) -and $process.ExitCode -eq 0);$normal=$true
    Write-DocViewScenarioJson (Join-Path $artifact 'result.json') ([pscustomobject]@{Success=$true;Mode=$mode;DevelopmentBuild=[bool]$DevelopmentBuild;Checks=$checks.ToArray();Metrics=$metrics.ToArray();NativeDpi=$dpi;PairedLegacy=$false;OrdinaryOperatorVerified=$false;SdkRequired=$false;GlobalRuntimeRequired=[bool]$DevelopmentBuild;NormalMainExit=$normal})
}catch{
    $failureCode=if($_.Exception.Message -eq 'GUI_FOREGROUND_UNAVAILABLE'){'GUI_FOREGROUND_UNAVAILABLE'}else{'UI_STEP_FAILED'}
    Write-DocViewScenarioJson (Join-Path $artifact 'result.json') ([pscustomobject]@{Success=$false;Mode=$mode;DevelopmentBuild=[bool]$DevelopmentBuild;GlobalRuntimeRequired=[bool]$DevelopmentBuild;FirstFailureStep=$step;FailureCode=$failureCode;FailureType=$_.Exception.GetType().Name;NormalMainExit=$normal;ActualPrivateRuntime=$privateRuntime;NativeDpi=$dpi;Checks=$checks.ToArray();Metrics=$metrics.ToArray()})
    throw
}finally{
    if($process){if(-not $process.HasExited){$null=$process.CloseMainWindow();$null=$process.WaitForExit(3000)};$process.Dispose()}
}
