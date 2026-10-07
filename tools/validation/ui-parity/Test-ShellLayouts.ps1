<#
.SYNOPSIS
Captures assigned shell regions, command geometry and native resizing in an isolated demo display profile.
.DESCRIPTION
Uses the unchanged independent finite supervisor and driver. Only its owned PID/start time and synthetic
profile are controlled. Screenshots require explicit inspection; this script never declares legacy visual parity.
Artifact directories beginning native-splitter- select the separate native drag/restore probe, preserving
its failure independently of geometry checks. Reference checkouts use their own supervisor and expected executable.
messages-layout- selects placement/hide/restore independently of resizing; caption-maximize- uses the owned
caption button as a separate resize diagnostic. All original resize/drag assertions and failed receipts remain.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ArtifactDirectory,[switch]$ScenarioWorker,[string]$ExecutablePath,[switch]$BaselineShell,[switch]$NativeSplitterOnly)
$ErrorActionPreference='Stop'
$tools=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$NativeSplitterOnly=$NativeSplitterOnly -or (Split-Path -Leaf $ArtifactDirectory).StartsWith('native-splitter-', [StringComparison]::Ordinal)
$MessageLayoutsOnly=(Split-Path -Leaf $ArtifactDirectory).StartsWith('messages-layout-', [StringComparison]::Ordinal)
$CaptionMaximize=(Split-Path -Leaf $ArtifactDirectory).StartsWith('caption-maximize-', [StringComparison]::Ordinal)
if(-not $ScenarioWorker){
 if($ExecutablePath){throw 'Executable override is worker-only; reference runs must use their own checkout supervisor'}
 & "$tools\Invoke-DocViewUiScenario.ps1" -ScriptPath $PSCommandPath -ArtifactDirectory $ArtifactDirectory -TimeoutSeconds 300 -StepTimeoutSeconds 35;return
}
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class ShellParityNative {
    [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] public struct Point { public int X, Y; }
    [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr window, out Rect rectangle);
    [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr window, out Rect rectangle);
    [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr window);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
}
'@
. "$tools\Write-DocViewUiScenarioState.ps1"
$null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
$profile=Join-Path $ArtifactDirectory 'display.json'
$exe=[IO.Path]::GetFullPath((Join-Path $tools '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'))
if($ExecutablePath){
 $candidate=[IO.Path]::GetFullPath($ExecutablePath);$checkout=[IO.Path]::GetFullPath((Join-Path $tools '..')).TrimEnd('\')+'\'
 if(-not $candidate.StartsWith($checkout,[StringComparison]::OrdinalIgnoreCase) -or [IO.Path]::GetFileName($candidate) -ne 'DocView.Presentation.Wpf.exe'){throw 'Reference executable must remain inside this checkout'}
 $exe=$candidate
}
$script:process=$null;$script:handle=0;$script:root=$null;$script:version=0
$checks=[Collections.Generic.List[string]]::new();$geometry=[Collections.Generic.List[object]]::new()
$commands=@('Archive.SearchFound','Toolbar.Properties','Archive.Refresh','Catalog.Grouping','Catalog.Filter','Archive.ToggleMessages','Archive.SendMessage','Archive.Links','Catalog.Goto','Archive.GotoWork','Archive.UndoWork','Archive.RedoWork')
if($BaselineShell){$commands=@($commands|Where-Object {$_ -ne 'Toolbar.Properties'})}
function Step([string]$Action){$script:version++;Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'state.json') ([pscustomobject]@{Version=$script:version;LastAction=$Action;ExpectedState=$Action;WindowHandle=$handle})}
function Find([string]$Id){$root.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))}
function Wait([scriptblock]$Condition,[string]$Expected){Step $Expected;$watch=[Diagnostics.Stopwatch]::StartNew();do{if(& $Condition){return};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt 20);throw $Expected}
function Act([string]$Action,[string]$Id){Step "$Action $Id";$null=& "$tools\Invoke-DocViewUi.ps1" -Action $Action -ProcessId $process.Id -WindowHandle $handle -AutomationId $Id -TimeoutSeconds 10}
function Menu([string]$Group,[string]$Id){Step "menu $Group $Id";(Find $Group).GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand();Wait {$null -ne (Find $Id) -and -not (Find $Id).Current.IsOffscreen} 'visible menu command';(Find $Id).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()}
function Ready{Wait {(Find 'Archive.Refresh').Current.IsEnabled} 'shell ready'}
function NativeRectangle{
 $rectangle=[ShellParityNative+Rect]::new();$client=[ShellParityNative+Rect]::new()
 if(-not [ShellParityNative]::GetWindowRect([IntPtr]$handle,[ref]$rectangle) -or -not [ShellParityNative]::GetClientRect([IntPtr]$handle,[ref]$client)){throw 'Cannot measure owned native window'}
 [pscustomobject]@{Left=$rectangle.Left;Top=$rectangle.Top;Width=$rectangle.Right-$rectangle.Left;Height=$rectangle.Bottom-$rectangle.Top;ClientWidth=$client.Right-$client.Left;ClientHeight=$client.Bottom-$client.Top;Maximized=[ShellParityNative]::IsZoomed([IntPtr]$handle);Minimized=[ShellParityNative]::IsIconic([IntPtr]$handle);UiaState=[string]$root.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).Current.WindowVisualState}
}
function CaptureDocumentMenuPopup{
 Wait {$item=Find 'Menu.Properties';$item -and -not $item.Current.IsOffscreen -and -not $item.Current.BoundingRectangle.IsEmpty} 'owned document menu popup visible'
 $bounds=(Find 'Menu.Properties').Current.BoundingRectangle;$point=[ShellParityNative+Point]::new();$point.X=[int]($bounds.Left+$bounds.Width/2);$point.Y=[int]($bounds.Top+$bounds.Height/2)
 $popup=[ShellParityNative]::WindowFromPoint($point);$owner=[uint32]0;$null=[ShellParityNative]::GetWindowThreadProcessId($popup,[ref]$owner)
 if($owner -ne $process.Id -or $popup -eq [IntPtr]$handle){throw 'Menu popup capture did not resolve a separate owned HWND'}
 Step 'capture separate owned document menu popup'
 $null=& "$tools\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle ([long]$popup) -OutputPath (Join-Path $ArtifactDirectory 'document-menu-popup.png') -TimeoutSeconds 5
}
function Capture([string]$Name){
 Step "render $Name"
 $null=& "$tools\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory ($Name+'.png')) -TimeoutSeconds 5
 $bounds=$root.Current.BoundingRectangle
 $regions=foreach($id in @('Archive.Folders','Archive.Documents','Messages.List','Archive.DocumentCard','Archive.Status','Layout.DocumentSplitter','Layout.TreeSplitter')+$commands){
  $control=Find $id
  if($control){$r=$control.Current.BoundingRectangle;[pscustomobject]@{Id=$id;X=$r.X-$bounds.X;Y=$r.Y-$bounds.Y;Width=$r.Width;Height=$r.Height;Offscreen=$control.Current.IsOffscreen;Enabled=$control.Current.IsEnabled}}
 }
 $geometry.Add([pscustomobject]@{Checkpoint=$Name;Dpi=[ShellParityNative]::GetDpiForWindow([IntPtr]$handle);WindowWidth=$bounds.Width;WindowHeight=$bounds.Height;Native=NativeRectangle;Regions=@($regions)})
}
function ToolbarInside{
 $bounds=$root.Current.BoundingRectangle;$last=$null
 foreach($id in $commands){$control=Find $id;$r=$control.Current.BoundingRectangle
  if($control.Current.IsOffscreen -or $r.IsEmpty -or $r.Right -gt $bounds.Right -or $r.Left -lt $bounds.Left){throw ('Unreachable toolbar command '+$id)}
  if($last -and $r.Top -lt $last.Top-1){throw 'Toolbar group rows reversed'}
  if($last -and [math]::Abs($r.Top-$last.Top) -lt 1 -and $r.Left -lt $last.Right-1){throw 'Toolbar command overlap'}
  $last=$r
 }
}
function Launch{
 $start=[Diagnostics.ProcessStartInfo]::new($exe);$start.UseShellExecute=$false;$start.Arguments='--demo --demo-display-profile "'+$profile+'" --log-directory "'+(Join-Path $ArtifactDirectory 'logs')+'"'
 $script:process=[Diagnostics.Process]::Start($start);$null=$process.Handle
 Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'owned-process.json') ([pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks})
 Wait {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'owned shell exists'
 $script:handle=[long]$process.MainWindowHandle;$script:root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$handle)
 Wait {$null -ne (Find 'Document.1')} 'synthetic first page';Ready
}
function CloseOwned{Act 'close' '';if(-not $process.WaitForExit(10000) -or $process.ExitCode -ne 0){throw 'Owned shell did not exit normally'};$process.Dispose();$script:process=$null}
function NativeSplit{
 Step 'activate owned shell before measuring native splitter'
 Act 'focus' ''
 $split=Find 'Layout.DocumentSplitter';$r=$split.Current.BoundingRectangle;$bounds=$root.Current.BoundingRectangle
 $native=NativeRectangle;$point=[ShellParityNative+Point]::new();$point.X=[int]($r.Left+$r.Width/2);$point.Y=[int]($r.Top+50)
 $pointOwner=[uint32]0;$pointWindow=[ShellParityNative]::WindowFromPoint($point);$null=[ShellParityNative]::GetWindowThreadProcessId($pointWindow,[ref]$pointOwner)
 $pointProcess='none';if($pointOwner){try{$pointProcess=([Diagnostics.Process]::GetProcessById($pointOwner)).ProcessName}catch{$pointProcess='exited'}}
 Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'native-splitter-diagnostic.json') ([pscustomobject]@{Native=$native;Splitter=[pscustomobject]@{Left=$r.Left;Top=$r.Top;Width=$r.Width;Height=$r.Height;Offscreen=$split.Current.IsOffscreen};Point=[pscustomobject]@{X=$point.X;Y=$point.Y;Owned=$pointOwner -eq $process.Id;ProcessName=$pointProcess};OwnerWindow=$pointWindow -eq [IntPtr]$handle})
 if($r.IsEmpty -or $r.Width -le 0 -or $r.Height -le 50 -or $split.Current.IsOffscreen){throw 'Document splitter has no reachable native geometry'}
 Step 'native manual document splitter drag'
 $null=& "$tools\Invoke-DocViewUi.ps1" -Action drag -ProcessId $process.Id -WindowHandle $handle -X ([int]($r.Left+$r.Width/2-$bounds.Left)) -Y ([int]($r.Top+50-$bounds.Top)) -EndX ([int]($r.Left+$r.Width/2-$bounds.Left+80)) -EndY ([int]($r.Top+50-$bounds.Top)) -TimeoutSeconds 10
 Capture 'manual-splitter'
}
function MessageLayouts{
 foreach($placement in @(0,1,2)){
  Step ('placement '+$placement);(Find 'Menu.Settings').GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand();(Find 'Messages.Placement').GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
  (Find ('Messages.Placement.'+$placement)).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke();Ready;Capture ('messages-'+$placement)
 }
 Menu 'Menu.View' 'Menu.ShowMessages';Ready;Capture 'messages-hidden';$checks.Add('three-message-placements-and-hidden')
}
try{
 Launch
 $window=$root.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern)
 if($window.Current.WindowVisualState -ne [Windows.Automation.WindowVisualState]::Maximized){throw 'DIV-052 maximized launch lost'}
 ToolbarInside;Capture 'work-maximized-empty-selection';$checks.Add('maximized-toolbar-order-and-visibility')
 if($NativeSplitterOnly){
  NativeSplit;CloseOwned;$saved=Get-Content -Raw -Encoding UTF8 -LiteralPath $profile|ConvertFrom-Json
  if($saved.Layout.LeftFraction -le .26){throw 'Native document splitter failed to change/persist left fraction'}
  Launch;Capture 'restored-profile';CloseOwned
  Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$true;Checks=@('native-splitter-and-restore');NativeMouse=$true;VisualInspection='pending';LegacyRuntimeMatched=$false;BaselineShell=[bool]$BaselineShell});return
 }
 Act 'select' 'Document.1';Ready;Wait {(Find 'Archive.DocumentCard').Current.Name -match '#1001'} 'selected synthetic details loaded'
 Capture 'work-maximized-selected'
 # The demo composition deliberately has no SQL-backed property factory; the counterpart must stay disabled.
 if(-not $BaselineShell -and (Find 'Toolbar.Properties').Current.IsEnabled){throw 'Unavailable demo properties were enabled'}
 (Find 'Menu.Document').GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
 if((Find 'Menu.Properties').Current.IsEnabled){throw 'Property toolbar/menu availability differs'}
 CaptureDocumentMenuPopup
 Capture 'document-menu'
 (Find 'Menu.Document').GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse()
 $checks.Add('property-menu-toolbar-both-disabled-without-demo-factory')
 if($MessageLayoutsOnly){
  MessageLayouts;CloseOwned;$saved=Get-Content -Raw -Encoding UTF8 -LiteralPath $profile|ConvertFrom-Json
  if($saved.Layout.MessagePlacement -ne 2 -or $saved.Layout.MessagesVisible){throw 'Message layout profile not persisted'}
  Launch;Capture 'restored-profile'
  $restoredMessages=Find 'Messages.List';if($restoredMessages -and -not $restoredMessages.Current.IsOffscreen){throw 'Hidden message layout did not restore'}
  CloseOwned;$checks.Add('isolated-message-profile-restore')
  Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$true;Checks=$checks;VisualInspection='pending';LegacyRuntimeMatched=$false;NativeDrag='separate probe';SourceSha=(& git -C (Join-Path $tools '..') rev-parse HEAD)});return
 }
 $window.SetWindowVisualState([Windows.Automation.WindowVisualState]::Normal)
 $transform=$root.GetCurrentPattern([Windows.Automation.TransformPattern]::Pattern);$transform.Resize(1032,530)
 Wait {[math]::Abs($root.Current.BoundingRectangle.Width-1032) -lt 3} 'normal rectangle applied';ToolbarInside;Capture 'work-normal'
 $minimum=if($BaselineShell){350}else{430};$transform.Resize(720,$minimum);Wait {[math]::Abs($root.Current.BoundingRectangle.Width-720) -lt 3} 'minimum rectangle applied';ToolbarInside;Capture 'work-minimum'
 $checks.Add('normal-minimum-toolbar-no-overlap')
 Act 'focus' ''
 $window=$root.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern)
 if($CaptionMaximize){Act 'invoke' 'Maximize'}else{$window.SetWindowVisualState([Windows.Automation.WindowVisualState]::Maximized)}
 Wait {$window.Current.WindowVisualState -eq [Windows.Automation.WindowVisualState]::Maximized -and $root.Current.BoundingRectangle.Width -gt 1032} 'maximized rectangle applied';Ready
 MessageLayouts
 NativeSplit
 Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'geometry.json') $geometry
 CloseOwned
 $saved=Get-Content -Raw -Encoding UTF8 -LiteralPath $profile|ConvertFrom-Json
 if($saved.Layout.LeftFraction -le .26 -or $saved.Layout.MessagePlacement -ne 2 -or $saved.Layout.MessagesVisible){throw 'Manual splitter/message profile not persisted'}
 Launch;Capture 'restored-profile';$checks.Add('native-splitter-and-isolated-profile-restore');CloseOwned
 Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'geometry.json') $geometry
 Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$true;Checks=$checks;NativeMouse=$true;VisualInspection='pending';LegacyRuntimeMatched=$false;HigherDpi='BLOCKED_NO_MATCHING_MONITOR_OR_AUTHORIZED_PER_WINDOW_SETUP';Data='synthetic demo';Profile='owned isolated demo display profile';SourceSha=(& git -C (Join-Path $tools '..') rev-parse HEAD);WorkingTree='assigned shell visual changes'})
}catch{
 $failure=$_;if($process -and -not $process.HasExited){try{Capture 'failure'}catch{}}
 Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$false;Checks=$checks;Failure=[string]$failure});throw $failure
}finally{Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'geometry.json') $geometry;if($process){if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)};$process.Dispose()}}
