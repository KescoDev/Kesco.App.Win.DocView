<#
.SYNOPSIS
Supervised B10 variants, independent document windows, explicit copy event and real Chromium owner shutdown.
.DESCRIPTION
Metadata/pixels are the demo adapter. Chromium uses an explicitly configured synthetic loopback page.
This never asserts production form, replication or codec fidelity. Large native TIFF measurements are separate.
#>
[CmdletBinding()]
param([string]$ArtifactDirectory=(Join-Path $env:TEMP ('docview-content-ui-'+[guid]::NewGuid().ToString('N'))),[switch]$ScenarioWorker,[string]$Executable)
$ErrorActionPreference='Stop'
if(-not $ScenarioWorker){& "$PSScriptRoot\Invoke-DocViewUiScenario.ps1" -ScriptPath $PSCommandPath -ArtifactDirectory $ArtifactDirectory -TimeoutSeconds 300 -StepTimeoutSeconds 70 -Executable $Executable;return}
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
. "$PSScriptRoot\Write-DocViewUiScenarioState.ps1"
. "$PSScriptRoot\Test-DocViewPublishedRuntime.ps1"
$null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
$exe=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'))
if($env:DOCVIEW_TEST_EXECUTABLE){$exe=$env:DOCVIEW_TEST_EXECUTABLE}
$script:process=$null;$script:root=$null;$script:handle=0;$script:version=0;$fixture=$null;$fixtureOutput=$null;$fixtureError=$null
$checks=[Collections.Generic.List[string]]::new();$children=[Collections.Generic.List[Diagnostics.Process]]::new()
function Step([string]$Action){$script:version++;Write-Host "GUI B10: $Action";Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'state.json') ([pscustomobject]@{Version=$script:version;LastAction=$Action;ExpectedState=$Action;WindowHandle=$script:handle})}
function Find($Scope,[string]$Id){
    if($null -eq $Scope){return $null}
    $matches=$Scope.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))
    foreach($match in $matches){$current=$match;for($depth=0;$current -and $depth -lt 64;$depth++){
        if($current.Equals($Scope)){return $match}
        if($current.Current.ControlType -eq [Windows.Automation.ControlType]::Window){break}
        $current=[Windows.Automation.TreeWalker]::ControlViewWalker.GetParent($current)
    }}
    return $null
}
function Wait([scriptblock]$Condition,[string]$Expected,[int]$DeadlineSeconds=30){Step $Expected;$watch=[Diagnostics.Stopwatch]::StartNew();do{if(& $Condition){return};if($process -and $process.HasExited){throw 'Application exited unexpectedly'};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt $DeadlineSeconds);throw $Expected}
function Act([string]$Action,[string]$Id,[long]$Window=$script:handle){Step "$Action $Id";$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action $Action -ProcessId $process.Id -WindowHandle $Window -AutomationId $Id -TimeoutSeconds 8}
function Text([string]$Id,[string]$Value,[long]$Window=$script:handle){Step "set-text $Id";$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action set-text -ProcessId $process.Id -WindowHandle $Window -AutomationId $Id -Text $Value -TimeoutSeconds 8}
function Snapshot([string]$Name,[long]$Window=$script:handle){Step "checkpoint $Name";$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $Window -OutputPath (Join-Path $ArtifactDirectory ($Name+'.png')) -TimeoutSeconds 5}
function OwnedWindows{
    $condition=[Windows.Automation.AndCondition]::new([Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$process.Id),[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,'Document.Window'))
    @($root.FindAll([Windows.Automation.TreeScope]::Descendants,$condition))
}
function CaptureChildren{
    Step 'capture only application-owned native process identities'
    $rows=@(Get-CimInstance Win32_Process);$parents=[Collections.Generic.HashSet[int]]::new();$null=$parents.Add($process.Id)
    do{$added=$false;foreach($row in $rows){if($parents.Contains([int]$row.ParentProcessId) -and -not $parents.Contains([int]$row.ProcessId)){$null=$parents.Add([int]$row.ProcessId);$added=$true;try{$child=[Diagnostics.Process]::GetProcessById([int]$row.ProcessId);$null=$child.Handle;$children.Add($child)}catch{}}}}while($added)
}
function StartApp([string]$Page,[string]$LogName,[bool]$PendingRender=$false){
    $arguments='--demo --demo-notifications';if($PendingRender){$arguments+=' --demo-pending-render'}
    $info=[Diagnostics.ProcessStartInfo]::new($exe,$arguments);$info.UseShellExecute=$false
    $info.EnvironmentVariables['DOCVIEW_LOG_DIRECTORY']=Join-Path $ArtifactDirectory $LogName
    $info.EnvironmentVariables['DOCVIEW_ENVIRONMENT']='Development'
    $info.EnvironmentVariables['DOCVIEW_WEB_ALLOWED_ORIGINS']=$script:origin
    $info.EnvironmentVariables['DOCVIEW_WEB_FORM_FALLBACK']=$script:origin+$Page
    $script:process=[Diagnostics.Process]::Start($info);$null=$process.Handle
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'owned-process.json') ([pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks})
    Wait {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'owned maximized application window created' 60
    $script:handle=[long]$process.MainWindowHandle;$script:root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$handle)
    if($env:DOCVIEW_TEST_EXECUTABLE -like '*\publish\DocView-win-x64-*'){Assert-DocViewPublishedRuntime $process $exe}
    Wait {$null -ne (Find $root 'Document.1') -and (Find $root 'Archive.Refresh').Current.IsEnabled} 'initial work list ready'
    Act 'select' 'Document.1';if(-not $PendingRender){Wait {(Find $root 'Preview.Next').Current.IsEnabled} 'main image ready'}
}
function CloseApp{
    Act 'close' '';Step 'actual application and native children exit'
    if(-not $process.WaitForExit(20000)){throw 'Application did not exit'}
    if($process.ExitCode -ne 0){throw ('Unexpected application exit '+$process.ExitCode)}
    foreach($child in $children){if(-not $child.WaitForExit(5000)){throw ('Native child survived owner '+$child.Id)}}
    $process.Dispose();$script:process=$null;$script:handle=0
}
try{
    Step 'start explicitly owned loopback runtime fixture'
    $socket=[Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback,0);$socket.Start();$port=$socket.LocalEndpoint.Port;$socket.Stop();$script:origin='http://127.0.0.1:'+$port
    $arguments='-NoProfile -ExecutionPolicy Bypass -File "'+$PSScriptRoot+'\Start-DocViewWebFixture.ps1" -Port '+$port+' -ArtifactDirectory "'+$ArtifactDirectory+'"'
    $fixtureInfo=[Diagnostics.ProcessStartInfo]::new((Join-Path $PSHOME 'powershell.exe'),$arguments);$fixtureInfo.UseShellExecute=$false;$fixtureInfo.CreateNoWindow=$true;$fixtureInfo.RedirectStandardOutput=$true;$fixtureInfo.RedirectStandardError=$true
    $fixture=[Diagnostics.Process]::Start($fixtureInfo)
    $fixtureOutput=$fixture.StandardOutput.ReadToEndAsync();$fixtureError=$fixture.StandardError.ReadToEndAsync()
    Wait {if($fixture.HasExited){throw ('Fixture exited: '+$fixtureError.GetAwaiter().GetResult())};Test-Path -LiteralPath (Join-Path $ArtifactDirectory 'web-ready')} 'loopback fixture started'
    StartApp '/form' 'logs'
    Text 'Preview.PageNumber' '2';Act 'invoke' 'Preview.Go';Wait {(Find $root 'Preview.Status').Current.Name -match 'Страница 2 из 3'} 'main image viewport page two'
    # Document.1 identifies a work-row, whose actual demo document ID is 1001; image identity is never inferred from row ID.
    Act 'select' 'Preview.Variant.Image.10011';Wait {(Find $root 'Preview.Status').Current.Name -match 'Страница 1 из 3'} 'non-main version has independent viewport'
    Act 'select' 'Preview.Variant.Image.10012';Wait {(Find $root 'Preview.Next').Current.IsEnabled} 'printed variant selected'
    $printed=Find $root 'Preview.Variant.Image.10012';if($printed.Current.Name -notmatch 'Тестовая печатная форма'){throw 'Printed form caption missing'}
    Act 'select' 'Preview.Variant.Image.10010';Wait {(Find $root 'Preview.Status').Current.Name -match 'Страница 2 из 3'} 'main image viewport restored'
    Wait {$null -ne (Find $root 'Preview.Thumbnail.1')} 'visible thumbnail containers realized';Snapshot 'variants-and-thumbnails';$checks.Add('main-non-main-printed-independent-viewport-and-visible-thumbnails')
    Act 'invoke' 'Preview.RequestCopy';Wait {(Find $root 'Preview.Status').Current.Name -match 'Ожидание архивной копии'} 'explicit copy pending'
    # Automation opens the real help menu before invoking its event simulator item.
    Step 'expand help menu through UI Automation';(Find $root 'Menu.Help').GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    $itemCondition=[Windows.Automation.AndCondition]::new([Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$process.Id),[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,'Notifications.Simulate'))
    Wait {$null -ne [Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Descendants,$itemCondition)} 'owned event simulator menu item visible'
    Step 'invoke explicit owned notification event';[Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Descendants,$itemCondition).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    Wait {(Find $root 'Preview.Status').Current.Name -match 'Копия зарегистрирована'} 'copy completed by explicit parsed notification';$checks.Add('copy-completes-only-after-explicit-event')
    Wait {(Find $root 'Preview.ThumbnailImage.1').Current.Name -eq 'Миниатюра страницы 1 загружена'} 'visible thumbnail pixels published'
    Step 'open captured document one through Ctrl+W';$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action key -ProcessId $process.Id -WindowHandle $handle -AutomationId 'Archive.Documents' -Key 'CTRL+W' -TimeoutSeconds 8
    Wait {@(OwnedWindows).Count -eq 1} 'first owned document window ready';$firstWindow=@(OwnedWindows)[0];$firstHandle=[long]$firstWindow.Current.NativeWindowHandle
    Wait {(Find $firstWindow 'Preview.Next').Current.IsEnabled} 'first child preview ready'
    Wait {(Find $firstWindow 'Preview.Last').Current.IsEnabled} 'first child last-page command ready'
    Act 'invoke' 'Preview.Last' $firstHandle;Wait {(Find $firstWindow 'Preview.Status').Current.Name -match 'Страница 3 из 3'} 'first child page three'
    Act 'select' 'Document.2';Wait {(Find $root 'Preview.Next').Current.IsEnabled} 'document two selected in owner'
    Step 'open captured document two through Ctrl+W';$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action key -ProcessId $process.Id -WindowHandle $handle -AutomationId 'Archive.Documents' -Key 'CTRL+W' -TimeoutSeconds 8
    Wait {@(OwnedWindows).Count -eq 2} 'second owned document window ready';$secondWindow=@(OwnedWindows|Where-Object{$_.Current.NativeWindowHandle -ne $firstHandle})[0];$secondHandle=[long]$secondWindow.Current.NativeWindowHandle
    Wait {(Find $secondWindow 'Preview.Next').Current.IsEnabled} 'second child preview ready'
    if((Find $firstWindow 'Preview.Status').Current.Name -notmatch 'Страница 3 из 3'){throw 'Second child changed first viewport'}
    if((Find $secondWindow 'Preview.Previous').Current.IsEnabled){throw 'Second child inherited first page position'}
    Snapshot 'first-document-window' $firstHandle;Snapshot 'second-document-window' $secondHandle;$checks.Add('two-owned-document-windows-independent-pages')
    Act 'select' 'Preview.Variant.ElectronicData.1002' $secondHandle
    Wait {(Test-Path (Join-Path $ArtifactDirectory 'web-paths.txt')) -and (Get-Content (Join-Path $ArtifactDirectory 'web-paths.txt')) -contains '/form'} 'actual Chromium requested loopback synthetic page' 60
    Wait {(Find $secondWindow 'Preview.Status').Current.Name -notmatch 'Загрузка|ошибк|не настроен'} 'electronic-form adapter has no error'
    CaptureChildren
    if(@($children|Where-Object{$_.ProcessName -eq 'DocView.Browser.Host' -and -not $_.HasExited}).Count -lt 1){throw 'No owned Chromium host'}
    if($env:DOCVIEW_TEST_EXECUTABLE -like '*\publish\DocView-win-x64-*'){foreach($hostProcess in @($children|Where-Object{$_.ProcessName -eq 'DocView.Browser.Host' -and -not $_.HasExited})){Assert-DocViewPublishedRuntime $hostProcess $exe};$checks.Add('main-and-browser-self-contained-runtime-origin')}
    Snapshot 'chromium-document-window' $secondHandle;$checks.Add('real-chromium-runtime-on-explicit-synthetic-page')
    CloseApp;$checks.Add('owner-closes-document-windows-and-chromium-descendants')
    StartApp '/pending' 'pending-logs';Act 'select' 'Preview.Variant.ElectronicData.1001'
    Wait {Test-Path -LiteralPath (Join-Path $ArtifactDirectory 'web-pending')} 'browser network response deliberately pending'
    CaptureChildren;Snapshot 'pending-browser';CloseApp;$checks.Add('shutdown-during-native-browser-network-request')
    StartApp '/form' 'pending-render-logs' $true
    Wait {@(Get-ChildItem -LiteralPath (Join-Path $ArtifactDirectory 'pending-render-logs') -Filter '*.jsonl' -Recurse|ForEach-Object{Get-Content $_.FullName -Encoding UTF8}|Where-Object{$_ -like '*Demo rendering held until owner cancellation*'}).Count -gt 0} 'demo renderer entered cancellable pending request'
    Snapshot 'pending-render';CloseApp;$checks.Add('shutdown-during-owned-simulated-render-request')
    $records=@(Get-ChildItem -LiteralPath $ArtifactDirectory -Directory|Where-Object{$_.Name -in @('logs','pending-logs','pending-render-logs')}|ForEach-Object{Get-ChildItem -LiteralPath $_.FullName -Filter '*.jsonl' -Recurse}|ForEach-Object{Get-Content -LiteralPath $_.FullName -Encoding UTF8|ForEach-Object{$_|ConvertFrom-Json}})
    if($records|Where-Object{$_.Level -in @('Error','Fatal')}){throw 'Unexpected error/fatal in viewer lifetime'};$checks.Add('no-unexpected-error-or-fatal')
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$true;Checks=$checks;UnexpectedDialogs=0;VisualPercentageMeasured=$false;ProductionParity=$false;CodecSimulated=$true;ChromiumRuntimeSimulated=$false})
}catch{
    $failure=$_;if($handle -and $process -and -not $process.HasExited){try{Snapshot 'failure';$tree=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action inspect -ProcessId $process.Id -WindowHandle $handle -TimeoutSeconds 5;Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'failure-tree.json') $tree}catch{}}
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$false;Checks=$checks;Failure=[string]$failure});throw $failure
}finally{
    if($process){if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)};$process.Dispose()}
    foreach($child in $children){try{if(-not $child.HasExited){$child.Kill();$null=$child.WaitForExit(5000)}}finally{$child.Dispose()}}
    if($fixture){if(-not $fixture.HasExited){$fixture.Kill();$null=$fixture.WaitForExit(5000)};if($fixtureOutput.IsCompleted){[IO.File]::WriteAllText((Join-Path $ArtifactDirectory 'fixture.stdout.log'),$fixtureOutput.GetAwaiter().GetResult())};if($fixtureError.IsCompleted){[IO.File]::WriteAllText((Join-Path $ArtifactDirectory 'fixture.stderr.log'),$fixtureError.GetAwaiter().GetResult())};$fixture.Dispose()}
}
