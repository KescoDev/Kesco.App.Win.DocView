<#
.SYNOPSIS
Pairs actual workspace/viewer states at native geometry, with one owned simulator profile and finite cleanup.
.DESCRIPTION
Uses the unchanged independent supervisor and window driver. Foreign DocView/driver users are awaited before
launch and each driver operation. Native gestures, public UI commands and persisted JSON verify the transferred
workspace contract; no SQL, private model state, browser or document writes occur. PNGs require actual inspection.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ArtifactDirectory,[switch]$ScenarioWorker,[switch]$BusyOnly,[switch]$ReadOnlySignatures,[switch]$MessagesOnly)
$ErrorActionPreference='Stop'
$tools=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
function ForeignDesktopUsers {
 @(Get-Process -ErrorAction SilentlyContinue | Where-Object {
  $_.Id -ne $PID -and ($_.ProcessName -in @('DocView','DocView.Presentation.Wpf','DocView.UiAutomation','DocView.RuleVisualProbe','DocView.MetadataVisualProbe') -or $_.ProcessName -like '*WindowDriver*') -and
  ($null -eq $script:process -or $_.Id -ne $script:process.Id)
 })
}
if(-not $ScenarioWorker){
 $previous=[Environment]::GetEnvironmentVariable('DOCVIEW_B_WORKSPACE_BUSY_ONLY','Process')
 $previousSql=[Environment]::GetEnvironmentVariable('DOCVIEW_B_WORKSPACE_SIGNATURES_ONLY','Process')
 $previousMessages=[Environment]::GetEnvironmentVariable('DOCVIEW_B_WORKSPACE_MESSAGES_ONLY','Process')
 try {
  while(@(ForeignDesktopUsers).Count -gt 0){Write-Host 'Desktop is occupied; awaiting foreign DocView/driver without cleanup';Start-Sleep -Seconds 30}
  $env:DOCVIEW_B_WORKSPACE_BUSY_ONLY=if($BusyOnly){'1'}else{'0'}
  $env:DOCVIEW_B_WORKSPACE_SIGNATURES_ONLY=if($ReadOnlySignatures){'1'}else{'0'}
  $env:DOCVIEW_B_WORKSPACE_MESSAGES_ONLY=if($MessagesOnly){'1'}else{'0'}
  & "$tools\Invoke-DocViewUiScenario.ps1" -ScriptPath $PSCommandPath -ArtifactDirectory $ArtifactDirectory -TimeoutSeconds 420 -StepTimeoutSeconds 35
 }finally{[Environment]::SetEnvironmentVariable('DOCVIEW_B_WORKSPACE_BUSY_ONLY',$previous,'Process');[Environment]::SetEnvironmentVariable('DOCVIEW_B_WORKSPACE_SIGNATURES_ONLY',$previousSql,'Process');[Environment]::SetEnvironmentVariable('DOCVIEW_B_WORKSPACE_MESSAGES_ONLY',$previousMessages,'Process')}
 return
}
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
. "$tools\Write-DocViewUiScenarioState.ps1"
Add-Type @'
using System;using System.Runtime.InteropServices;
public static class BWorkspaceNative {
 [StructLayout(LayoutKind.Sequential)]public struct Rect{public int Left,Top,Right,Bottom;}
 [DllImport("user32.dll")]public static extern bool GetWindowRect(IntPtr window,out Rect value);
 [DllImport("user32.dll")]public static extern bool GetClientRect(IntPtr window,out Rect value);
 [DllImport("user32.dll")]public static extern uint GetDpiForWindow(IntPtr window);
 [DllImport("user32.dll")]public static extern bool IsZoomed(IntPtr window);
}
'@
$null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
$profile=Join-Path $ArtifactDirectory 'display.json'
$exe=Join-Path $tools '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'
$script:process=$null;$script:handle=0;$script:root=$null;$script:version=0
$geometry=[Collections.Generic.List[object]]::new();$checks=[Collections.Generic.List[string]]::new();$exits=[Collections.Generic.List[int]]::new()
$source=git -C (Join-Path $tools '..') rev-parse HEAD
$trackedClean=@(git -C (Join-Path $tools '..') status --porcelain --untracked-files=no).Count -eq 0
function Step([string]$name){$script:version++;Write-Host $name;Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'state.json') ([pscustomobject]@{Version=$version;LastAction=$name;ExpectedState=$name;WindowHandle=$handle})}
function Find([string]$id,$scope=$script:root){if($null -eq $scope){return $null};$scope.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$id))}
function Wait([scriptblock]$condition,[string]$expected){Step $expected;$watch=[Diagnostics.Stopwatch]::StartNew();do{if(& $condition){return};if($process -and $process.HasExited){throw 'Owned application exited unexpectedly'};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt 25);throw $expected}
function DesktopReady {Wait {@(ForeignDesktopUsers).Count -eq 0} 'foreign desktop/driver released'}
function Act([string]$action,[string]$id,[long]$window=$script:handle){DesktopReady;Step "$action $id";$null=& "$tools\Invoke-DocViewUi.ps1" -Action $action -ProcessId $process.Id -WindowHandle $window -AutomationId $id -TimeoutSeconds 8}
function Native([long]$window=$script:handle){
 $rect=[BWorkspaceNative+Rect]::new();$client=[BWorkspaceNative+Rect]::new()
 if(-not [BWorkspaceNative]::GetWindowRect([IntPtr]$window,[ref]$rect) -or -not [BWorkspaceNative]::GetClientRect([IntPtr]$window,[ref]$client)){throw 'Native geometry unavailable'}
 [pscustomobject]@{Left=$rect.Left;Top=$rect.Top;Width=$rect.Right-$rect.Left;Height=$rect.Bottom-$rect.Top;ClientWidth=$client.Right-$client.Left;ClientHeight=$client.Bottom-$client.Top;Dpi=[BWorkspaceNative]::GetDpiForWindow([IntPtr]$window);Zoomed=[BWorkspaceNative]::IsZoomed([IntPtr]$window)}
}
function Bounds([string]$id){$element=Find $id;if($null -eq $element){throw "Missing geometry control $id"};$element.Current.BoundingRectangle}
function Capture([string]$name,[long]$window=$script:handle,$scope=$script:root){
 DesktopReady;Step "capture $name";$null=& "$tools\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $window -OutputPath (Join-Path $ArtifactDirectory ($name+'.png')) -TimeoutSeconds 8
 $ids=@('Archive.Folders','Archive.Documents','Archive.DocumentCard','Archive.Status','Messages.List','Messages.Previous','Messages.Next','Messages.PageCounter','Preview.Variants','Preview.First','Preview.Previous','Preview.PageNumber','Preview.Go','Preview.Next','Preview.Last','Preview.Rotate','Preview.ZoomOut','Preview.ZoomIn','Preview.ShowThumbnails','Preview.RequestCopy','Preview.ImageViewport','Preview.Status','Signatures.Panel','Signatures.Rows','Signatures.Remove')
 $regions=foreach($id in $ids){$element=Find $id $scope;if($element){$r=$element.Current.BoundingRectangle;[pscustomobject]@{Id=$id;Left=$r.Left;Top=$r.Top;Width=$r.Width;Height=$r.Height;Offscreen=$element.Current.IsOffscreen;Enabled=$element.Current.IsEnabled;Name=$element.Current.Name}}}
 $geometry.Add([pscustomobject]@{State=$name;Native=Native $window;Regions=@($regions)})
}
function Menu([string]$group,[string]$id){
 Act 'focus' $group;(Find $group).GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
 Wait {$item=Find $id;$item -and -not $item.Current.IsOffscreen} 'visible existing menu command'
 (Find $id).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
}
function Ready{Wait {$button=Find 'Archive.Refresh';$button -and $button.Current.IsEnabled} 'workspace initialized and idle'}
function Placement([int]$value){
 Act 'focus' 'Menu.Settings';(Find 'Menu.Settings').GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
 (Find 'Messages.Placement').GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
 Wait {$item=Find ('Messages.Placement.'+$value);$item -and -not $item.Current.IsOffscreen} 'message placement command visible'
 (Find ('Messages.Placement.'+$value)).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke();Ready
 Wait {$item=Find 'Messages.List';$item -and -not $item.Current.IsOffscreen -and $item.Current.BoundingRectangle.Height -gt 0} 'message list reachable'
}
function Launch {
 DesktopReady;Step 'launch own simulator profile'
 $start=[Diagnostics.ProcessStartInfo]::new([IO.Path]::GetFullPath($exe));$start.UseShellExecute=$false
 $start.Arguments='--demo --demo-substitution --demo-notifications --demo-display-profile "'+$profile+'" --log-directory "'+(Join-Path $ArtifactDirectory 'logs')+'"'
 if($env:DOCVIEW_B_WORKSPACE_SIGNATURES_ONLY -eq '1'){
  $start.Arguments='--log-directory "'+(Join-Path $ArtifactDirectory 'logs')+'"'
  $start.EnvironmentVariables['DOCVIEW_SQL_AUTH']='Windows';$start.EnvironmentVariables['DOCVIEW_SQL_SERVER']='localhost';$start.EnvironmentVariables['DOCVIEW_ENVIRONMENT']='Development'
 }
 if($env:DOCVIEW_B_WORKSPACE_BUSY_ONLY -eq '1'){$start.Arguments+=' --demo-pending-render'}
 $start.EnvironmentVariables.Remove('DOCVIEW_WEB_FORM_FALLBACK');$start.EnvironmentVariables.Remove('DOCVIEW_WEB_ALLOWED_ORIGINS')
 $script:process=[Diagnostics.Process]::Start($start);$null=$process.Handle
 Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'owned-process.json') ([pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks})
 Wait {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'owned simulator main HWND'
 $script:handle=[long]$process.MainWindowHandle;$script:root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$handle)
 Ready;Wait {$null -ne (Find $script:row)} 'synthetic work row ready'
}
function CloseOwned {
 Act 'close' '';Step 'actual normal owned root exit'
 if(-not $process.WaitForExit(15000) -or $process.ExitCode -ne 0){throw 'Owned root failed normal exit'}
 $exits.Add([int]$process.ExitCode);$process.Dispose();$script:process=$null;$script:root=$null
}
function AssertViewer {
 $client=Native;$bottom=$client.Top+$client.Height-8
 foreach($id in @('Preview.First','Preview.PageNumber','Preview.Next','Preview.Rotate','Preview.ZoomOut','Preview.ZoomIn','Preview.ShowThumbnails')){
  $element=Find $id;$r=$element.Current.BoundingRectangle
  if($element.Current.IsOffscreen -or $r.Width -le 0 -or $r.Height -le 0 -or $r.Right -gt $client.Left+$client.Width -or $r.Bottom -gt $bottom){throw "Viewer command clipped: $id"}
 }
 if((Bounds 'Preview.ImageViewport').Height -le 0 -or (Bounds 'Archive.Documents').Height -lt 45){throw 'Required image/list viewport clipped'}
}
$script:row='Document.1'
try {
 if($env:DOCVIEW_B_WORKSPACE_SIGNATURES_ONLY -eq '1'){
  Step 'unchanged existing synthetic stand admission; SELECT only'
  $connection=[Data.SqlClient.SqlConnection]::new('Server=localhost;Database=Документы;Integrated Security=true;Connect Timeout=5;ConnectRetryCount=0;Application Name=DocView.BWorkspaceVisualReadOnly')
  try{
   $connection.Open();$command=$connection.CreateCommand();$command.CommandTimeout=10
   $command.CommandText=@'
SELECT CASE WHEN CONVERT(nvarchar(128),SERVERPROPERTY('MachineName'))=@Machine
AND CONVERT(nvarchar(128),SERVERPROPERTY('Edition')) LIKE '%Developer%'
AND (SELECT COUNT(*) FROM dbo.Документы)=140
AND NOT EXISTS(SELECT 1 FROM dbo.Документы WHERE Описание NOT LIKE N'DOCVIEW-TEST-v1:%')
AND EXISTS(SELECT 1 FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID() AND Login IN('docview.test.operator','docview.test.admin') AND Примечания='DOCVIEW-TEST-v1')
THEN 1 ELSE 0 END
'@
   $null=$command.Parameters.AddWithValue('Machine',$env:COMPUTERNAME);$allowed=[int]$command.ExecuteScalar();$command.Dispose()
   Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'guard.json') ([pscustomobject]@{Allowed=$allowed;ReadOnly=$true;GuardModified=$false})
   if($allowed -ne 1){throw 'Existing synthetic stand guard refused; no application launched'}
   $command=$connection.CreateCommand();$command.CommandTimeout=10
   $command.CommandText="SELECT w.КодДокументаВРаботе FROM dbo.Документы d JOIN dbo.ДокументыВРаботе w ON w.КодДокумента=d.КодДокумента AND w.КодСотрудника=(SELECT КодСотрудника FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID()) AND w.КодПапкиДокументов IS NULL WHERE d.КодДокумента=125 AND d.НомерДокумента='DV-TEST-125'"
   $workId=$command.ExecuteScalar();$command.Dispose();if($null -eq $workId -or $workId -is [DBNull]){throw 'Existing fixture unavailable'};$script:row='Document.'+[int]$workId
  }finally{$connection.Dispose()}
 }
 Launch
 if(-not (Native).Zoomed){throw 'Default maximized lost'}
 Capture 'maximized-empty'
 Act 'select' $script:row
 if($env:DOCVIEW_B_WORKSPACE_SIGNATURES_ONLY -eq '1'){
  Wait {(Find 'Preview.Next').Current.IsEnabled -and $null -ne (Find 'Signatures.Panel')} 'existing SQL image and signatures admitted'
  Capture 'signatures-collapsed'
  (Find 'Signatures.Panel').GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
  Wait {$null -ne (Find 'Signatures.Rows') -and (Find 'Signatures.Reload').Current.IsEnabled} 'existing signature reads finished'
  Capture 'signatures-expanded'
  $root.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).SetWindowVisualState([Windows.Automation.WindowVisualState]::Normal)
  Wait {-not (Native).Zoomed} 'normal signature window'
  $root.GetCurrentPattern([Windows.Automation.TransformPattern]::Pattern).Resize(1032,530)
  Wait {[math]::Abs((Native).Width-1032) -lt 3} 'matched normal signature geometry'
  Capture 'signatures-normal-expanded'
  (Find 'Signatures.Panel').GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse()
  $checks.Add('existing-signatures-collapsed-expanded-read-only-no-signature-command-invoked')
 }elseif($env:DOCVIEW_B_WORKSPACE_BUSY_ONLY -eq '1'){
  Wait {(Find 'Preview.Status').Current.Name -match 'Загрузка|Подготовка|Ожидание'} 'held real render visible'
  Capture 'maximized-busy';if((Find 'Preview.Next').Current.IsEnabled){throw 'Busy next enabled'};$checks.Add('held-render-original-predicates-and-cancel-on-close')
 }elseif($env:DOCVIEW_B_WORKSPACE_MESSAGES_ONLY -eq '1'){
  Wait {(Find 'Preview.Next').Current.IsEnabled} 'real simulator image ready'
  Act 'invoke' 'Preview.Next';Wait {(Find 'Preview.Status').Current.Name -match 'Страница 2 из 3'} 'actual page two'
  foreach($placement in @(0,1,2)){Placement $placement;AssertViewer;Capture ('maximized-messages-'+$placement)}
  $root.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).SetWindowVisualState([Windows.Automation.WindowVisualState]::Normal)
  Wait {-not (Native).Zoomed} 'native normal state'
  $root.GetCurrentPattern([Windows.Automation.TransformPattern]::Pattern).Resize(720,430)
  Wait {[math]::Abs((Native).Width-720) -lt 3} 'native minimum dimensions'
  foreach($placement in @(0,1,2)){Placement $placement;AssertViewer;Capture ('minimum-messages-'+$placement)}
  $checks.Add('focused-six-message-placements-after-visual-only-column-correction')
 }else{
  Wait {(Find 'Preview.Next').Current.IsEnabled} 'real simulator image ready';Capture 'maximized-selected'
  Act 'invoke' 'Preview.Next';Wait {(Find 'Preview.Status').Current.Name -match 'Страница 2 из 3'} 'actual current page two'
  Capture 'maximized-page-two'
  foreach($placement in @(0,1,2)){Placement $placement;AssertViewer;Capture ('maximized-messages-'+$placement)}
  Menu 'Menu.View' 'Menu.ShowMessages';Wait {$item=Find 'Messages.List';$null -eq $item -or $item.Current.IsOffscreen} 'messages hidden'
  Capture 'maximized-messages-hidden'
  $root.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).SetWindowVisualState([Windows.Automation.WindowVisualState]::Normal)
  Wait {-not (Native).Zoomed} 'native normal state'
  $root.GetCurrentPattern([Windows.Automation.TransformPattern]::Pattern).Resize(1032,530)
  Wait {[math]::Abs((Native).Width-1032) -lt 3} 'native normal dimensions';AssertViewer;Capture 'normal-selected'
  $root.GetCurrentPattern([Windows.Automation.TransformPattern]::Pattern).Resize(720,430)
  Wait {[math]::Abs((Native).Width-720) -lt 3} 'native minimum dimensions';AssertViewer;Capture 'minimum-selected'
  Menu 'Menu.View' 'Menu.ShowMessages'
  foreach($placement in @(0,1,2)){Placement $placement;AssertViewer;Capture ('minimum-messages-'+$placement)}
  Menu 'Menu.View' 'Menu.ShowMessages';Act 'invoke' 'Preview.ShowThumbnails';AssertViewer;Capture 'minimum-thumbnails-hidden'
  Act 'invoke' 'Preview.ShowThumbnails'
  $root.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).SetWindowVisualState([Windows.Automation.WindowVisualState]::Maximized)
  Wait {(Native).Zoomed} 'native maximize restored';AssertViewer
  if((Find 'Preview.Status').Current.Name -notmatch 'Страница 2 из 3'){throw 'Resize lost current page'}
  Act 'invoke' 'Toolbar.NewWindow';Wait {$null -ne (Find 'Document.Window')} 'existing child viewer opened'
  $child=Find 'Document.Window';$childHandle=[long]$child.Current.NativeWindowHandle
  Wait {$button=Find 'Preview.Next' $child;$button -and $button.Current.IsEnabled} 'child image ready'
  Capture 'child-viewer' $childHandle $child;Act 'close' '' $childHandle;Wait {$null -eq (Find 'Document.Window')} 'owned child drained'
  Act 'focus' '';DesktopReady
  $before=Bounds 'Archive.Folders';$split=Bounds 'Layout.DocumentSplitter';$native=Native
  $x=[int]($split.Left+$split.Width/2-$native.Left);$y=[int]($split.Top+50-$native.Top)
  Step 'native representative document splitter drag'
  $null=& "$tools\Invoke-DocViewUi.ps1" -Action drag -ProcessId $process.Id -WindowHandle $handle -X $x -Y $y -EndX ($x+80) -EndY $y -TimeoutSeconds 8
  Wait {[math]::Abs((Bounds 'Archive.Folders').Width-$before.Width) -gt 20} 'native drag changed navigation width'
  Capture 'manual-profile-before-close';CloseOwned
  $saved=Get-Content -Raw -Encoding UTF8 $profile | ConvertFrom-Json
  if($saved.Layout.LeftFraction -le .26 -or $saved.Layout.MessagesVisible){throw 'Manual/hidden profile not saved'}
  Launch;$fraction=(Bounds 'Archive.Folders').Width/((Bounds 'Archive.Menu').Width-8)
  if([math]::Abs($fraction-$saved.Layout.LeftFraction) -gt .01){throw 'Manual fraction did not restore'}
  $restored=Get-Content -Raw -Encoding UTF8 $profile | ConvertFrom-Json
  foreach($property in @('LeftFraction','TreeHeight','ListMessageHeight','SideMessageWidth','BottomMessageHeight')){if([math]::Abs($restored.Layout.$property-$saved.Layout.$property) -gt 2){throw "Manual dimension lost: $property"}}
  Capture 'reopened-manual-profile';$checks.Add('native-drag-profile-reopen-retains-manual-dimensions')
  $checks.Add('page-two-retained-through-normal-minimum-maximize-three-message-positions-child-and-thumbnails')
 }
 CloseOwned
 Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$true;SourceSha=$source;TrackedCleanAtStart=$trackedClean;Checks=$checks;NativeExitCodes=$exits;FinishedUtc=[DateTime]::UtcNow.ToString('o');LegacyRuntimeMatched=$false;Scope=if($env:DOCVIEW_B_WORKSPACE_SIGNATURES_ONLY -eq '1'){'existing admitted synthetic SQL stand; signature expand/collapse only'}else{'normal application synthetic demo; no SQL or document writes'};ImagesRequireInspection=$true;ExecutableSha256=(Get-FileHash $exe -Algorithm SHA256).Hash;WpfDllSha256=(Get-FileHash (Join-Path (Split-Path $exe) 'DocView.Presentation.Wpf.dll') -Algorithm SHA256).Hash})
}catch{
 $failure=$_;if($process -and -not $process.HasExited -and $handle){try{Capture 'failure'}catch{}}
 Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$false;SourceSha=$source;FailureType=$failure.Exception.GetType().Name;Phase=$version;Checks=$checks;NativeExitCodes=$exits;LegacyRuntimeMatched=$false})
 throw $failure
}finally{
 Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'geometry.json') $geometry
 if($process){if(-not $process.HasExited){& taskkill.exe /PID $process.Id /T /F | Out-Null};$process.Dispose()}
}
