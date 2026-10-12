#requires -Version 5.1
[CmdletBinding()]
param([ValidateSet('Build','BuildGui','Tests','ThumbnailTests','Sql','ThumbnailMeasure','Gui48','StackSetup','StackCollect','Publish','PublishedWorker')][string]$Mode,
 [ValidateSet('Managed','Native')][string]$Backend='Managed',
 [Parameter(Mandatory)][string]$ArtifactDirectory,[string]$AdmissionFile,[string]$PackageDirectory,
 [ValidateRange(30,900)][int]$DeadlineSeconds=610,[int]$TargetProcessId,[long]$TargetStartTicks)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$artifact=[IO.Path]::GetFullPath($ArtifactDirectory)
if(-not $artifact.StartsWith([IO.Path]::GetTempPath().TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'PRIVATE_TEMP_REQUIRED'}
if($AdmissionFile){
 $watch=[Diagnostics.Stopwatch]::StartNew()
 while(-not [IO.File]::Exists($AdmissionFile)){if($watch.Elapsed.TotalSeconds -gt 30){exit 2};Start-Sleep -Milliseconds 20}
 Set-Location -LiteralPath $root
 $common=@('-c','Release','-m:1','--disable-build-servers','-p:UseSharedCompilation=false',('-p:DocViewTiffBackend='+$Backend),'-v:minimal')
 switch($Mode){
  'BuildGui'{ & dotnet build tools/validation/forms-ui-50/FolderProof/Forms50.FolderProof.csproj @common -p:DocViewSkipPublishedWorkers=true }
  'Build'{
   foreach($project in @('src/DocView.Imaging.Worker/DocView.Imaging.Worker.csproj','src/DocView.Browser.Host/DocView.Browser.Host.csproj','src/DocView.Browser.LegacyHost/DocView.Browser.LegacyHost.csproj')){
    & dotnet build $project @common -r win-x64 -p:DocViewSkipPublishedWorkers=true
    if($LASTEXITCODE){exit $LASTEXITCODE}
   }
   foreach($project in @('tools/validation/forms-ui-50/FolderProof/Forms50.FolderProof.csproj','tools/validation/found-tiff-52/SqlProbe/SqlProbe.csproj','tests/DocView.Incident48.Imaging.Tests/DocView.Incident48.Imaging.Tests.csproj')){
    & dotnet build $project @common -p:DocViewSkipPublishedWorkers=true
    if($LASTEXITCODE){exit $LASTEXITCODE}
   }
  }
  'Tests'{
   $env:DOCVIEW_BROWSER_ENFORCE_ORIGINS='true' # Explicit negative-fixture policy, not product default.
   $filter='SqlBudget53Tests|DocumentSaveDispatchBoundaryTests|SqlReceiptBudget54Tests|SharedMembershipBoundaryTests|NativeArchiveMutationTests|NativeImageDeletionTests|FolderRulePartialDeletionTests|DocumentLinkPatternTests|CatalogSettingsBoundaryTests|DocumentPropertyServiceTests|DocumentSignatureServiceTests|SqlNativeArchiveMutationTests|SqlNativeDocumentSaveRepositoryTests|DatabaseAwareDeadlineTests|DatabaseActivityTests|DocumentEditorViewModelTests|DocumentEditingSessionTests|EditingRenditionThumbnailTests|DocumentSessionRegistryTests|DocumentRenditionDesktopTests|DocumentSessionBudgetTests|Forms50ProtocolTests|LegacyCookieSelectionTests|LoggingPolicy2026Tests'
   & dotnet test tests/DocView.Tests/DocView.Tests.csproj @common --filter $filter --logger 'trx;LogFileName=merge55.trx' --results-directory $artifact
  }
  'ThumbnailTests'{
   & dotnet test tests/DocView.Tests/DocView.Tests.csproj @common -p:DocViewSkipPublishedWorkers=true --filter 'EditorDisplayGeometryTests|LocalFolderSessionTests|ThumbnailSql56Tests|DocumentViewerContentTests|DocumentEditorViewModelTests|DocumentEditingSessionTests|EditingRenditionThumbnailTests|DocumentSessionRegistryTests|DocumentSessionBudgetTests|DocumentSaveDispatchBoundaryTests|SqlReceiptBudget54Tests' --logger 'trx;LogFileName=thumbnail56.trx' --results-directory $artifact
  }
  'Sql'{ & (Join-Path $root "tools/validation/found-tiff-52/SqlProbe/bin/tiff/$Backend/Release/net10.0-windows/SqlProbe.exe") $artifact }
  'Gui48'{ & (Join-Path $root "tools/validation/forms-ui-50/FolderProof/bin/tiff/$Backend/Release/net10.0-windows/Forms50.FolderProof.exe") $artifact $Backend Layout53 }
  'ThumbnailMeasure'{ & (Join-Path $root "tools/validation/forms-ui-50/FolderProof/bin/tiff/$Backend/Release/net10.0-windows/Forms50.FolderProof.exe") $artifact $Backend Sql56 }
  'StackSetup'{ & dotnet tool install dotnet-stack --tool-path $PackageDirectory --allow-roll-forward }
  'StackCollect'{
   $target=Get-Process -Id $TargetProcessId -ErrorAction Stop
   if($target.StartTime.ToUniversalTime().Ticks -ne $TargetStartTicks -or $target.SessionId -ne [Diagnostics.Process]::GetCurrentProcess().SessionId){throw 'OWN_TARGET_IDENTITY_MISMATCH'}
   & (Join-Path $PackageDirectory 'dotnet-stack.exe') report -p $TargetProcessId
  }
  'Publish'{ & (Join-Path $root 'tools/Publish-DocViewStand.ps1') -Destination $PackageDirectory -SharedRuntime -DocViewTiffBackend Native -ExpectedSourceCommit ((& git rev-parse HEAD).Trim()); if($LASTEXITCODE){exit $LASTEXITCODE}; exit 0 }
  'PublishedWorker'{ & dotnet run --no-build --project tests/DocView.Incident48.Imaging.Tests/DocView.Incident48.Imaging.Tests.csproj -c Release ("-p:DocViewTiffBackend="+$Backend) -- Native (Join-Path $PackageDirectory 'ImagingWorker/DocView.Imaging.Worker.exe') }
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
$mutex=[Threading.Mutex]::new($false,('Local\DocView.Merge55.'+[guid]::NewGuid().ToString('N')))
$held=$false
try{$held=$mutex.WaitOne(0);if(-not $held){throw 'OWN_MUTEX_UNAVAILABLE'};Invoke-DocViewOwnedProcess -StartInfo $start -ArtifactDirectory $artifact -AdmissionFile $admission -DeadlineSeconds $DeadlineSeconds}
finally{if($held){$mutex.ReleaseMutex()};$mutex.Dispose();Write-DocViewScenarioJson (Join-Path $artifact 'invocation-release.json') ([pscustomobject]@{MutexReturned=$held;SharedAdmission=$false;Mode=$Mode;Backend=$Backend})}
