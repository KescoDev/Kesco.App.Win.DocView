<#
.SYNOPSIS
Runs the finite B-UI-02 fixture against real metadata/assigned views and public ports.
.DESCRIPTION
HOST_SYNTHETIC, no SQL or production settings. Paired source roots are explicit and
geometry/native DPI are measured; this is not normal application or legacy runtime parity.
The unchanged independent supervisor owns the worker/probe tree. Only its child is cleaned up.
Waits for a foreign DocView/GUI driver before starting and checks driver occupancy before each action.
Builds a private host under ignored checkout bin; artifacts must use a fresh TEMP directory.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ArtifactDirectory,[string]$SourceRepository,[ValidateSet('all','corrections','links','types','employees')][string]$Only='all',[switch]$ScenarioWorker)
$ErrorActionPreference='Stop'
$tools=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$repository=[IO.Path]::GetFullPath((Join-Path $tools '..'))
if(-not $ScenarioWorker){
 $previous=$env:DOCVIEW_B_UI02_SOURCE_REPOSITORY
 $previousOnly=$env:DOCVIEW_B_UI02_ONLY
 try{
  if(-not $SourceRepository){$SourceRepository=$repository}
  $env:DOCVIEW_B_UI02_SOURCE_REPOSITORY=[IO.Path]::GetFullPath($SourceRepository)
  $env:DOCVIEW_B_UI02_ONLY=$Only
  while(@(Get-Process -ErrorAction SilentlyContinue | Where-Object {$_.ProcessName -in @('DocView','DocView.Presentation.Wpf','DocView.UiAutomation','DocView.RuleVisualProbe','DocView.MetadataVisualProbe') -or $_.ProcessName -like '*WindowDriver*'}).Count -gt 0){
   Write-Host 'Waiting for the other DocView/GUI driver owner to release the stand.'; Start-Sleep -Seconds 10
  }
  & "$tools\Invoke-DocViewUiScenario.ps1" -ScriptPath $PSCommandPath -ArtifactDirectory $ArtifactDirectory -TimeoutSeconds 480 -StepTimeoutSeconds 90
 }finally{$env:DOCVIEW_B_UI02_SOURCE_REPOSITORY=$previous;$env:DOCVIEW_B_UI02_ONLY=$previousOnly}
 return
}
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
. "$tools\Write-DocViewUiScenarioState.ps1"
$sourceRepository=$env:DOCVIEW_B_UI02_SOURCE_REPOSITORY
$appFolder=Join-Path $sourceRepository 'src\DocView.Presentation.Wpf\bin\Release\net10.0-windows'
$source=Join-Path $PSScriptRoot 'MetadataVisualProbe.cs'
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
 Step 'compile finite B-UI-02 host from existing Release DLLs'
 # Keep generated apphost paths below Windows MAX_PATH even for a nested reference worktree.
 $buildFolder=Join-Path $repository ('src\DocView.Presentation.Wpf\bin\MetadataHosts\'+[guid]::NewGuid().ToString('N').Substring(0,12))
 $null=New-Item -ItemType Directory -Path $buildFolder -Force
 Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'probe-build-location.json') ([pscustomobject]@{Path=$buildFolder;IgnoredBuildOnly=$true})
 $references=foreach($dll in Get-ChildItem -LiteralPath $appFolder -Filter '*.dll' | Where-Object {$_.Name -like 'DocView.*' -or $_.Name -like 'Microsoft.Extensions.*'}){
  '<Reference Include="'+[Security.SecurityElement]::Escape($dll.BaseName)+'"><HintPath>'+[Security.SecurityElement]::Escape($dll.FullName)+'</HintPath></Reference>'
 }
 $project='<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0-windows</TargetFramework><UseWPF>true</UseWPF><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><AssemblyName>DocView.MetadataVisualProbe</AssemblyName></PropertyGroup><ItemGroup>'+
 ($references -join '')+'<Compile Include="'+[Security.SecurityElement]::Escape($source)+'" /></ItemGroup></Project>'
 $projectPath=Join-Path $buildFolder 'probe.csproj';[IO.File]::WriteAllText($projectPath,$project)
 & dotnet build $projectPath -c Release --nologo -v minimal > (Join-Path $ArtifactDirectory 'probe-build.log')
 if($LASTEXITCODE -ne 0){throw 'Probe build failed; see private build receipt'}
 $exe=Join-Path $buildFolder 'bin\Release\net10.0-windows\DocView.MetadataVisualProbe.exe'
 Step 'launch owned synthetic metadata host'
 $start=[Diagnostics.ProcessStartInfo]::new($exe,'"'+$ArtifactDirectory+'"');$start.UseShellExecute=$false;$start.CreateNoWindow=$true
 $start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
 $process=[Diagnostics.Process]::Start($start);$null=$process.Handle;$stdout=$process.StandardOutput.ReadToEndAsync();$stderr=$process.StandardError.ReadToEndAsync()
 $identity=[pscustomobject]@{Id=$process.Id;SessionId=$process.SessionId;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks;Host='HOST_SYNTHETIC; not normal application'}
 Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'probe-owned-process.json') $identity
 Wait {Test-Path -LiteralPath (Join-Path $ArtifactDirectory 'phase-plan.json')} 'finite phase plan created'
 $plan=Get-Content -LiteralPath (Join-Path $ArtifactDirectory 'phase-plan.json') -Raw -Encoding UTF8 | ConvertFrom-Json
 $phases=[Collections.Generic.List[object]]::new()
 foreach($phase in $plan){
  $ready=Join-Path $ArtifactDirectory ($phase+'.ready');Wait {Test-Path -LiteralPath $ready} "$phase state observed"
  $state=Get-Content -LiteralPath (Join-Path $ArtifactDirectory ($phase+'.json')) -Raw -Encoding UTF8 | ConvertFrom-Json
  $script:handle=[long]$state.WindowHandle;$phases.Add($state)
  if($phase -eq 'rule-minimum'){
   Driver 'key' 'FolderRule.Name' 'TAB'
   foreach($expected in @('FolderRule.Mode.Received','FolderRule.Mode.Sent','FolderRule.Save','FolderRule.Cancel','FolderRule.Condition.SenderId')){
    Wait {[Windows.Automation.AutomationElement]::FocusedElement.Current.AutomationId -eq $expected} "original native Tab reaches $expected"
    if($expected -ne 'FolderRule.Condition.SenderId'){Driver 'key' '' 'TAB'}
   }
  }
  Driver 'screenshot' '' '' (Join-Path $ArtifactDirectory ($phase+'.png'))
  foreach($popup in $state.PopupHandles){Driver 'screenshot' '' '' (Join-Path $ArtifactDirectory ($phase+'-popup.png')) ([long]$popup)}
  if($phase -eq 'properties-read'){Driver 'invoke' 'Properties.Edit'}
  elseif($phase -eq 'rights-minimum'){Driver 'invoke' 'Properties.Rights.Next'}
  elseif($state.CloseId -eq 'ESCAPE'){Driver 'key' '' 'ESC'}
  elseif($state.CloseId){Driver 'invoke' $state.CloseId}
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
  ProbeBinarySha256=(Get-FileHash -LiteralPath $exe).Hash;Owner=$identity;FinishedUtc=[DateTime]::UtcNow.ToString('o');NativeExitCode=$process.ExitCode;NormalExit=$true;OwnedCleanup='views closed; models disposed; host exited';
  Phases=$phases;NativeTabOrder=if($plan -contains 'rule-minimum'){@('FolderRule.Name','FolderRule.Mode.Received','FolderRule.Mode.Sent','FolderRule.Save','FolderRule.Cancel','FolderRule.Condition.SenderId')}else{@()};
  Fixture='HOST_SYNTHETIC real views/public ports; no SQL';MatchedLegacyRuntime=$false;VisualInspection='pending';PropertyWrites=$result.PropertyWrites
 })
}finally{
 if($process){if(-not $process.HasExited){& taskkill.exe /PID $process.Id /T /F > $null;$null=$process.WaitForExit(5000)}
  if($process.HasExited){[IO.File]::WriteAllText((Join-Path $ArtifactDirectory 'probe.stdout.log'),$stdout.GetAwaiter().GetResult());[IO.File]::WriteAllText((Join-Path $ArtifactDirectory 'probe.stderr.log'),$stderr.GetAwaiter().GetResult())};$process.Dispose()}
}
