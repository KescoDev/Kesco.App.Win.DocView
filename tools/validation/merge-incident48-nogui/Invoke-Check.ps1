#requires -Version 5.1
[CmdletBinding()]
param([ValidateSet('Managed','Native','Browser','Tests','Headless','Publish')][string]$Mode,
 [Parameter(Mandatory)][string]$ArtifactDirectory,[string]$AdmissionFile,[string]$Destination,[string]$ExpectedSourceCommit)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$artifact=[IO.Path]::GetFullPath($ArtifactDirectory)
if(-not $artifact.StartsWith([IO.Path]::GetTempPath().TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'PRIVATE_TEMP_REQUIRED'}
if($AdmissionFile){
 $timer=[Diagnostics.Stopwatch]::StartNew()
 while(-not [IO.File]::Exists($AdmissionFile)){if($timer.Elapsed.TotalSeconds -gt 30){exit 2};Start-Sleep -Milliseconds 20}
 Set-Location -LiteralPath $root
 $common=@('-c','Release','-m:1','--disable-build-servers','-p:UseSharedCompilation=false','-v:minimal')
 if($Mode -in @('Managed','Native')){
  foreach($project in @('src/DocView.Presentation.Wpf/DocView.Presentation.Wpf.csproj','src/DocView.Imaging.Worker/DocView.Imaging.Worker.csproj')){
   & dotnet build $project @common ('-p:DocViewTiffBackend='+$Mode) '-p:DocViewSkipPublishedWorkers=true'
   if($LASTEXITCODE -ne 0){exit $LASTEXITCODE}
  }
 }elseif($Mode -eq 'Browser'){
  foreach($project in @('src/DocView.Browser.Contracts/DocView.Browser.Contracts.csproj','src/DocView.Browser.Wpf/DocView.Browser.Wpf.csproj','src/DocView.Browser.Host/DocView.Browser.Host.csproj','src/DocView.Browser.LegacyHost/DocView.Browser.LegacyHost.csproj')){
   & dotnet build $project @common
   if($LASTEXITCODE -ne 0){exit $LASTEXITCODE}
  }
 }elseif($Mode -eq 'Tests'){
  $env:DOCVIEW_BROWSER_ENFORCE_ORIGINS='true'
  foreach($variable in @('DOCVIEW_SQL_STAND_TESTS','DOCVIEW_NATIVE_SAVE_TESTS','DOCVIEW_STAMP_SQL_TESTS')){[Environment]::SetEnvironmentVariable($variable,$null,'Process')}
  & dotnet test tests/DocView.Tests/DocView.Tests.csproj @common --filter 'RawFilePolicyTests|LoggingPolicy2026Tests|StartupLoggingTests|ManagementDiagnosticsTests|Incident48MergeTests|DatabaseActivityTests|Incident48DatabaseAddressTests|Incident48ElectronicFormTests|LegacyBrowserConfigurationTests|LegacyCookieSelectionTests|NativeDocumentSaveStagingTests|LocalFileEditingTests|ExternalFileWorkspaceTests|DocumentEditorViewModelTests|DocumentEditingSessionTests|DocumentEditingHostTests|DocumentSaveDispatchBoundaryTests|DocumentSaveOwnershipTests' --logger 'trx;LogFileName=merge.trx' --results-directory $artifact
 }elseif($Mode -eq 'Headless'){
  & dotnet build tests/DocView.Incident48.Imaging.Tests/DocView.Incident48.Imaging.Tests.csproj @common
  if($LASTEXITCODE -ne 0){exit $LASTEXITCODE}
  foreach($backend in @('Managed','Native')){
   $worker=Join-Path $root ('src/DocView.Imaging.Worker/bin/tiff/'+$backend+'/Release/net10.0/win-x64/DocView.Imaging.Worker.exe')
   & dotnet run --no-build --project tests/DocView.Incident48.Imaging.Tests/DocView.Incident48.Imaging.Tests.csproj -c Release -- $backend $worker
   if($LASTEXITCODE -ne 0){exit $LASTEXITCODE}
  }
 }elseif($Mode -eq 'Publish'){
  & tools/Publish-DocViewStand.ps1 -Destination $Destination -SharedRuntime -DocViewTiffBackend Native -ExpectedSourceCommit $ExpectedSourceCommit
 }
 exit $LASTEXITCODE
}
if(Test-Path -LiteralPath $artifact){throw 'NEW_PRIVATE_TEMP_REQUIRED'}
$null=New-Item -ItemType Directory -Path $artifact
. (Join-Path $root 'tools/validation/post-merge/OwnedProcessIdentity.ps1')
. (Join-Path $root 'tools/Write-DocViewUiScenarioState.ps1')
$admission=Join-Path $artifact 'admitted'
foreach($literal in @($PSCommandPath,$artifact,$admission,$Destination,$ExpectedSourceCommit)){if($literal -and $literal.Contains('"')){throw 'LITERAL_ARGUMENT_REQUIRED'}}
$arguments='-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "'+$PSCommandPath+'" -Mode '+$Mode+' -ArtifactDirectory "'+$artifact+'" -AdmissionFile "'+$admission+'"'
if($Destination){$arguments+=' -Destination "'+$Destination+'"'}
if($ExpectedSourceCommit){$arguments+=' -ExpectedSourceCommit '+$ExpectedSourceCommit}
$start=[Diagnostics.ProcessStartInfo]::new((Join-Path $PSHOME 'powershell.exe'),$arguments)
$start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
$mutex=[Threading.Mutex]::new($false,('Local\DocView.MergeIncident48.'+[guid]::NewGuid().ToString('N')))
$held=$false
try{$held=$mutex.WaitOne(0);if(-not $held){throw 'OWN_MUTEX_UNAVAILABLE'};Invoke-DocViewOwnedProcess -StartInfo $start -ArtifactDirectory $artifact -AdmissionFile $admission -DeadlineSeconds $(if($Mode -eq 'Publish'){900}else{300})}
finally{if($held){$mutex.ReleaseMutex()};$mutex.Dispose();Write-DocViewScenarioJson (Join-Path $artifact 'invocation-release.json') ([pscustomobject]@{MutexReturned=$held;SharedAdmission=$false;GuiStarted=$false})}
