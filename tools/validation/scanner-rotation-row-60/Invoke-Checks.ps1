#requires -Version 5.1
[CmdletBinding()]
param([ValidateSet('Build','Tests','Gui')][string]$Mode,
 [ValidateSet('Managed','Native')][string]$Backend='Managed',
 [ValidateSet('Legacy','Light','Dark')][string]$Theme='Legacy',[ValidateSet('All','Discovery','Timeout','Menu','Routing')][string]$ReviewCase='All',[Parameter(Mandatory)][string]$ArtifactDirectory,[string]$AdmissionFile,[string]$PackageDirectory,
 [ValidateRange(30,900)][int]$DeadlineSeconds=300,[int]$TargetProcessId,[long]$TargetStartTicks)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$artifact=[IO.Path]::GetFullPath($ArtifactDirectory)
if(-not $artifact.StartsWith([IO.Path]::GetTempPath().TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'PRIVATE_TEMP_REQUIRED'}
if($AdmissionFile){
 $watch=[Diagnostics.Stopwatch]::StartNew()
 while(-not [IO.File]::Exists($AdmissionFile)){if($watch.Elapsed.TotalSeconds -gt 30){exit 2};Start-Sleep -Milliseconds 20}
 Set-Location -LiteralPath $root
 $common=@('-c','Release','-m:1','--disable-build-servers','-p:UseSharedCompilation=false','-p:GenerateDocumentationFile=false','-p:DocViewSkipPublishedWorkers=true',('-p:DocViewTiffBackend='+$Backend),'-v:minimal')
 switch($Mode){
  'Build'{ & dotnet build src/DocView.Presentation.Wpf/DocView.Presentation.Wpf.csproj @common }
  'Tests'{ & dotnet test tests/DocView.Tests/DocView.Tests.csproj @common --filter 'ScannerTree57Tests|ScannerWatch57Tests|Ui59ScannerEnumerationTests|Ui59ScannerRootsTests|LocalFolderSessionTests|ExternalFileWorkspaceTests|ThumbnailRotation60Tests|ImageDisplay59Tests|SharedDisplayCancellation60Tests|ThumbnailSql56Tests|ThumbnailWarm57Tests|PreviewNavigation57Tests|DocumentViewerContentTests|DocumentSessionBudgetTests|EditingRenditionThumbnailTests|DocumentEditorViewModelTests.SelectionHydrationAndSinglePageEditRetainOtherThumbnailPixels' --logger 'trx;LogFileName=a60.trx' --results-directory $artifact }
  'Gui'{
   & dotnet build tools/validation/scanner-rotation-row-60/Probe/A60.Probe.csproj @common
   if($LASTEXITCODE){exit $LASTEXITCODE}
   & (Join-Path $root ('tools/validation/scanner-rotation-row-60/Probe/bin/tiff/'+$Backend+'/Release/net10.0-windows/A60.Probe.exe')) $artifact $Theme $ReviewCase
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
$arguments='-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "'+$PSCommandPath+'" -Mode '+$Mode+' -Backend '+$Backend+' -Theme '+$Theme+' -ReviewCase '+$ReviewCase+' -ArtifactDirectory "'+$artifact+'" -AdmissionFile "'+$admission+'"'
if($PackageDirectory){$arguments+=' -PackageDirectory "'+$PackageDirectory+'"'}
if($TargetProcessId -gt 0){$arguments+=' -TargetProcessId '+$TargetProcessId+' -TargetStartTicks '+$TargetStartTicks}
$start=[Diagnostics.ProcessStartInfo]::new((Join-Path $PSHOME 'powershell.exe'),$arguments)
$start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
$mutex=[Threading.Mutex]::new($false,('Local\DocView.A60.'+[guid]::NewGuid().ToString('N')))
$held=$false
try{$held=$mutex.WaitOne(0);if(-not $held){throw 'OWN_MUTEX_UNAVAILABLE'};Invoke-DocViewOwnedProcess -StartInfo $start -ArtifactDirectory $artifact -AdmissionFile $admission -DeadlineSeconds $DeadlineSeconds}
finally{if($held){$mutex.ReleaseMutex()};$mutex.Dispose();Write-DocViewScenarioJson (Join-Path $artifact 'invocation-release.json') ([pscustomobject]@{MutexReturned=$held;SharedAdmission=$false;Mode=$Mode;Backend=$Backend;Theme=$Theme})}
