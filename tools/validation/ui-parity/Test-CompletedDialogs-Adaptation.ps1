<#
.SYNOPSIS
Runs the finite B-UI-05 completed-dialog fixture against real assigned Views and public ports.
.DESCRIPTION
HOST_SYNTHETIC, no SQL or production settings. Paired source roots are explicit and
geometry/native DPI are measured; this is not normal application or legacy runtime parity.
The unchanged independent supervisor owns the worker/probe tree. Only its child is cleaned up.
Denies a conflicting DocView/fixture runner before starting and checks occupancy around each action.
Builds a private host under ignored checkout bin; artifacts must use a fresh TEMP directory.
B04-R1: each acquire has a fresh fail-closed inventory; final reuse requires probe,
worker and known descendant exits, not just the shared supervisor return.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ArtifactDirectory,[string]$SourceRepository,[string]$BinaryDirectory,[ValidateSet('before','after')][string]$Mode='after',[switch]$ScenarioWorker)
$ErrorActionPreference='Stop'
$WarningPreference='SilentlyContinue' # Supervisor failure receipt is retained; no console-color API after own detach.
$tools=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$repository=[IO.Path]::GetFullPath((Join-Path $tools '..'))
. "$PSScriptRoot\CompletedDialogStandGuard.ps1"
# Only this process's own launch console is detached and cleaned up, before admission.
# Do not exempt consoles from ownership checks: their actual exit is verified instead.
Add-Type -TypeDefinition 'using System.Runtime.InteropServices; public static class AdaptationOwnConsole { [DllImport("kernel32.dll")] public static extern bool FreeConsole(); }'
$consoleChildren=@(Get-CimInstance Win32_Process -Filter ('ParentProcessId='+$PID) -Property ProcessId,ParentProcessId,Name,SessionId,CreationDate -OperationTimeoutSec 5 -ErrorAction Stop | Where-Object {$_.Name -eq 'conhost.exe'})
$null=[AdaptationOwnConsole]::FreeConsole()
foreach($console in $consoleChildren){
 $fresh=Get-CimInstance Win32_Process -Filter ('ProcessId='+$console.ProcessId) -Property ProcessId,ParentProcessId,Name,SessionId,CreationDate -OperationTimeoutSec 5 -ErrorAction Stop
 if(-not $fresh){continue}
 if($null -eq $console.CreationDate -or $fresh.Name -ne 'conhost.exe' -or $fresh.ParentProcessId -ne $PID -or $fresh.SessionId -ne $console.SessionId -or $fresh.CreationDate.ToUniversalTime().Ticks -ne $console.CreationDate.ToUniversalTime().Ticks){throw 'OWN_CONSOLE_IDENTITY_CHANGED'}
 $ownConsole=[Diagnostics.Process]::GetProcessById([int]$console.ProcessId)
 try{if(-not $ownConsole.HasExited){$ownConsole.Kill()};if(-not $ownConsole.WaitForExit(5000) -or -not $ownConsole.HasExited){throw 'OWN_CONSOLE_EXIT_UNCONFIRMED'}}finally{$ownConsole.Dispose()}
}
function Get-AdaptationReadableSnapshot {
 $timer=[Diagnostics.Stopwatch]::StartNew()
 do {
  try {return Get-CompletedDialogStandSnapshot}
  catch {
   if($_.Exception.Message -ne 'STAND_INVENTORY_UNREADABLE'){throw}
   $first=$ArtifactDirectory+'.first-inventory-wait.json'
   if(-not (Test-Path -LiteralPath $first)){
    $null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
    Save-CompletedDialogGuardJson $first ([pscustomobject]@{Category=$_.Exception.Data['Category'];ProcessId=$_.Exception.Data['ProcessId'];Utc=[DateTime]::UtcNow.ToString('o');ActionStarted=$false})
   }
   if($timer.Elapsed.TotalSeconds -ge 20){throw}
   Start-Sleep -Milliseconds 200
  }
 }while($true)
}
if(-not $ScenarioWorker){
 $previous=$env:DOCVIEW_B_UI04_SOURCE_REPOSITORY; $previousBinary=$env:DOCVIEW_B_UI04_BINARY_DIRECTORY; $previousMode=$env:DOCVIEW_B_UI04_MODE; $previousLeaseOwner=$env:DOCVIEW_B_UI04_LEASE_OWNER_ID; $lease=$null
 $context=[pscustomobject]@{Held=$false;AcquireKind='Normal';Preflight=$null;CaseStarted=$false;CaseSucceeded=$false}
 $finalFailure=$null
 if((Test-Path -LiteralPath $ArtifactDirectory) -and @(Get-ChildItem -LiteralPath $ArtifactDirectory -Force).Count){throw 'Use fresh empty artifacts'}
 try{
  if(-not $SourceRepository){$SourceRepository=$repository}
  $env:DOCVIEW_B_UI04_SOURCE_REPOSITORY=[IO.Path]::GetFullPath($SourceRepository); $env:DOCVIEW_B_UI04_BINARY_DIRECTORY=$BinaryDirectory
  $env:DOCVIEW_B_UI04_MODE=$Mode
  $env:DOCVIEW_B_UI04_LEASE_OWNER_ID=[string]$PID
  $created=$false; $lease=[Threading.Mutex]::new($false,('Local\DocView.Run.'+[guid]::NewGuid().ToString('N')),[ref]$created)
  if($created){$context.AcquireKind='New'}
  Enter-CompletedDialogStandLease $lease $context { Get-AdaptationReadableSnapshot }
  # No GUI or fixture has started before the post-acquire proof. Busy lease/stand
  # returns a denial; the agent can continue source work without holding a UI.
  $context.CaseStarted=$true
  $caseResult=& "$tools\Invoke-DocViewUiScenario.ps1" -ScriptPath $PSCommandPath -ArtifactDirectory $ArtifactDirectory -TimeoutSeconds 720 -StepTimeoutSeconds 90
  if($caseResult.Success -ne $true){throw 'CASE_NOT_SUCCESSFUL'}
  $context.CaseSucceeded=$true
  $caseResult
 }catch{
  $null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
  Save-CompletedDialogGuardJson (Join-Path $ArtifactDirectory 'first-failure.json') ([pscustomobject]@{Stage=if($context.CaseStarted){'scenario'}else{'acquire-preflight'};FailureType=$_.Exception.GetType().Name;CaseStarted=$context.CaseStarted;AcquireKind=$context.AcquireKind;ObservedUtc=[DateTime]::UtcNow.ToString('o')})
  throw
 }finally{
  if($context.Held){
   try{
    $null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
    Save-CompletedDialogGuardJson (Join-Path $ArtifactDirectory 'stand-preflight.json') ([pscustomobject]@{AcquireKind=$context.AcquireKind;Proof=$context.Preflight})
    $proof=Get-CompletedDialogReleaseProof (Join-Path $ArtifactDirectory 'known-owned-processes.json') $context { Get-AdaptationReadableSnapshot }
    Save-CompletedDialogGuardJson (Join-Path $ArtifactDirectory 'stand-final-inventory.json') $proof
    if(-not $proof.Reusable){$finalFailure='STAND_NOT_REUSABLE'}
   }catch{
    $finalFailure='FINAL_INVENTORY_OR_OWNERSHIP_UNREADABLE'
    $proof=[pscustomobject]@{Readable=$false;Reusable=$false;Success=$false;Reason=$finalFailure}
    Save-CompletedDialogGuardJson (Join-Path $ArtifactDirectory 'stand-final-inventory.json') $proof
   }finally{
    $lease.ReleaseMutex()
    Save-CompletedDialogGuardJson (Join-Path $ArtifactDirectory 'lease-release.json') ([pscustomobject]@{Lease='Local\DocView.AgentAB.StandLease';MutexReturned=$true;Success=$proof.Success;ReusableStand=$proof.Reusable;AcquireKind=$context.AcquireKind;ReleasedUtc=[DateTime]::UtcNow.ToString('o')})
   }
  }
  if($lease){$lease.Dispose()};$env:DOCVIEW_B_UI04_SOURCE_REPOSITORY=$previous;$env:DOCVIEW_B_UI04_BINARY_DIRECTORY=$previousBinary;$env:DOCVIEW_B_UI04_MODE=$previousMode;$env:DOCVIEW_B_UI04_LEASE_OWNER_ID=$previousLeaseOwner
  if($finalFailure){throw $finalFailure}
 }
 return
}
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
. "$tools\Write-DocViewUiScenarioState.ps1"
$sourceRepository=$env:DOCVIEW_B_UI04_SOURCE_REPOSITORY
$appFolder=Join-Path $sourceRepository 'src\DocView.Presentation.Wpf\bin\Release\net10.0-windows'
if($env:DOCVIEW_B_UI04_BINARY_DIRECTORY){$appFolder=$env:DOCVIEW_B_UI04_BINARY_DIRECTORY}
$source=Join-Path $PSScriptRoot 'DialogAdaptationGuiProbe.cs'
$script:version=0;$script:handle=0;$process=$null
$ledgerPath=Join-Path $ArtifactDirectory 'known-owned-processes.json'
$script:known=@(Get-CompletedDialogOwnIdentity $PID 'scenario-worker')
$leaseOwner=Get-CompletedDialogOwnIdentity ([int]$env:DOCVIEW_B_UI04_LEASE_OWNER_ID) 'lease-owner'
if($script:known[0].ParentId -ne $leaseOwner.Id){throw 'LEASE_OWNER_NOT_PARENT'}
$script:known+=$leaseOwner
Save-CompletedDialogGuardJson $ledgerPath ([pscustomobject]@{Version=1;Known=$script:known})
function Observe-OwnedProcesses{
 $timer=[Diagnostics.Stopwatch]::StartNew()
 do {
  try {$script:known=Update-CompletedDialogKnownProcesses $ledgerPath $script:known;return}
  catch {
   if($_.Exception.Message -ne 'STAND_INVENTORY_UNREADABLE'){throw}
   $first=$ArtifactDirectory+'.first-inventory-wait.json'
   if(-not (Test-Path -LiteralPath $first)){Save-CompletedDialogGuardJson $first ([pscustomobject]@{Category=$_.Exception.Data['Category'];ProcessId=$_.Exception.Data['ProcessId'];Utc=[DateTime]::UtcNow.ToString('o');ActionStarted=$false})}
   if($timer.Elapsed.TotalSeconds -ge 20){throw}
   Start-Sleep -Milliseconds 200
  }
 }while($true)
}
function Read-OwnedGit([string]$Arguments){
 $start=[Diagnostics.ProcessStartInfo]::new((Get-Command git.exe).Source,$Arguments)
 $start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
 $query=[Diagnostics.Process]::Start($start);$null=$query.Handle
 $output=$query.StandardOutput.ReadToEndAsync();$errorOutput=$query.StandardError.ReadToEndAsync()
 try{if(-not $query.WaitForExit(10000)){throw 'OWN_GIT_READ_DEADLINE'};if(-not $query.HasExited -or $query.ExitCode -ne 0){throw 'OWN_GIT_READ_FAILED'};return $output.GetAwaiter().GetResult()}
 finally{if(-not $query.HasExited){$query.Kill();if(-not $query.WaitForExit(5000)){throw 'OWN_GIT_EXIT_UNCONFIRMED'}};$query.Dispose()}
}
function Step([string]$Action){$script:version++;Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'state.json') ([pscustomobject]@{Version=$script:version;LastAction=$Action;ExpectedState=$Action;WindowHandle=$handle})}
function Wait([scriptblock]$Condition,[string]$Label){Step $Label;$watch=[Diagnostics.Stopwatch]::StartNew();do{if(& $Condition){return};if($process -and $process.HasExited){throw 'Probe exited before expected state; see private probe-result.json'};Start-Sleep -Milliseconds 50}while($watch.Elapsed.TotalSeconds -lt 25);throw $Label}
function Driver([string]$Action,[string]$Id='', [string]$Key='', [string]$Output='', [long]$Window=$handle,[int]$X=0,[int]$Y=0){
 Observe-OwnedProcesses
 $stand=Get-CompletedDialogStandProof (Get-AdaptationReadableSnapshot) $script:known @($PID,$process.Id,$leaseOwner.Id)
 if(-not $stand.Reusable){throw 'GUI_DRIVER_OR_DESCENDANT_CONFLICT'}
 Step "$Action $Id $Key";$arguments=@{Action=$Action;ProcessId=$process.Id;WindowHandle=$Window;TimeoutSeconds=8}
 if($Id){$arguments.AutomationId=$Id};if($Key){$arguments.Key=$Key};if($Output){$arguments.OutputPath=$Output}; if($Action -eq 'move'){$arguments.X=$X;$arguments.Y=$Y}
 $null=& "$tools\Invoke-DocViewUi.ps1" @arguments
 Observe-OwnedProcesses
 $stand=Get-CompletedDialogStandProof (Get-AdaptationReadableSnapshot) $script:known @($PID,$process.Id,$leaseOwner.Id)
 if(-not $stand.Reusable){throw 'GUI_DRIVER_DID_NOT_EXIT_OR_STAND_CONFLICT'}
}
try{
 Step 'compile finite B-UI-05 completed dialogs host from existing Release DLLs'
 # Keep generated apphost paths below Windows MAX_PATH even for a nested reference worktree.
 $buildFolder=Join-Path $repository ('src\DocView.Presentation.Wpf\bin\MetadataHosts\'+[guid]::NewGuid().ToString('N').Substring(0,12))
 $null=New-Item -ItemType Directory -Path $buildFolder -Force
 Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'probe-build-location.json') ([pscustomobject]@{Path=$buildFolder;IgnoredBuildOnly=$true})
 $references=foreach($dll in Get-ChildItem -LiteralPath $appFolder -Filter '*.dll' | Where-Object {$_.Name -like 'DocView.*' -or $_.Name -like 'Microsoft.Extensions.*'}){
  '<Reference Include="'+[Security.SecurityElement]::Escape($dll.BaseName)+'"><HintPath>'+[Security.SecurityElement]::Escape($dll.FullName)+'</HintPath></Reference>'
 }
 $project='<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>WinExe</OutputType><TargetFramework>net10.0-windows</TargetFramework><UseWPF>true</UseWPF><UseSharedCompilation>false</UseSharedCompilation><StartupObject>DialogAdaptationGuiProbe</StartupObject><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><AssemblyName>DocView.CompletedDialogProbe</AssemblyName></PropertyGroup><ItemGroup>'+
 ($references -join '')+'<Compile Include="'+[Security.SecurityElement]::Escape((Join-Path $PSScriptRoot 'DialogAdaptationLayoutProbe.cs'))+'" /><Compile Include="'+[Security.SecurityElement]::Escape($source)+'" /></ItemGroup></Project>'
 $projectPath=Join-Path $buildFolder 'probe.csproj';[IO.File]::WriteAllText($projectPath,$project)
 $compileStart=[Diagnostics.ProcessStartInfo]::new((Get-Command dotnet.exe).Source,('build "'+$projectPath+'" -c Release --nologo -v minimal --disable-build-servers'))
 $compileStart.UseShellExecute=$false;$compileStart.CreateNoWindow=$true;$compileStart.RedirectStandardOutput=$true;$compileStart.RedirectStandardError=$true
 $compiler=[Diagnostics.Process]::Start($compileStart);$null=$compiler.Handle
 $script:known+=Get-CompletedDialogOwnIdentity $compiler.Id 'compiler'
 Save-CompletedDialogGuardJson $ledgerPath ([pscustomobject]@{Version=1;Known=$script:known})
 $compileOut=$compiler.StandardOutput.ReadToEndAsync();$compileErr=$compiler.StandardError.ReadToEndAsync()
 try{
  if(-not $compiler.WaitForExit(180000)){throw 'OWN_COMPILER_DEADLINE'}
  [IO.File]::WriteAllText((Join-Path $ArtifactDirectory 'probe-build.log'),$compileOut.GetAwaiter().GetResult())
  [IO.File]::WriteAllText((Join-Path $ArtifactDirectory 'probe-build.stderr.log'),$compileErr.GetAwaiter().GetResult())
  if(-not $compiler.HasExited -or $compiler.ExitCode -ne 0){throw 'OWN_COMPILER_FAILED'}
 }finally{if(-not $compiler.HasExited){$compiler.Kill();if(-not $compiler.WaitForExit(5000)){throw 'OWN_COMPILER_EXIT_UNCONFIRMED'}};$compiler.Dispose()}
 $exe=Join-Path $buildFolder 'bin\Release\net10.0-windows\DocView.CompletedDialogProbe.exe'
 Step 'launch owned synthetic viewer edge host'
 $start=[Diagnostics.ProcessStartInfo]::new($exe,'"'+$ArtifactDirectory+'" '+$env:DOCVIEW_B_UI04_MODE);$start.UseShellExecute=$false;$start.CreateNoWindow=$true
 $start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
 $process=[Diagnostics.Process]::Start($start);$null=$process.Handle;$stdout=$process.StandardOutput.ReadToEndAsync();$stderr=$process.StandardError.ReadToEndAsync()
 $identity=[pscustomobject]@{Id=$process.Id;SessionId=$process.SessionId;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks;Host='HOST_SYNTHETIC; not normal application'}
 Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'probe-owned-process.json') $identity
 $script:known+=Get-CompletedDialogOwnIdentity $process.Id 'probe'
 Observe-OwnedProcesses
 Wait {Test-Path -LiteralPath (Join-Path $ArtifactDirectory 'phase-plan.json')} 'finite phase plan created'
 $plan=Get-Content -LiteralPath (Join-Path $ArtifactDirectory 'phase-plan.json') -Raw -Encoding UTF8 | ConvertFrom-Json
 $phases=[Collections.Generic.List[object]]::new()
 foreach($phase in $plan){
  $prepare=Join-Path $ArtifactDirectory ($phase+'.prepare');Wait {Test-Path -LiteralPath $prepare} "$phase preparation observed"; $pre=Get-Content -Raw -Encoding UTF8 (Join-Path $ArtifactDirectory ($phase+'.prepare.json'))|ConvertFrom-Json; $script:handle=[long]$pre.WindowHandle; if($pre.MenuId){Driver 'key' '' 'SHIFT+F10'}; if($pre.PrepareKey){Driver 'key' $pre.PrepareId $pre.PrepareKey}
  if($pre.Hover){Driver 'move' -X $pre.HoverX -Y $pre.HoverY}
  for($tabIndex=0;$tabIndex -lt $pre.TabIds.Count;$tabIndex++){
   $tabKey=if($tabIndex -lt 2){'TAB'}else{'SHIFT+TAB'}
   $tabStart=if($tabIndex -eq 0){'Found.SaveAs.Name'}else{''}
   Driver 'key' $tabStart $tabKey
   [IO.File]::WriteAllText((Join-Path $ArtifactDirectory ($phase+'.focus'+$tabIndex)),'native key delivered')
   Wait {Test-Path -LiteralPath (Join-Path $ArtifactDirectory ($phase+'.focus-ack'+$tabIndex))} 'actual native Tab focus asserted'
  }
  [IO.File]::WriteAllText((Join-Path $ArtifactDirectory ($phase+'.prepared')),'native preparation complete')
  $ready=Join-Path $ArtifactDirectory ($phase+'.ready');Wait {Test-Path -LiteralPath $ready} "$phase state observed"
  $state=Get-Content -LiteralPath (Join-Path $ArtifactDirectory ($phase+'.json')) -Raw -Encoding UTF8 | ConvertFrom-Json
  $script:handle=[long]$state.WindowHandle;$phases.Add($state)
  # Tooltips retain their ordinary display deadline; capture the transient HWND first.
  foreach($popup in $state.PopupHandles){Driver 'screenshot' '' '' (Join-Path $ArtifactDirectory ($phase+'-popup.png')) ([long]$popup)}
  Driver 'screenshot' '' '' (Join-Path $ArtifactDirectory ($phase+'.png'))
  Driver 'move' -X 20 -Y 10 # Dismiss an observed or late hover before the native owner close.
  if($state.DismissPopup){Driver 'key' '' 'ESC'}
  if($state.CloseId -eq 'ESCAPE'){Driver 'key' '' 'ESC'}elseif($state.CloseId -eq 'NATIVE_OWNER'){Driver 'close'}elseif($state.CloseId){Driver 'invoke' $state.CloseId}
  [IO.File]::WriteAllText((Join-Path $ArtifactDirectory ($phase+'.release')),'synthetic phase complete')
 }
 Step 'host exits after owned view/model drain'
 if(-not $process.WaitForExit(10000) -or $process.ExitCode -ne 0){throw 'Probe failed to exit normally'}
 $result=Get-Content -LiteralPath (Join-Path $ArtifactDirectory 'probe-result.json') -Raw -Encoding UTF8 | ConvertFrom-Json
 if(-not $result.Success){throw 'Probe assertions failed'}
 $files=@('DocView.Presentation.Wpf.exe','DocView.Presentation.Wpf.dll','DocView.Presentation.Core.dll','DocView.Application.dll','DocView.Simulation.dll')
 $fingerprints=foreach($file in $files){[pscustomobject]@{File=$file;Sha256=(Get-FileHash -LiteralPath (Join-Path $appFolder $file) -Algorithm SHA256).Hash}}
 Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{
  Success=$true;SourceSha=(Read-OwnedGit ('-C "'+$sourceRepository+'" rev-parse HEAD')).Trim();TrackedSourceClean=[string]::IsNullOrWhiteSpace((Read-OwnedGit ('-C "'+$sourceRepository+'" status --porcelain --untracked-files=no')));
  BinaryFingerprints=$fingerprints;ProbeSourceSha256=(Get-FileHash -LiteralPath $source).Hash;FixtureSourceSha256=(Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'DialogAdaptationLayoutProbe.cs')).Hash;ScriptSha256=(Get-FileHash -LiteralPath $PSCommandPath).Hash;
  ProbeBinarySha256=(Get-FileHash -LiteralPath $exe).Hash;ProbeAssemblySha256=(Get-FileHash -LiteralPath ([IO.Path]::ChangeExtension($exe,'.dll'))).Hash;Owner=$identity;FinishedUtc=[DateTime]::UtcNow.ToString('o');NativeExitCode=$process.ExitCode;NormalExit=$true;OwnedCleanup='views closed; models disposed; host exited';
  Phases=$phases;NativeTabOrder=@($phases|Where-Object {$_.NativeTabOrder.Count -gt 0}|ForEach-Object {$_.NativeTabOrder});
  Fixture='HOST_SYNTHETIC real views/public ports; no SQL';MatchedLegacyRuntime=$false;VisualInspection='pending';Writes=$result.Writes;Lease='Local\DocView.AgentAB.StandLease';BinarySnapshotOverride=[bool]$env:DOCVIEW_B_UI04_BINARY_DIRECTORY;
  BinarySnapshotSource=if(Test-Path -LiteralPath (Join-Path $appFolder 'capture-source.json')){Get-Content -Raw (Join-Path $appFolder 'capture-source.json')|ConvertFrom-Json}else{$null}
 })
}catch{
 Save-CompletedDialogGuardJson (Join-Path $ArtifactDirectory 'first-worker-failure.json') ([pscustomobject]@{Type=$_.Exception.GetType().Name;Code=$_.Exception.Message;Utc=[DateTime]::UtcNow.ToString('o')})
 throw
}finally{
 if($process){if(-not $process.HasExited){& taskkill.exe /PID $process.Id /T /F > $null;$null=$process.WaitForExit(5000)}
  if(-not $process.HasExited){throw 'OWN_PROBE_EXIT_NOT_CONFIRMED'}
  [IO.File]::WriteAllText((Join-Path $ArtifactDirectory 'probe.stdout.log'),$stdout.GetAwaiter().GetResult());[IO.File]::WriteAllText((Join-Path $ArtifactDirectory 'probe.stderr.log'),$stderr.GetAwaiter().GetResult());$process.Dispose()}
 Observe-OwnedProcesses
 $workerProof=Get-CompletedDialogStandProof (Get-AdaptationReadableSnapshot) $script:known @($PID,$leaseOwner.Id)
 Save-CompletedDialogGuardJson (Join-Path $ArtifactDirectory 'worker-own-exit-proof.json') $workerProof
 if(-not $workerProof.Reusable){throw 'OWN_DESCENDANTS_OR_RELEVANT_PROCESSES_REMAIN'}
}
