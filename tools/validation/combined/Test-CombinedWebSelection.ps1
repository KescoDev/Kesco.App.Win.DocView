<#
.SYNOPSIS
Validates actual CefSharp JavaScript selection through HTTP and private stdio on synthetic pages.
.DESCRIPTION
No production URLs or database writes. The independent GUI supervisor bounds every state.
Capabilities remain in memory only. A visible returned directory row, closed selector and normal
owner/BrowserHost shutdown are required; a rendered page alone does not constitute success.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ArtifactDirectory,[switch]$ScenarioWorker,
    [ValidateSet('http','embedded-stdio')][string]$Transport='embedded-stdio',
    [switch]$Fixture,[int]$Port)
$ErrorActionPreference='Stop'
$tools=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
if($Fixture){
    $listener=[Net.HttpListener]::new();$listener.Prefixes.Add('http://127.0.0.1:'+$Port+'/');$listener.Start()
    $html=@'
<!doctype html><html><meta charset="utf-8"><title>Synthetic DocView selector</title>
<body style="font:20px sans-serif;padding:32px;background:#eef4fc"><h1>Synthetic employee selection</h1>
<p id="status">Waiting for the captured desktop session</p>
<script>
let used=false;
window.addEventListener('message', async event => {
  const b=event.data;
  if(event.source!==window || event.origin!==location.origin || !b || b.type!=='docview-bootstrap' || used) return;
  used=true;
  document.getElementById('status').textContent='Bootstrap received; returning test employee via TRANSPORT';
  const deadline=Date.now()+45000;
  while(Date.now()<deadline) {
    if(await (await fetch('/can-submit')).text()==='ready') break;
    await new Promise(resolve=>setTimeout(resolve,200));
  }
  if(Date.now()>=deadline) { document.getElementById('status').textContent='Stand handshake expired'; return; }
  try {
    if('TRANSPORT'==='http') {
      const response=await fetch(b.callbackUrl+'/result',{method:'POST',headers:{'Content-Type':'application/json','X-DocView-Session':b.capability},body:JSON.stringify({version:1,kind:'employee',ids:[2]})});
      if(!response.ok) throw new Error('Selection rejected');
    } else {
      CefSharp.PostMessage(JSON.stringify({type:'docview-selection',version:1,messageId:crypto.randomUUID(),sessionId:b.sessionId,capability:b.capability,action:'result',kind:'employee',ids:[2]}));
    }
  } catch { document.getElementById('status').textContent='Selection failed'; }
});
</script></body></html>
'@
    $bytes=[Text.Encoding]::UTF8.GetBytes($html.Replace('TRANSPORT',$Transport))
    [IO.File]::WriteAllText((Join-Path $ArtifactDirectory 'fixture-ready'),'ready')
    try{
        # This dedicated helper has no UI thread and is bounded by its owning scenario tree.
        $context=$listener.GetContext();$context.Response.ContentType='text/html; charset=utf-8'
        $context.Response.ContentLength64=$bytes.Length;$context.Response.OutputStream.Write($bytes,0,$bytes.Length);$context.Response.Close()
        while($listener.IsListening){
            $context=$listener.GetContext()
            if($context.Request.Url.AbsolutePath -eq '/can-submit'){
                $reply=if(Test-Path -LiteralPath (Join-Path $ArtifactDirectory 'submit-ready')){'ready'}else{'pending'}
                $data=[Text.Encoding]::UTF8.GetBytes($reply);$context.Response.ContentType='text/plain';$context.Response.ContentLength64=$data.Length
                $context.Response.OutputStream.Write($data,0,$data.Length)
            }else{$context.Response.StatusCode=404}
            $context.Response.Close()
        }
    }finally{$listener.Close()}
    return
}
if(-not $ScenarioWorker){
    $previous=$env:DOCVIEW_COMBINED_SELECTION_TRANSPORT
    try{$env:DOCVIEW_COMBINED_SELECTION_TRANSPORT=$Transport;& "$tools\Invoke-DocViewUiScenario.ps1" -ScriptPath $PSCommandPath -ArtifactDirectory $ArtifactDirectory -TimeoutSeconds 180 -StepTimeoutSeconds 45}
    finally{$env:DOCVIEW_COMBINED_SELECTION_TRANSPORT=$previous}
    return
}
$Transport=$env:DOCVIEW_COMBINED_SELECTION_TRANSPORT
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
Add-Type -TypeDefinition @"
using System; using System.Collections.Generic; using System.Runtime.InteropServices;
public static class DocViewSelectionWindowProbe {
    private delegate bool Callback(IntPtr hwnd, IntPtr parameter);
    [DllImport("user32.dll")] private static extern bool EnumWindows(Callback callback, IntPtr parameter);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    public static IntPtr[] Owned(int pid) {
        var result = new List<IntPtr>();
        EnumWindows((hwnd, parameter) => { uint owner; GetWindowThreadProcessId(hwnd, out owner); if(owner==pid && IsWindowVisible(hwnd)) result.Add(hwnd); return true; }, IntPtr.Zero);
        return result.ToArray();
    }
}
"@
. "$tools\Write-DocViewUiScenarioState.ps1"
$null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
$script:version=0;$script:handle=0;$process=$null;$fixtureProcess=$null;$browserChildren=[Collections.Generic.List[Diagnostics.Process]]::new()
function Step([string]$Action){$script:version++;Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'state.json') ([pscustomobject]@{Version=$script:version;LastAction=$Action;ExpectedState=$Action;WindowHandle=$script:handle})}
function Wait([scriptblock]$Condition,[string]$Expected){Step $Expected;$watch=[Diagnostics.Stopwatch]::StartNew();do{if(& $Condition){return};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt 30);throw $Expected}
function Find($Scope,[string]$Id){$Scope.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))}
function FindOwnedWindow([string]$Id){
    foreach($hwnd in [DocViewSelectionWindowProbe]::Owned($process.Id)){
        $window=[Windows.Automation.AutomationElement]::FromHandle($hwnd)
        if($window.Current.AutomationId -eq $Id){return $window}
    }
    $element=Find $root $Id
    if($element -and -not $element.Current.IsOffscreen){return $element}
    $owned=[Windows.Automation.AutomationElement]::RootElement.FindAll([Windows.Automation.TreeScope]::Children,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$process.Id))
    foreach($window in $owned){
        if($window.Current.AutomationId -eq $Id -and -not $window.Current.IsOffscreen){return $window}
        $element=Find $window $Id;if($element -and -not $element.Current.IsOffscreen){return $element}
    }
    return $null
}
function Act([string]$Action,[string]$Id){Step ($Action+' '+$Id);$null=& "$tools\Invoke-DocViewUi.ps1" -Action $Action -ProcessId $process.Id -WindowHandle $handle -AutomationId $Id -TimeoutSeconds 20}
function FreePort{$socket=[Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback,0);try{$socket.Start();$socket.LocalEndpoint.Port}finally{$socket.Stop()}}
try{
    $port=FreePort;$callbackPort=FreePort;$origin='http://127.0.0.1:'+$port
    $fixtureInfo=[Diagnostics.ProcessStartInfo]::new('powershell.exe')
    $fixtureInfo.UseShellExecute=$false;$fixtureInfo.CreateNoWindow=$true
    $fixtureInfo.Arguments='-NoProfile -File "'+$PSCommandPath+'" -Fixture -Transport '+$Transport+' -Port '+$port+' -ArtifactDirectory "'+$ArtifactDirectory+'"'
    $fixtureProcess=[Diagnostics.Process]::Start($fixtureInfo)
    Wait {Test-Path -LiteralPath (Join-Path $ArtifactDirectory 'fixture-ready')} 'owned synthetic web fixture listening'
    $exe=[IO.Path]::GetFullPath((Join-Path $tools '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'))
    $info=[Diagnostics.ProcessStartInfo]::new($exe,'--demo');$info.UseShellExecute=$false
    $info.EnvironmentVariables['DOCVIEW_WEB_ALLOWED_ORIGINS']=$origin
    $info.EnvironmentVariables['DOCVIEW_WEB_EMPLOYEE_SELECTOR']=$origin+'/selector'
    $info.EnvironmentVariables['DOCVIEW_WEB_SELECTION_PORT']=[string]$callbackPort
    $info.EnvironmentVariables['DOCVIEW_LOG_DIRECTORY']=Join-Path $ArtifactDirectory 'logs'
    $info.EnvironmentVariables['DOCVIEW_ENVIRONMENT']='Development'
    $process=[Diagnostics.Process]::Start($info);$null=$process.Handle
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'owned-process.json') ([pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks})
    Wait {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'main window ready'
    $script:handle=[long]$process.MainWindowHandle;$main=$handle;$root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$main)
    Wait {$script:button=Find $root 'Archive.SearchFound';$button -and $button.Current.IsEnabled} 'search ready'
    Act 'invoke' 'Archive.SearchFound'
    Wait {$script:dialog=Find $root 'Found.Window';$dialog -and -not $dialog.Current.IsOffscreen} 'criteria window ready'
    $script:handle=[long]$dialog.Current.NativeWindowHandle
    Act 'select' 'Found.Category.0'
    Wait {$script:condition=Find $dialog 'Found.Option.Document.ChangedBy';$null -ne $condition} 'employee condition ready'
    Step 'open employee editor';$condition.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle()
    Wait {$script:employees=Find $root 'Found.Employees.Window';$null -ne $employees} 'employee editor opened'
    $script:handle=[long]$employees.Current.NativeWindowHandle;Act 'invoke' 'Found.Employees.BrowseFirst'
    Wait {$script:selector=FindOwnedWindow 'WebSelection.Window';$null -ne $selector} 'actual Chromium selector opened'
    Wait {(Find $selector 'WebSelection.Status').Current.Name -like '*Выберите*'} 'actual page loaded before callback'
    foreach($row in @(Get-CimInstance Win32_Process -Filter ('ParentProcessId='+$process.Id))){
        if($row.Name -eq 'DocView.Browser.Host.exe'){$child=[Diagnostics.Process]::GetProcessById([int]$row.ProcessId);$null=$child.Handle;$browserChildren.Add($child)}
    }
    if($browserChildren.Count -ne 1){throw 'Expected actual owned BrowserHost.'}
    Step 'capture rendered selector';$null=& "$tools\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle ([long]$selector.Current.NativeWindowHandle) -OutputPath (Join-Path $ArtifactDirectory 'selector.png') -TimeoutSeconds 5
    [IO.File]::WriteAllText((Join-Path $ArtifactDirectory 'submit-ready'),'ready')
    Wait {($null -eq (FindOwnedWindow 'WebSelection.Window')) -and (Find $employees 'Found.Employees.First').FindAll([Windows.Automation.TreeScope]::Children,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::ListItem)).Count -eq 1} 'validated JS selection returned exactly one employee and closed selector'
    $entry=(Find $employees 'Found.Employees.First').FindFirst([Windows.Automation.TreeScope]::Children,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::ListItem))
    Wait {$entry.Current.Name -like '*Тестовый получатель*' -or @($entry.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::Text))|Where-Object {$_.Current.Name -eq 'Тестовый получатель'}).Count -eq 1} 'returned ID resolved by desktop synthetic directory'
    Step 'capture returned selection';$null=& "$tools\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory 'returned.png') -TimeoutSeconds 5
    Act 'invoke' 'Found.Employees.Cancel';$script:handle=[long]$dialog.Current.NativeWindowHandle;Act 'invoke' 'Found.Close'
    $script:handle=$main;Step 'normal owner shutdown';$null=& "$tools\Invoke-DocViewUi.ps1" -Action close -ProcessId $process.Id -WindowHandle $main
    if(-not $process.WaitForExit(20000) -or $process.ExitCode -ne 0){throw 'Owner did not exit normally.'}
    foreach($child in $browserChildren){if(-not $child.WaitForExit(5000)){throw 'BrowserHost survived selection owner.'}}
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$true;Transport=$Transport;Checks=@('actual-cef-rendering','javascript-bootstrap','validated-selection-return','selector-close','browser-host-exit','normal-owner-exit')})
}catch{
    if($process -and -not $process.HasExited -and $handle){
        try{$null=& "$tools\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory 'selection-failure.png') -TimeoutSeconds 5}catch{}
    }
    throw
}finally{
    foreach($child in $browserChildren){$child.Dispose()}
    if($process){if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)};$process.Dispose()}
    if($fixtureProcess){if(-not $fixtureProcess.HasExited){$fixtureProcess.Kill();$null=$fixtureProcess.WaitForExit(5000)};$fixtureProcess.Dispose()}
}
