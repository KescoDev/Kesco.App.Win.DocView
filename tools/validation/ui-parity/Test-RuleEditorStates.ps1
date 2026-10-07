<#
.SYNOPSIS
Verifies the unchanged committed rule view's inherited enabled state and original native Tab order.
.DESCRIPTION
Builds a private host beneath ignored Release bin from existing DLLs; receipts remain in TEMP.
No tracked product/project/shared tool is modified. The unchanged driver permits only checkout executables.
The existing independent supervisor owns the worker tree, including the probe child. Its fixed product-exe
guard is retained: the probe has a separate receipt and is always drained or terminated by its owning worker.
An injected bounded read barrier holds the real controller busy; the real LookupWindow exercises chooser state.
This is a view/controller fixture, separately labelled from the normal demo application and legacy runtime.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ArtifactDirectory,[switch]$ScenarioWorker)
$ErrorActionPreference='Stop'
$tools=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
if(-not $ScenarioWorker){& "$tools\Invoke-DocViewUiScenario.ps1" -ScriptPath $PSCommandPath -ArtifactDirectory $ArtifactDirectory -TimeoutSeconds 240 -StepTimeoutSeconds 90;return}
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
. "$tools\Write-DocViewUiScenarioState.ps1"
$repository=[IO.Path]::GetFullPath((Join-Path $tools '..'))
$appFolder=Join-Path $repository 'src\DocView.Presentation.Wpf\bin\Release\net10.0-windows'
$source=Join-Path $PSScriptRoot 'RuleEditorStateProbe.cs'
$script:version=0;$script:handle=0;$process=$null
function Step([string]$Action){$script:version++;Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'state.json') ([pscustomobject]@{Version=$script:version;LastAction=$Action;ExpectedState=$Action;WindowHandle=$handle})}
function Wait([scriptblock]$Condition,[string]$Label){Step $Label;$watch=[Diagnostics.Stopwatch]::StartNew();do{if(& $Condition){return};if($process -and $process.HasExited){throw 'Probe exited before expected state'};Start-Sleep -Milliseconds 50}while($watch.Elapsed.TotalSeconds -lt 25);throw $Label}
function Driver([string]$Action,[string]$Id='', [string]$Key='', [string]$Output='', [long]$Window=$handle){
 Step "$Action $Id $Key";$arguments=@{Action=$Action;ProcessId=$process.Id;WindowHandle=$Window;TimeoutSeconds=8}
 if($Id){$arguments.AutomationId=$Id};if($Key){$arguments.Key=$Key};if($Output){$arguments.OutputPath=$Output}
 $null=& "$tools\Invoke-DocViewUi.ps1" @arguments
}
function Release([string]$Phase){[IO.File]::WriteAllText((Join-Path $ArtifactDirectory ($Phase+'.release')),'synthetic phase complete')}
try{
 Step 'compile finite synthetic host from existing Release DLLs'
 $buildFolder=Join-Path $appFolder ('RuleVisualProbes\'+[guid]::NewGuid().ToString('N'))
 $null=New-Item -ItemType Directory -Path $buildFolder -Force
 Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'probe-build-location.json') ([pscustomobject]@{Path=$buildFolder;IgnoredBuildOnly=$true})
 $references=foreach($dll in Get-ChildItem -LiteralPath $appFolder -Filter '*.dll' | Where-Object {$_.Name -like 'DocView.*' -or $_.Name -like 'Microsoft.Extensions.*'}){
  '<Reference Include="'+[Security.SecurityElement]::Escape($dll.BaseName)+'"><HintPath>'+[Security.SecurityElement]::Escape($dll.FullName)+'</HintPath></Reference>'
 }
 $project='<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0-windows</TargetFramework><UseWPF>true</UseWPF><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><AssemblyName>DocView.RuleVisualProbe</AssemblyName></PropertyGroup><ItemGroup>'+
 ($references -join '')+'<Compile Include="'+[Security.SecurityElement]::Escape($source)+'" /></ItemGroup></Project>'
 $projectPath=Join-Path $buildFolder 'probe.csproj';[IO.File]::WriteAllText($projectPath,$project)
 & dotnet build $projectPath -c Release --nologo -v minimal > (Join-Path $ArtifactDirectory 'probe-build.log')
 if($LASTEXITCODE -ne 0){throw 'Probe build failed; see private build receipt'}
 $exe=Join-Path $buildFolder 'bin\Release\net10.0-windows\DocView.RuleVisualProbe.exe'
 Step 'launch owned synthetic view host'
 $start=[Diagnostics.ProcessStartInfo]::new($exe,'"'+$ArtifactDirectory+'"');$start.UseShellExecute=$false;$start.CreateNoWindow=$true
 $start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
 $process=[Diagnostics.Process]::Start($start);$null=$process.Handle;$stdout=$process.StandardOutput.ReadToEndAsync();$stderr=$process.StandardError.ReadToEndAsync()
 $identity=[pscustomobject]@{Id=$process.Id;SessionId=$process.SessionId;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks;Host='synthetic view fixture; not normal application'}
 Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'probe-owned-process.json') $identity
 $phases=[Collections.Generic.List[object]]::new()
 foreach($phase in @('idle','busy','chooser','restored')){
  $ready=Join-Path $ArtifactDirectory ($phase+'.ready.json');Wait {Test-Path -LiteralPath $ready} "$phase state observed"
  $state=Get-Content -LiteralPath $ready -Raw -Encoding UTF8 | ConvertFrom-Json;$script:handle=[long]$state.WindowHandle;$phases.Add($state)
  if($phase -eq 'idle'){
   Driver 'key' 'FolderRule.Name' 'TAB'
   foreach($expected in @('FolderRule.Mode.Received','FolderRule.Mode.Sent','FolderRule.Save','FolderRule.Cancel','FolderRule.Condition.SenderId')){
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'native-focus.json') ([pscustomobject]@{Expected=$expected;Actual=[Windows.Automation.AutomationElement]::FocusedElement.Current.AutomationId})
    Wait {[Windows.Automation.AutomationElement]::FocusedElement.Current.AutomationId -eq $expected} "original native Tab reaches $expected"
    if($expected -ne 'FolderRule.Condition.SenderId'){Driver 'key' '' 'TAB'}
   }
  }
  Driver 'screenshot' '' '' (Join-Path $ArtifactDirectory ($phase+'.png'))
  if($phase -eq 'chooser'){Driver 'screenshot' '' '' (Join-Path $ArtifactDirectory 'owned-lookup.png') ([long]$state.ChooserHandle)}
  Release $phase
 }
 Step 'probe actually exits after owned chooser/controller drain'
 if(-not $process.WaitForExit(10000) -or $process.ExitCode -ne 0){throw 'Probe failed to exit normally'}
 $result=Get-Content -LiteralPath (Join-Path $ArtifactDirectory 'probe-result.json') -Raw -Encoding UTF8 | ConvertFrom-Json
 if(-not $result.Success){throw 'Probe assertions failed'}
 $files=@('DocView.Presentation.Wpf.exe','DocView.Presentation.Wpf.dll','DocView.Presentation.Core.dll','DocView.Application.dll','DocView.Simulation.dll')
 $fingerprints=foreach($file in $files){[pscustomobject]@{File=$file;Sha256=(Get-FileHash -LiteralPath (Join-Path $appFolder $file) -Algorithm SHA256).Hash}}
 Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{
  Success=$true;SourceSha=(& git -C $repository rev-parse HEAD);TrackedSourceClean=(-not (& git -C $repository status --porcelain --untracked-files=no));
  BinaryFingerprints=$fingerprints;ProbeSourceSha256=(Get-FileHash -LiteralPath $source).Hash;ScriptSha256=(Get-FileHash -LiteralPath $PSCommandPath).Hash;
  ProbeBinarySha256=(Get-FileHash -LiteralPath $exe).Hash;Owner=$identity;FinishedUtc=[DateTime]::UtcNow.ToString('o');NativeExitCode=$process.ExitCode;NormalExit=$true;OwnedCleanup='chooser drained; controller disposed; host exited';
  Phases=$phases;NativeTabOrder=@('FolderRule.Name','FolderRule.Mode.Received','FolderRule.Mode.Sent','FolderRule.Save','FolderRule.Cancel','FolderRule.Condition.SenderId');
  Fixture='synthetic injected read barrier and existing lookup; unchanged product view';MatchedLegacyRuntime=$false;VisualInspection='pending'
 })
}finally{
 if($process){if(-not $process.HasExited){& taskkill.exe /PID $process.Id /T /F > $null;$null=$process.WaitForExit(5000)}
  if($process.HasExited){[IO.File]::WriteAllText((Join-Path $ArtifactDirectory 'probe.stdout.log'),$stdout.GetAwaiter().GetResult());[IO.File]::WriteAllText((Join-Path $ArtifactDirectory 'probe.stderr.log'),$stderr.GetAwaiter().GetResult())};$process.Dispose()}
}
