<#
.SYNOPSIS
Measures one owned workspace's native and UIA resize states; diagnostic evidence is not acceptance.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ArtifactDirectory,[switch]$ScenarioWorker)
$ErrorActionPreference='Stop'
$tools=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
if(-not $ScenarioWorker){ & "$tools\Invoke-DocViewUiScenario.ps1" -ScriptPath $PSCommandPath -ArtifactDirectory $ArtifactDirectory -TimeoutSeconds 180 -StepTimeoutSeconds 35; return }
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
. "$tools\Write-DocViewUiScenarioState.ps1"
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class WorkspaceMeasureNative {
 [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left,Top,Right,Bottom; }
 [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd,out Rect rect);
 [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr hwnd,out Rect rect);
 [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr hwnd);
 [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr hwnd,int index);
 [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint process);
 [DllImport("user32.dll")] public static extern IntPtr SendMessageTimeout(IntPtr hwnd,uint message,IntPtr wparam,IntPtr lparam,uint flags,uint timeout,out IntPtr result);
}
'@
$null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
$profile=Join-Path $ArtifactDirectory 'display.json'
$exe=[IO.Path]::GetFullPath((Join-Path $tools '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'))
$process=$null; $handle=0; $version=0; $snapshots=[Collections.Generic.List[object]]::new()
function Step([string]$name){$script:version++; Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'state.json') ([pscustomobject]@{Version=$version;LastAction=$name;ExpectedState=$name;WindowHandle=$handle});Write-Host $name}
function Find([string]$id){$root.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$id))}
function Wait([scriptblock]$predicate,[string]$name){Step $name;$watch=[Diagnostics.Stopwatch]::StartNew();do{if(& $predicate){return $true};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt 20);return $false}
function Native {
 $pidOwner=[uint32]0;$null=[WorkspaceMeasureNative]::GetWindowThreadProcessId([IntPtr]$handle,[ref]$pidOwner)
 if($pidOwner -ne $process.Id){throw 'Native measurement owner changed'}
 $bounds=[WorkspaceMeasureNative+Rect]::new();$client=[WorkspaceMeasureNative+Rect]::new()
 if(-not [WorkspaceMeasureNative]::GetWindowRect([IntPtr]$handle,[ref]$bounds) -or -not [WorkspaceMeasureNative]::GetClientRect([IntPtr]$handle,[ref]$client)){throw 'Cannot measure owned window'}
 [pscustomobject]@{Width=$bounds.Right-$bounds.Left;Height=$bounds.Bottom-$bounds.Top;ClientWidth=$client.Right-$client.Left;ClientHeight=$client.Bottom-$client.Top;Zoomed=[WorkspaceMeasureNative]::IsZoomed([IntPtr]$handle);Style=[WorkspaceMeasureNative]::GetWindowLong([IntPtr]$handle,-16);UiaState=[string]$root.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).Current.WindowVisualState}
}
function Capture([string]$name){Step $name;$snapshots.Add([pscustomobject]@{Checkpoint=$name;Native=Native});$null=& "$tools\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory ($name+'.png')) -TimeoutSeconds 8}
try {
 Step 'launch owned diagnostic workspace'
 $start=[Diagnostics.ProcessStartInfo]::new($exe);$start.UseShellExecute=$false;$start.Arguments='--demo --demo-display-profile "'+$profile+'" --log-directory "'+(Join-Path $ArtifactDirectory 'logs')+'"'
 $process=[Diagnostics.Process]::Start($start);$null=$process.Handle
 Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'owned-process.json') ([pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks})
 if(-not (Wait {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'owned HWND')){throw 'No owned window'}
 $handle=[long]$process.MainWindowHandle;$root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$handle)
 if(-not (Wait {$button=Find 'Archive.Refresh';$button -and $button.Current.IsEnabled} 'workspace initialization completed')){throw 'Workspace not ready'}
 Capture '01-maximized-start'
 Step 'request normal UIA window state'
 $root.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).SetWindowVisualState([Windows.Automation.WindowVisualState]::Normal)
 if(-not (Wait { -not (Native).Zoomed } 'native restored state')){throw 'Cannot restore owned window'}
 Step 'UIA resize to normal size'
 $root.GetCurrentPattern([Windows.Automation.TransformPattern]::Pattern).Resize(1032,530)
 if(-not (Wait {[math]::Abs((Native).Width-1032) -lt 3} 'native normal geometry')){throw 'Normal resize did not apply'}
 Capture '02-normal'
 Step 'UIA resize to minimum size'
 $root.GetCurrentPattern([Windows.Automation.TransformPattern]::Pattern).Resize(720,430)
 if(-not (Wait {[math]::Abs((Native).Width-720) -lt 3} 'native minimum geometry')){throw 'Minimum resize did not apply'}
 Capture '03-minimum'
 Step 'request repeated UIA maximize'
 $root.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).SetWindowVisualState([Windows.Automation.WindowVisualState]::Maximized)
 $uiaMaximized=Wait { $state=Native;$state.Zoomed -and $state.Width -gt 1032 } 'observe repeated maximize'
 Capture '04-after-uia-maximize'
 $nativeMaximized=$null
 if(-not $uiaMaximized){
  # Separate diagnostic fallback, never a replacement PASS for the original UIA request/assertion.
  Step 'diagnostic owned native SC_MAXIMIZE'
  $null=Native;$reply=[IntPtr]::Zero
  if([WorkspaceMeasureNative]::SendMessageTimeout([IntPtr]$handle,0x0112,[IntPtr]0xF030,[IntPtr]::Zero,2,1000,[ref]$reply) -eq [IntPtr]::Zero){throw 'Native maximize request failed'}
  $nativeMaximized=Wait {$state=Native;$state.Zoomed -and $state.Width -gt 1032} 'observe native diagnostic maximize'
  Capture '05-after-native-maximize'
 }
 Step 'close owned measurement window'
 $null=& "$tools\Invoke-DocViewUi.ps1" -Action close -ProcessId $process.Id -WindowHandle $handle -TimeoutSeconds 8
 if(-not $process.WaitForExit(15000) -or $process.ExitCode -ne 0){throw 'Measurement window failed normal exit'}
 Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'measurement.json') ([pscustomobject]@{DiagnosticOnly=$true;UiaRepeatedMaximize=$uiaMaximized;SeparateNativeMaximize=$nativeMaximized;Snapshots=$snapshots;NativeExitCode=$process.ExitCode})
 Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$true;DiagnosticOnly=$true;NativeExitCode=$process.ExitCode;Checks=@('measurement completed; original UIA outcome in separate measurement.json')})
} finally {if($process){if(-not $process.HasExited){& taskkill.exe /PID $process.Id /T /F | Out-Null};$process.Dispose()}}
