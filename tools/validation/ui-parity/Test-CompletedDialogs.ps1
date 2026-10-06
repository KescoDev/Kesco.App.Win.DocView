<#
.SYNOPSIS
Runs the finite B-UI-04 completed-dialog fixture against real assigned Views and public ports.
.DESCRIPTION
HOST_SYNTHETIC, no SQL or production settings. Paired source roots are explicit and
geometry/native DPI are measured; this is not normal application or legacy runtime parity.
The unchanged independent supervisor owns the worker/probe tree. Only its child is cleaned up.
Waits for a foreign DocView/GUI driver before starting and checks driver occupancy before each action.
Builds a private host under ignored checkout bin; artifacts must use a fresh TEMP directory.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ArtifactDirectory,[string]$SourceRepository,[string]$BinaryDirectory,[switch]$DocumentPickerOnly,[switch]$Supplemental,[switch]$ScenarioWorker)
$ErrorActionPreference='Stop'
$tools=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$repository=[IO.Path]::GetFullPath((Join-Path $tools '..'))
if(-not $ScenarioWorker){
 $previous=$env:DOCVIEW_B_UI04_SOURCE_REPOSITORY; $previousBinary=$env:DOCVIEW_B_UI04_BINARY_DIRECTORY; $previousMode=$env:DOCVIEW_B_UI04_MODE; $lease=$null; $held=$false
 try{
  if(-not $SourceRepository){$SourceRepository=$repository}
  $env:DOCVIEW_B_UI04_SOURCE_REPOSITORY=[IO.Path]::GetFullPath($SourceRepository); $env:DOCVIEW_B_UI04_BINARY_DIRECTORY=$BinaryDirectory
  $env:DOCVIEW_B_UI04_MODE=if($DocumentPickerOnly){'picker'}elseif($Supplemental){'supplemental'}else{'dialogs'}
  while(@(Get-Process -ErrorAction SilentlyContinue | Where-Object {($_.ProcessName -like 'DocView*' -and $_.ProcessName -notlike '*Imaging*') -or $_.ProcessName -like '*WindowDriver*'}).Count -gt 0){
   Write-Host 'Waiting for the other DocView/GUI driver owner to release the stand.'; Start-Sleep -Seconds 10
  }
  $lease=[Threading.Mutex]::new($false,'Global\DocView.AgentAB.StandLease')
  while(-not $held){
   try{$held=$lease.WaitOne(0)}catch [Threading.AbandonedMutexException]{
    $held=$true
    if(@(Get-Process -ErrorAction SilentlyContinue|Where-Object {$_.ProcessName -like 'DocView*' -and $_.ProcessName -notlike '*Imaging*'}).Count){throw 'Abandoned lease has surviving processes'}
   }
   if(-not $held){Write-Host 'Waiting for the shared stand lease';Start-Sleep -Seconds 15}
  }
  & "$tools\Invoke-DocViewUiScenario.ps1" -ScriptPath $PSCommandPath -ArtifactDirectory $ArtifactDirectory -TimeoutSeconds 720 -StepTimeoutSeconds 90
 }finally{
  if($held){
   $alive=$false; $identityFile=Join-Path $ArtifactDirectory 'probe-owned-process.json'
   if(Test-Path -LiteralPath $identityFile){
    $ownedIdentity=Get-Content -Raw -Encoding UTF8 -LiteralPath $identityFile|ConvertFrom-Json
    $candidate=Get-Process -Id $ownedIdentity.Id -ErrorAction SilentlyContinue
    if($candidate -and $candidate.StartTime.ToUniversalTime().Ticks -eq $ownedIdentity.StartTimeUtcTicks){
     & taskkill.exe /PID $candidate.Id /T /F > $null; $null=$candidate.WaitForExit(5000); $alive=-not $candidate.HasExited
    }
   }
   if($alive){throw 'Owned GUI process survived supervisor cleanup; stand lease not released'}
   $lease.ReleaseMutex()
   [IO.File]::WriteAllText((Join-Path $ArtifactDirectory 'lease-release.json'),([pscustomobject]@{Lease='Global\DocView.AgentAB.StandLease';OwnedAliveAtRelease=$false;ReleasedUtc=[DateTime]::UtcNow.ToString('o')}|ConvertTo-Json))
  }
  if($lease){$lease.Dispose()};$env:DOCVIEW_B_UI04_SOURCE_REPOSITORY=$previous;$env:DOCVIEW_B_UI04_BINARY_DIRECTORY=$previousBinary;$env:DOCVIEW_B_UI04_MODE=$previousMode
 }
 return
}
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
. "$tools\Write-DocViewUiScenarioState.ps1"
$sourceRepository=$env:DOCVIEW_B_UI04_SOURCE_REPOSITORY
$appFolder=Join-Path $sourceRepository 'src\DocView.Presentation.Wpf\bin\Release\net10.0-windows'
if($env:DOCVIEW_B_UI04_BINARY_DIRECTORY){$appFolder=$env:DOCVIEW_B_UI04_BINARY_DIRECTORY}
$source=Join-Path $PSScriptRoot 'CompletedDialogProbe.cs'
$script:version=0;$script:handle=0;$process=$null
function Step([string]$Action){$script:version++;Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'state.json') ([pscustomobject]@{Version=$script:version;LastAction=$Action;ExpectedState=$Action;WindowHandle=$handle})}
function Wait([scriptblock]$Condition,[string]$Label){Step $Label;$watch=[Diagnostics.Stopwatch]::StartNew();do{if(& $Condition){return};if($process -and $process.HasExited){throw 'Probe exited before expected state; see private probe-result.json'};Start-Sleep -Milliseconds 50}while($watch.Elapsed.TotalSeconds -lt 25);throw $Label}
function Driver([string]$Action,[string]$Id='', [string]$Key='', [string]$Output='', [long]$Window=$handle){
 Wait {@(Get-Process -ErrorAction SilentlyContinue | Where-Object {$_.ProcessName -eq 'DocView.UiAutomation' -or $_.ProcessName -like '*WindowDriver*'}).Count -eq 0} 'foreign GUI driver released'
 Step "$Action $Id $Key";$arguments=@{Action=$Action;ProcessId=$process.Id;WindowHandle=$Window;TimeoutSeconds=8}
 if($Id){$arguments.AutomationId=$Id};if($Key){$arguments.Key=$Key};if($Output){$arguments.OutputPath=$Output}
 $null=& "$tools\Invoke-DocViewUi.ps1" @arguments
}
try{
 Step 'compile finite B-UI-04 completed dialogs host from existing Release DLLs'
 # Keep generated apphost paths below Windows MAX_PATH even for a nested reference worktree.
 $buildFolder=Join-Path $repository ('src\DocView.Presentation.Wpf\bin\MetadataHosts\'+[guid]::NewGuid().ToString('N').Substring(0,12))
 $null=New-Item -ItemType Directory -Path $buildFolder -Force
 Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'probe-build-location.json') ([pscustomobject]@{Path=$buildFolder;IgnoredBuildOnly=$true})
 $references=foreach($dll in Get-ChildItem -LiteralPath $appFolder -Filter '*.dll' | Where-Object {$_.Name -like 'DocView.*' -or $_.Name -like 'Microsoft.Extensions.*'}){
  '<Reference Include="'+[Security.SecurityElement]::Escape($dll.BaseName)+'"><HintPath>'+[Security.SecurityElement]::Escape($dll.FullName)+'</HintPath></Reference>'
 }
 $project='<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0-windows</TargetFramework><UseWPF>true</UseWPF><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><AssemblyName>DocView.CompletedDialogProbe</AssemblyName></PropertyGroup><ItemGroup>'+
 ($references -join '')+'<Compile Include="'+[Security.SecurityElement]::Escape($source)+'" /></ItemGroup></Project>'
 $projectPath=Join-Path $buildFolder 'probe.csproj';[IO.File]::WriteAllText($projectPath,$project)
 & dotnet build $projectPath -c Release --nologo -v minimal > (Join-Path $ArtifactDirectory 'probe-build.log')
 if($LASTEXITCODE -ne 0){throw 'Probe build failed; see private build receipt'}
 $exe=Join-Path $buildFolder 'bin\Release\net10.0-windows\DocView.CompletedDialogProbe.exe'
 Step 'launch owned synthetic viewer edge host'
 $start=[Diagnostics.ProcessStartInfo]::new($exe,'"'+$ArtifactDirectory+'" '+$env:DOCVIEW_B_UI04_MODE);$start.UseShellExecute=$false;$start.CreateNoWindow=$true
 $start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
 $process=[Diagnostics.Process]::Start($start);$null=$process.Handle;$stdout=$process.StandardOutput.ReadToEndAsync();$stderr=$process.StandardError.ReadToEndAsync()
 $identity=[pscustomobject]@{Id=$process.Id;SessionId=$process.SessionId;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks;Host='HOST_SYNTHETIC; not normal application'}
 Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'probe-owned-process.json') $identity
 Wait {Test-Path -LiteralPath (Join-Path $ArtifactDirectory 'phase-plan.json')} 'finite phase plan created'
 $plan=Get-Content -LiteralPath (Join-Path $ArtifactDirectory 'phase-plan.json') -Raw -Encoding UTF8 | ConvertFrom-Json
 $phases=[Collections.Generic.List[object]]::new()
 foreach($phase in $plan){
  $prepare=Join-Path $ArtifactDirectory ($phase+'.prepare');Wait {Test-Path -LiteralPath $prepare} "$phase preparation observed"; $pre=Get-Content -Raw -Encoding UTF8 (Join-Path $ArtifactDirectory ($phase+'.prepare.json'))|ConvertFrom-Json; $script:handle=[long]$pre.WindowHandle; if($pre.MenuId){Driver 'key' '' 'SHIFT+F10'}; if($pre.PrepareKey){Driver 'key' $pre.PrepareId $pre.PrepareKey}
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
  Driver 'screenshot' '' '' (Join-Path $ArtifactDirectory ($phase+'.png'))
  foreach($popup in $state.PopupHandles){Driver 'screenshot' '' '' (Join-Path $ArtifactDirectory ($phase+'-popup.png')) ([long]$popup)}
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
  Success=$true;SourceSha=(& git -C $sourceRepository rev-parse HEAD);TrackedSourceClean=(-not (& git -C $sourceRepository status --porcelain --untracked-files=no));
  BinaryFingerprints=$fingerprints;ProbeSourceSha256=(Get-FileHash -LiteralPath $source).Hash;ScriptSha256=(Get-FileHash -LiteralPath $PSCommandPath).Hash;
  ProbeBinarySha256=(Get-FileHash -LiteralPath $exe).Hash;ProbeAssemblySha256=(Get-FileHash -LiteralPath ([IO.Path]::ChangeExtension($exe,'.dll'))).Hash;Owner=$identity;FinishedUtc=[DateTime]::UtcNow.ToString('o');NativeExitCode=$process.ExitCode;NormalExit=$true;OwnedCleanup='views closed; models disposed; host exited';
  Phases=$phases;NativeTabOrder=@($phases|Where-Object {$_.NativeTabOrder.Count -gt 0}|ForEach-Object {$_.NativeTabOrder});
  Fixture='HOST_SYNTHETIC real views/public ports; no SQL';MatchedLegacyRuntime=$false;VisualInspection='pending';Writes=$result.Writes;Lease='Global\DocView.AgentAB.StandLease';BinarySnapshotOverride=[bool]$env:DOCVIEW_B_UI04_BINARY_DIRECTORY;
  BinarySnapshotSource=if(Test-Path -LiteralPath (Join-Path $appFolder 'capture-source.json')){Get-Content -Raw (Join-Path $appFolder 'capture-source.json')|ConvertFrom-Json}else{$null}
 })
}finally{
 if($process){if(-not $process.HasExited){& taskkill.exe /PID $process.Id /T /F > $null;$null=$process.WaitForExit(5000)}
  if($process.HasExited){[IO.File]::WriteAllText((Join-Path $ArtifactDirectory 'probe.stdout.log'),$stdout.GetAwaiter().GetResult());[IO.File]::WriteAllText((Join-Path $ArtifactDirectory 'probe.stderr.log'),$stderr.GetAwaiter().GetResult())};$process.Dispose()}
}
