#requires -Version 5.1
[CmdletBinding()]
param([ValidateSet('Build','Tests','Gui')][string]$Mode,
 [ValidateSet('Managed','Native')][string]$Backend='Managed',
 [Parameter(Mandatory)][string]$ArtifactDirectory,[string]$AdmissionFile,[string]$PackageDirectory,
 [ValidateRange(30,900)][int]$DeadlineSeconds=300,[int]$TargetProcessId,[long]$TargetStartTicks)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$artifact=[IO.Path]::GetFullPath($ArtifactDirectory)
if(-not $artifact.StartsWith([IO.Path]::GetTempPath().TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'PRIVATE_TEMP_REQUIRED'}
if($AdmissionFile){
 $watch=[Diagnostics.Stopwatch]::StartNew()
 while(-not [IO.File]::Exists($AdmissionFile)){if($watch.Elapsed.TotalSeconds -gt 30){exit 2};Start-Sleep -Milliseconds 20}
 Set-Location -LiteralPath $root
 $common=@('-c','Release','-m:1','--disable-build-servers','-p:UseSharedCompilation=false','-p:DocViewSkipPublishedWorkers=true',('-p:DocViewTiffBackend='+$Backend),'-v:minimal')
 switch($Mode){
  'Build'{ & dotnet build src/DocView.Presentation.Wpf/DocView.Presentation.Wpf.csproj @common }
  'Tests'{ & dotnet test tests/DocView.Tests/DocView.Tests.csproj @common --filter 'ScannerTree57Tests|ScannerWatch57Tests|UnifiedProfile57Tests|DatabasePanel57Tests|LocalFolderSessionTests|ExternalFileWorkspaceTests|WorkspaceDisplayTests|DatabaseActivityTests|DocumentViewerContentTests|SignatureOverlayRefresh57Tests|PanelProducer58Tests|ElectronicFormUrl57Tests|DatabaseAwareDeadlineTests|DocumentEditingSessionTests|DocumentEditorViewModelTests|DocumentActionViewModelTests|DocumentSignatureServiceTests|ElectronicFormNavigationTests|Incident48ElectronicFormTests' --logger 'trx;LogFileName=premerge58.trx' --results-directory $artifact }
  'Gui'{
   & dotnet build src/DocView.Imaging.Worker/DocView.Imaging.Worker.csproj @common
   if($LASTEXITCODE){exit $LASTEXITCODE}
   & dotnet build tools/validation/premerge-58/Probe/Premerge58.Probe.csproj @common
   if($LASTEXITCODE){exit $LASTEXITCODE}
   & (Join-Path $root ('tools/validation/premerge-58/Probe/bin/tiff/'+$Backend+'/Release/net10.0-windows/Premerge58.Probe.exe')) $artifact
  }
 }
 exit $LASTEXITCODE
}
if(Test-Path -LiteralPath $artifact){throw 'NEW_PRIVATE_TEMP_REQUIRED'}
$null=New-Item -ItemType Directory -Path $artifact
. (Join-Path $root 'tools/validation/post-merge/OwnedProcessIdentity.ps1')
. (Join-Path $root 'tools/Write-DocViewUiScenarioState.ps1')
$admission=Join-Path $artifact 'admitted'
foreach($literal in @($PSCommandPath,$artifact,$admission,$PackageDirectory)){if($literal -and $literal.Contains('"')){throw 'LITERAL_ARGUMENT_REQUIRED'}}
$arguments='-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "'+$PSCommandPath+'" -Mode '+$Mode+' -Backend '+$Backend+' -ArtifactDirectory "'+$artifact+'" -AdmissionFile "'+$admission+'"'
if($PackageDirectory){$arguments+=' -PackageDirectory "'+$PackageDirectory+'"'}
if($TargetProcessId -gt 0){$arguments+=' -TargetProcessId '+$TargetProcessId+' -TargetStartTicks '+$TargetStartTicks}
$start=[Diagnostics.ProcessStartInfo]::new((Join-Path $PSHOME 'powershell.exe'),$arguments)
$start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
$mutex=[Threading.Mutex]::new($false,('Local\DocView.Premerge58.'+[guid]::NewGuid().ToString('N')))
$held=$false
try{$held=$mutex.WaitOne(0);if(-not $held){throw 'OWN_MUTEX_UNAVAILABLE'};Invoke-DocViewOwnedProcess -StartInfo $start -ArtifactDirectory $artifact -AdmissionFile $admission -DeadlineSeconds $DeadlineSeconds}
finally{if($held){$mutex.ReleaseMutex()};$mutex.Dispose();Write-DocViewScenarioJson (Join-Path $artifact 'invocation-release.json') ([pscustomobject]@{MutexReturned=$held;SharedAdmission=$false;Mode=$Mode;Backend=$Backend})}
