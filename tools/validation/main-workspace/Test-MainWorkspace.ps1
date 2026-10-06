<#
.SYNOPSIS
One connected owned simulator workspace: navigation, compact commands, native splitters, geometry and profile reopen.
.DESCRIPTION
No SQL writes, browser activation, cache activation or native save. Private TEMP evidence only.
Every wait is finite; the independent unchanged supervisor captures stalled state and owns process-tree cleanup.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ArtifactDirectory,[switch]$ScenarioWorker,[switch]$BoundsOnly)
$ErrorActionPreference='Stop'
$tools=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
if(-not $ScenarioWorker){
 $previous=[Environment]::GetEnvironmentVariable('DOCVIEW_TEST_WORKSPACE_BOUNDS_ONLY','Process')
 try{$env:DOCVIEW_TEST_WORKSPACE_BOUNDS_ONLY=if($BoundsOnly){'1'}else{'0'};& "$tools\Invoke-DocViewUiScenario.ps1" -ScriptPath $PSCommandPath -ArtifactDirectory $ArtifactDirectory -TimeoutSeconds 360 -StepTimeoutSeconds 35}
 finally{[Environment]::SetEnvironmentVariable('DOCVIEW_TEST_WORKSPACE_BOUNDS_ONLY',$previous,'Process')}
 return
}
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
. "$tools\Write-DocViewUiScenarioState.ps1"
Add-Type @'
using System;using System.Runtime.InteropServices;
public static class MainWorkspaceNative {
 [StructLayout(LayoutKind.Sequential)]public struct Rect{public int Left,Top,Right,Bottom;}
 [DllImport("user32.dll")]public static extern bool GetWindowRect(IntPtr window,out Rect value);
 [DllImport("user32.dll")]public static extern bool IsZoomed(IntPtr window);
 [DllImport("user32.dll")]public static extern uint GetWindowThreadProcessId(IntPtr window,out uint process);
}
'@
$null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
$profile=Join-Path $ArtifactDirectory 'display.json'
$exe=[IO.Path]::GetFullPath((Join-Path $tools '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'))
$script:process=$null;$script:handle=0;$script:version=0
$checks=[Collections.Generic.List[string]]::new();$geometry=[Collections.Generic.List[object]]::new();$exits=[Collections.Generic.List[int]]::new()
function Step([string]$name){$script:version++;Write-Host $name;Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'state.json') ([pscustomobject]@{Version=$version;LastAction=$name;ExpectedState=$name;WindowHandle=$handle})}
function Find([string]$id,$scope=$script:root){if($null -eq $scope){return $null};$scope.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$id))}
function Wait([scriptblock]$condition,[string]$expected){Step $expected;$watch=[Diagnostics.Stopwatch]::StartNew();do{if(& $condition){return};if($process -and $process.HasExited){throw 'Owned application exited unexpectedly'};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt 25);throw $expected}
function Act([string]$action,[string]$id,[long]$window=$script:handle){Step "$action $id";$null=& "$tools\Invoke-DocViewUi.ps1" -Action $action -ProcessId $process.Id -WindowHandle $window -AutomationId $id -TimeoutSeconds 8}
function Bounds([string]$id){$element=Find $id;if($null -eq $element){throw "Missing geometry control $id"};$element.Current.BoundingRectangle}
function Capture([string]$name,[long]$window=$script:handle){Step "checkpoint $name";$null=& "$tools\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $window -OutputPath (Join-Path $ArtifactDirectory ($name+'.png')) -TimeoutSeconds 8}
function Menu([string]$group,[string]$id){
 Act 'focus' $group;Step "expand $group";(Find $group).GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
 Wait {$null -ne (Find $id)} "visible command $id"
 Step "invoke visible command $id";$items=$root.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$id))
 $visible=@($items|Where-Object {-not $_.Current.IsOffscreen});if($visible.Count -eq 0){throw "Missing visible command $id"}
 foreach($item in $visible){if(-not [Windows.Automation.Automation]::Compare($item,$visible[0])){throw "Ambiguous command $id"}}
 if(-not $visible[0].Current.IsEnabled){throw "Disabled command $id"};$visible[0].GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
}
function Ready{Wait {$button=Find 'Archive.Refresh';$button -and $button.Current.IsEnabled} 'workspace initialization and operation complete'}
function Launch{
 Step 'launch own isolated simulator workspace';$start=[Diagnostics.ProcessStartInfo]::new($exe);$start.UseShellExecute=$false
 $start.Arguments='--demo --demo-substitution --demo-notifications --demo-display-profile "'+$profile+'" --log-directory "'+(Join-Path $ArtifactDirectory 'logs')+'"'
 $start.EnvironmentVariables.Remove('DOCVIEW_WEB_FORM_FALLBACK');$start.EnvironmentVariables.Remove('DOCVIEW_WEB_ALLOWED_ORIGINS')
 $script:process=[Diagnostics.Process]::Start($start);$null=$process.Handle
 Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'owned-process.json') ([pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks})
 Wait {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'owned main HWND'
 $script:handle=[long]$process.MainWindowHandle;$script:root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$handle)
 Ready;Wait {$null -ne (Find 'Document.1')} 'bounded initial work page'
}
function CloseOwned{
 Act 'close' '';Step 'normal owned root exit'
 if(-not $process.WaitForExit(15000) -or $process.ExitCode -ne 0){throw 'Owned root did not exit normally'}
 $exits.Add([int]$process.ExitCode);$process.Dispose();$script:process=$null
}
function Native{
 $owner=[uint32]0;$null=[MainWorkspaceNative]::GetWindowThreadProcessId([IntPtr]$handle,[ref]$owner);if($owner -ne $process.Id){throw 'Native owner mismatch'}
 $rect=[MainWorkspaceNative+Rect]::new();if(-not [MainWorkspaceNative]::GetWindowRect([IntPtr]$handle,[ref]$rect)){throw 'Native bounds unavailable'}
 [pscustomobject]@{Left=$rect.Left;Top=$rect.Top;Width=$rect.Right-$rect.Left;Height=$rect.Bottom-$rect.Top;Zoomed=[MainWorkspaceNative]::IsZoomed([IntPtr]$handle)}
}
function Record([string]$name){$geometry.Add([pscustomobject]@{State=$name;Native=Native;Tree=Bounds 'Archive.Folders';Grid=Bounds 'Archive.Documents'})}
function Drag([string]$splitter,[int]$dx,[int]$dy,[string]$panel,[string]$dimension){
 $before=Bounds $panel;$point=Bounds $splitter;if($point.Width -le 0 -or $point.Height -le 0){throw "Invisible splitter $splitter"}
 # UIA rectangles are screen coordinates; the existing native driver accepts offsets from the owned outer HWND.
 $native=Native;$x=[int]($point.Left+$point.Width/2-$native.Left);$y=[int]($point.Top+$point.Height/2-$native.Top)
 Step "native drag $splitter";$null=& "$tools\Invoke-DocViewUi.ps1" -Action drag -ProcessId $process.Id -WindowHandle $handle -X $x -Y $y -EndX ($x+$dx) -EndY ($y+$dy) -TimeoutSeconds 8
 Wait {[math]::Abs((Bounds $panel).$dimension-$before.$dimension) -gt 15} "actual $panel $dimension changed"
 $after=Bounds $panel;$geometry.Add([pscustomobject]@{State=$splitter;Before=$before;After=$after;PointerDx=$dx;PointerDy=$dy})
 $checks.Add('native-change-'+$splitter)
}
function Placement([int]$value){
 Act 'focus' 'Menu.Settings';(Find 'Menu.Settings').GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
 Step "message placement $value";(Find 'Messages.Placement').GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
 Wait {$item=Find ('Messages.Placement.'+$value);$item -and -not $item.Current.IsOffscreen} 'placement item visible'
 (Find ('Messages.Placement.'+$value)).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke();Ready
 Wait {$list=Find 'Messages.List';$list -and -not $list.Current.IsOffscreen -and $list.Current.BoundingRectangle.Height -ge 40} 'message body viewport visible'
 $message=Bounds 'Messages.List';$grid=Bounds 'Archive.Documents'
 if($value -eq 0 -and $message.Bottom -gt $grid.Top+2){throw 'Messages are not above document list'}
 if($value -eq 1 -and $message.Left -lt $grid.Right-2){throw 'Side messages overlap navigation'}
 if($value -eq 2 -and $message.Top -lt (Bounds 'Preview.ImageViewport').Bottom-2){throw 'Bottom messages overlap viewer'}
 $body=Find 'Message.999';if($null -eq $body){throw 'Current document message missing'}
 $texts=$body.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::Edit))
 if(@($texts|Where-Object {$_.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value -like 'Тестовое сообщение*'}).Count -eq 0){throw 'Message body inaccessible'}
 $checks.Add('readable-message-placement-'+$value)
}
function Profile{Get-Content -LiteralPath $profile -Raw -Encoding UTF8|ConvertFrom-Json}
function MessageExtentHeight{
 # DockPanel has no UIA peer. Measure the real list and pager union instead of inventing a peer or weakening geometry.
 $list=Bounds 'Messages.List';$pager=Find 'Messages.Previous'
 if($pager -and -not $pager.Current.IsOffscreen){return $list.Bottom-$pager.Current.BoundingRectangle.Top}
 return $list.Height
}
try{
 Launch
 if($env:DOCVIEW_TEST_WORKSPACE_BOUNDS_ONLY -eq '1'){
  Act 'select' 'Document.1';Wait {(Find 'Preview.Next').Current.IsEnabled} 'bounds probe current image ready'
  Placement 2;$splitter=Bounds 'Layout.MessageBottomSplitter';$delta=[int](140-$splitter.Top-$splitter.Height/2)
  Drag 'Layout.MessageBottomSplitter' 0 $delta 'Messages.List' 'Height'
  Wait {(Bounds 'Preview.ImageViewport').Height -gt 0} 'extreme bottom drag retains image surface'
  Capture 'bounded-extreme-bottom-drag'
  $root.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).SetWindowVisualState([Windows.Automation.WindowVisualState]::Normal)
  Wait {-not (Native).Zoomed} 'bounds probe native restored state';$root.GetCurrentPattern([Windows.Automation.TransformPattern]::Pattern).Resize(720,430)
  Wait {[math]::Abs((Native).Width-720) -lt 3 -and (Bounds 'Preview.ImageViewport').Height -gt 0} 'extreme manual preference fits minimum'
  Record 'extreme-manual-minimum';Capture 'bounded-minimum-after-extreme-drag'
  $manual=(Profile).Layout.BottomMessageHeight
  if($manual -lt 500){throw 'Expected a genuinely large manual bottom extent'}
  CloseOwned
  if([math]::Abs((Profile).Layout.BottomMessageHeight-$manual) -gt 2){throw 'Minimum close overwrote large manual preference'}
  $checks.Add('extreme-drag-bounds-and-minimum-close-preserve-manual-intent')
  Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'geometry.json') $geometry
  Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$true;BoundsOnly=$true;Checks=$checks;NativeExitCodes=$exits;NativeInputVerified=$true})
  return
 }
 Record 'default-maximized'
 if(-not (Native).Zoomed){throw 'Default window is not natively maximized'}
 $fraction=(Bounds 'Archive.Folders').Width/((Bounds 'Archive.Menu').Width-8)
 if([math]::Abs($fraction-.25) -gt .01){throw 'Default navigation fraction changed'}
 Act 'select' 'Document.1';Wait {(Find 'Preview.Next').Current.IsEnabled} 'actual work image ready'
 Capture '01-work-before'
 Step 'set page input';(Find 'Preview.PageNumber').GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('2');Act 'invoke' 'Preview.Go'
 Wait {(Find 'Preview.Status').Current.Name -match 'Страница 2 из 3'} 'page two ready'
 Act 'invoke' 'Preview.Rotate';Wait {(Find 'Preview.Rotate').Current.IsEnabled} 'rotation completed'
 Act 'invoke' 'Preview.ZoomIn';Wait {(Find 'Preview.ZoomOut').Current.IsEnabled} 'zoom completed'
 Act 'invoke' 'Preview.ShowThumbnails';Wait {$item=Find 'Preview.Thumbnail.1';$null -eq $item -or $item.Current.IsOffscreen} 'thumbnail lane hidden'
 Act 'invoke' 'Preview.ShowThumbnails';Wait {$null -ne (Find 'Preview.Thumbnail.1')} 'lazy thumbnails restored'
 Act 'select' 'Preview.Variant.Image.10011';Wait {(Find 'Preview.Status').Current.Name -match 'Страница 1 из 3'} 'non-main independent page'
 Act 'select' 'Preview.Variant.Image.10010';Wait {(Find 'Preview.Status').Current.Name -match 'Страница 2 из 3'} 'main page restored'
 Act 'invoke' 'Preview.RequestCopy';Wait {(Find 'Preview.Status').Current.Name -match 'Ожидание архивной копии'} 'explicit copy queued'
 Menu 'Menu.Help' 'Notifications.Simulate';Wait {(Find 'Preview.Status').Current.Name -match 'Копия зарегистрирована'} 'copy completes through explicit simulator event'
 Act 'invoke' 'Messages.Next';Wait {(Find 'Messages.PageCounter').Current.Name -match '101.*125'} 'bounded second message page'
 Act 'invoke' 'Messages.Previous';Wait {$null -ne (Find 'Message.999')} 'first message page restored'
 $checks.Add('compact-page-rotation-zoom-variant-thumbnail-commands')
 Drag 'Layout.DocumentSplitter' 120 0 'Archive.Folders' 'Width'
 Drag 'Layout.TreeSplitter' 0 45 'Archive.Folders' 'Height'
 Placement 0;Drag 'Layout.MessageListSplitter' 0 80 'Messages.List' 'Height';Capture '02-messages-list'
 Placement 1;Drag 'Layout.MessageSideSplitter' 110 0 'Messages.List' 'Width';Capture '03-messages-side'
 Placement 2;Drag 'Layout.MessageBottomSplitter' 0 -70 'Messages.List' 'Height';Capture '04-messages-bottom'
 Wait {(Profile).Layout.BottomMessageHeight -gt 160} 'arranged final profile saved'
 $saved=(Profile).Layout
 Menu 'Menu.View' 'Menu.ShowMessages';Wait {$item=Find 'Messages.List';$null -eq $item -or $item.Current.IsOffscreen} 'messages hidden'
 Step 'restore native window before normal resize';$root.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).SetWindowVisualState([Windows.Automation.WindowVisualState]::Normal)
 Wait {-not (Native).Zoomed} 'native restored state';$root.GetCurrentPattern([Windows.Automation.TransformPattern]::Pattern).Resize(1032,530)
 Wait {[math]::Abs((Native).Width-1032) -lt 3} 'native normal geometry';Record 'normal'
 $root.GetCurrentPattern([Windows.Automation.TransformPattern]::Pattern).Resize(720,430)
 Wait {[math]::Abs((Native).Width-720) -lt 3} 'native minimum geometry';Record 'minimum';Capture '05-minimum-selected'
 if((Find 'Preview.Status').Current.Name -notmatch 'Страница 2 из 3'){throw 'Resize lost selected page'}
 Menu 'Menu.View' 'Menu.ShowMessages'
 foreach($placement in @(0,1,2)){
  Placement $placement;$n=Native;$grid=Bounds 'Archive.Documents';$messages=Bounds 'Messages.List';$viewer=Bounds 'Preview.ImageViewport'
  if($grid.Height -lt 45 -or $grid.Bottom -gt $n.Top+$n.Height-8 -or $messages.Bottom -gt $n.Top+$n.Height-8 -or $viewer.Height -le 0){throw 'Minimum viewport clipped a required workspace surface'}
  Capture ('05-minimum-messages-'+$placement)
 }
 Menu 'Menu.View' 'Menu.ShowMessages';Wait {$item=Find 'Messages.List';$null -eq $item -or $item.Current.IsOffscreen} 'messages hidden after minimum fitting'
 $root.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).SetWindowVisualState([Windows.Automation.WindowVisualState]::Maximized)
 Wait {$n=Native;$n.Zoomed -and $n.Width -gt 1032} 'native repeated maximize';Record 're-maximized'
 $root.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).SetWindowVisualState([Windows.Automation.WindowVisualState]::Normal)
 Wait {-not (Native).Zoomed -and [math]::Abs((Native).Width-720) -lt 3} 'native minimum restored';Record 're-restored'
 $root.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).SetWindowVisualState([Windows.Automation.WindowVisualState]::Maximized)
 Wait {(Native).Zoomed} 'maximize for remaining navigation';$checks.Add('native-normal-minimum-maximize-restore-retains-page')
 Act 'select' 'Folder.1.11';Ready
 Menu 'Menu.Settings' 'Menu.SharedAccess';Wait {$null -ne (Find 'SharedAccess.Window')} 'owner shared access opened'
 $dialog=Find 'SharedAccess.Window';$dialogHandle=[long]$dialog.Current.NativeWindowHandle
 Wait {$control=Find 'SharedAccess.Add' $dialog;$control -and $control.Current.IsEnabled} 'actual owner grants ready';Capture '06-owner-shared-access' $dialogHandle
 Act 'invoke' 'SharedAccess.Close' $dialogHandle;Wait {$null -eq (Find 'SharedAccess.Window')} 'owner grant dialog drained'
 Menu 'Menu.Settings' 'Menu.SharedAccess';Wait {$null -ne (Find 'SharedAccess.Window')} 'same owner grants reopened'
 Act 'invoke' 'SharedAccess.Close' ([long](Find 'SharedAccess.Window').Current.NativeWindowHandle);Wait {$null -eq (Find 'SharedAccess.Window')} 'reopened owner grants drained'
 Act 'select' 'Folder.2.0';Ready
 Act 'focus' 'Menu.Settings';(Find 'Menu.Settings').GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
 if((Find 'Menu.SharedAccess').Current.IsEnabled){throw 'Delegated context enabled owner grants'}
 (Find 'Menu.Settings').GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse();$checks.Add('owner-grant-open-cancel-reopen-delegated-denial')
 Act 'select' 'Folder.1.0';Ready;Act 'select' 'Document.1';Wait {(Find 'Preview.Next').Current.IsEnabled} 'work image after folder transition'
 Act 'invoke' 'Catalog.Goto';Ready;Wait {$null -ne (Find 'Catalog.Document.1001')} 'actual catalog route loaded';Act 'select' 'Catalog.Document.1001';Wait {(Find 'Preview.Next').Current.IsEnabled} 'catalog image ready';Capture '07-catalog'
 # The simulator's constructor supplies searchable documents, not an already populated Found set.
 # Produce Found through its actual existing search UI; these effects are in-memory and never SQL.
 Menu 'Menu.Document' 'Menu.FindDocument';Wait {$null -ne (Find 'Found.DocumentIds.Window')} 'document-code editor opened'
 $picker=Find 'Found.DocumentIds.Window';$pickerHandle=[long]$picker.Current.NativeWindowHandle
 (Find 'Found.DocumentIds.Input' $picker).GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('1001')
 Act 'invoke' 'Found.DocumentIds.Add' $pickerHandle;Act 'invoke' 'Found.DocumentIds.OK' $pickerHandle
 Wait {$null -ne (Find 'Found.Window')} 'existing search window opened';$search=Find 'Found.Window';$searchHandle=[long]$search.Current.NativeWindowHandle
 Wait {(Find 'Found.Search' $search).Current.IsEnabled} 'reviewed code search ready';Act 'invoke' 'Found.Search' $searchHandle
 Wait {$null -eq (Find 'Found.Window')} 'search result committed and owned dialog closed';Ready
 Menu 'Menu.Goto' 'Menu.GotoFound';Ready;Wait {$null -ne (Find 'Found.Document.1001')} 'actual Found page loaded';Act 'select' 'Found.Document.1001';Wait {(Find 'Preview.Next').Current.IsEnabled} 'Found image ready';Capture '08-found'
 Act 'invoke' 'Toolbar.NewWindow';Wait {$null -ne (Find 'Document.Window')} 'ready toolbar opens actual child';$child=Find 'Document.Window';$childHandle=[long]$child.Current.NativeWindowHandle
 Wait {(Find 'Preview.Next' $child).Current.IsEnabled} 'child image ready';Act 'close' '' $childHandle;Wait {$null -eq (Find 'Document.Window')} 'owned document child closed'
 Menu 'Menu.View' 'Menu.ClearSelection';Wait {-not (Find 'Toolbar.NewWindow').Current.IsEnabled} 'cleared context disables open command'
 $checks.Add('Work-Catalog-Found-typed-selection-and-ready-child-command')
 CloseOwned;$closed=(Profile).Layout
 foreach($property in @('LeftFraction','TreeHeight','ListMessageHeight','SideMessageWidth','BottomMessageHeight')){if([math]::Abs($closed.$property-$saved.$property) -gt 2){throw "Hidden/resize altered saved $property"}}
 if($closed.MessagesVisible){throw 'Hidden profile not persisted'}
 Launch;Wait {$item=Find 'Messages.List';$null -eq $item -or $item.Current.IsOffscreen} 'hidden profile restored'
 $fraction=(Bounds 'Archive.Folders').Width/((Bounds 'Archive.Menu').Width-8)
 if([math]::Abs($fraction-$saved.LeftFraction) -gt .01){throw 'Manual navigation fraction not restored'}
 if([math]::Abs((Bounds 'Archive.Folders').Height-$saved.TreeHeight) -gt 2){throw 'Manual tree height not restored'}
 Act 'select' 'Document.1';Wait {(Find 'Preview.Next').Current.IsEnabled} 'reopened work image ready';Menu 'Menu.View' 'Menu.ShowMessages'
 Placement 2;if([math]::Abs((MessageExtentHeight)-$saved.BottomMessageHeight) -gt 2){throw 'Bottom height not restored'}
 Placement 1;if([math]::Abs((Bounds 'Messages.List').Width-$saved.SideMessageWidth) -gt 2){throw 'Side width not restored'}
 Placement 0;if([math]::Abs((MessageExtentHeight)-$saved.ListMessageHeight) -gt 2){throw 'List height not restored'}
 Capture '09-reopened-manual-profile';CloseOwned;$checks.Add('all-manual-dimensions-hidden-retention-normal-exit-and-profile-reopen')
 Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'geometry.json') $geometry
 Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$true;Checks=$checks;NativeExitCodes=$exits;NativeInputVerified=$true;LegacyRuntimeCompared=$false})
}catch{
 $failure=$_;if($process -and -not $process.HasExited -and $handle){try{Capture 'failure';$null=& "$tools\Invoke-DocViewUi.ps1" -Action inspect -ProcessId $process.Id -WindowHandle $handle -TimeoutSeconds 3|ConvertTo-Json -Depth 8|Set-Content -Encoding UTF8 (Join-Path $ArtifactDirectory 'failure-tree.json')}catch{}}
 Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'geometry.json') $geometry
 Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$false;Checks=$checks;Failure=[string]$failure});throw $failure
}finally{if($process){if(-not $process.HasExited){& taskkill.exe /PID $process.Id /T /F|Out-Null};$process.Dispose()}}
