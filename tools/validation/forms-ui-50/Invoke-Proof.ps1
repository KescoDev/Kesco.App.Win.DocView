#requires -Version 5.1
[CmdletBinding()]
param([ValidateSet('Build','BuildFolders','Folders','Layout53','Logging53','SqlBudgets53','Tests','Browser','BrowserDiagnostic','Focus','Visuals','Desktop52','Fatal52','Fallback52','Paused53','FocusPreflight52','FocusRoutes52')][string]$Mode='Build',
 [Parameter(Mandatory)][string]$ArtifactDirectory,[ValidateRange(5,610)][int]$Seconds=30,[string]$AdmissionFile,[string]$PackageDirectory)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$artifact=[IO.Path]::GetFullPath($ArtifactDirectory)
if(-not $artifact.StartsWith([IO.Path]::GetTempPath().TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'PRIVATE_TEMP_REQUIRED'}
if($AdmissionFile){
 $timer=[Diagnostics.Stopwatch]::StartNew()
 while(-not [IO.File]::Exists($AdmissionFile)){if($timer.Elapsed.TotalSeconds -gt 30){exit 2};Start-Sleep -Milliseconds 20}
 Set-Location -LiteralPath $root
 if($Mode -eq 'Build'){
  & dotnet build tools/validation/forms-ui-50/Proof/Forms50.Proof.csproj -c Release -m:1 --disable-build-servers -p:UseSharedCompilation=false -v:minimal
  if($LASTEXITCODE -ne 0){exit $LASTEXITCODE}
  & dotnet build src/DocView.Browser.Host/DocView.Browser.Host.csproj -c Release -m:1 --disable-build-servers -p:UseSharedCompilation=false -v:minimal
 }elseif($Mode -eq 'BuildFolders'){
  & dotnet build tools/validation/forms-ui-50/FolderProof/Forms50.FolderProof.csproj -c Release -m:1 --disable-build-servers -p:UseSharedCompilation=false -v:minimal
 }elseif($Mode -eq 'Folders'){
  & (Join-Path $PSScriptRoot 'FolderProof/bin/tiff/Managed/Release/net10.0-windows/Forms50.FolderProof.exe') $artifact Managed
 }elseif($Mode -eq 'Layout53'){
  & (Join-Path $PSScriptRoot 'FolderProof/bin/tiff/Managed/Release/net10.0-windows/Forms50.FolderProof.exe') $artifact Managed Layout53
 }elseif($Mode -eq 'Logging53'){
  & dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release -m:1 --disable-build-servers -p:UseSharedCompilation=false --filter 'LoggingTests|LoggingPolicy2026Tests|ComplianceLoggingTests' --logger 'trx;LogFileName=logging53.trx' --results-directory $artifact -v:minimal
 }elseif($Mode -eq 'SqlBudgets53'){
  $env:DOCVIEW_BROWSER_ENFORCE_ORIGINS='true'
  & dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release -m:1 --disable-build-servers -p:UseSharedCompilation=false --filter 'SqlBudget53Tests|EmployeeProfileNavigationTests|ElectronicFormNavigationTests|DocumentPropertyServiceTests|ArchiveCopyWorkflowTests|DocumentSaveDispatchBoundaryTests|DocumentSaveOwnershipTests|DocumentEditingSessionTests|DocumentSavePreferencesTests|DeliveryCoordinatorTests|ElectronicFormCreationTests|ElectronicFormEditorTests|MessageSettingsTests|WorkflowSettingsTests|OperatorLanguageTests|SearchEmployeeInputTests|DocumentArchiveReviewTests|DocumentStampMaintenanceTests|MailConversationSourceTests|ElectronicFormPrintTests|NotificationSubscriptionTests|FolderCreatorTests|FolderDeleterTests|FolderMoverTests|FolderRenamerTests|FolderRuleTests|DocumentWorkTests|WorkBatchTests|DocumentSignatureServiceTests|DocumentStampCatalogTests|DocumentStampOverlayTests|DocumentStampPlacementTests|FoundSearchTests|SavedQueryServiceTests|SearchResultsBrowserTests|MessageComposeTests|MessageReadTests|MessageSendTests|MailingListTests' --logger 'trx;LogFileName=sql-budgets53.trx' --results-directory $artifact -v:minimal
 }elseif($Mode -eq 'Tests'){
  $env:DOCVIEW_BROWSER_ENFORCE_ORIGINS='true'
  & dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release -m:1 --disable-build-servers -p:UseSharedCompilation=false --filter 'DatabaseActivityTests|SignatureEmployeeLinkTests|EmployeeProfileNavigationTests|LocalFolderSessionTests|Forms50ProtocolTests|LegacyCookieSelectionTests|Incident48ElectronicFormTests|ElectronicFormNavigationTests|ElectronicFormHandoffTests|LegacyBrowserConfigurationTests|PreviewTests|DocumentSignatureServiceTests|DocumentSignatureRulesTests|SignatureEmployeeChoiceTests|DocumentLazyPanelTests|DocumentActionViewModelTests|ExternalFileWorkspaceTests|OwnedWindowLifetimeTests' --logger 'trx;LogFileName=forms50.trx' --results-directory $artifact -v:minimal
 }else{
  if($PackageDirectory){$env:DOCVIEW_INCIDENT48_BROWSER_PACKAGE=$PackageDirectory}
  & (Join-Path $PSScriptRoot 'Proof/bin/tiff/Managed/Release/net10.0-windows/Forms50.Proof.exe') $artifact $Mode $Seconds
 }
 exit $LASTEXITCODE
}
if(Test-Path -LiteralPath $artifact){throw 'NEW_PRIVATE_TEMP_REQUIRED'}
$null=New-Item -ItemType Directory -Path $artifact
. (Join-Path $root 'tools/validation/post-merge/OwnedProcessIdentity.ps1')
. (Join-Path $root 'tools/Write-DocViewUiScenarioState.ps1')
$admission=Join-Path $artifact 'admitted'
foreach($literal in @($PSCommandPath,$artifact,$admission)){if($literal.Contains('"')){throw 'LITERAL_ARGUMENT_REQUIRED'}}
$arguments='-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "'+$PSCommandPath+'" -Mode '+$Mode+' -ArtifactDirectory "'+$artifact+'" -Seconds '+$Seconds+' -AdmissionFile "'+$admission+'"'
if($PackageDirectory){if($PackageDirectory.Contains('"')){throw 'LITERAL_PACKAGE_REQUIRED'};$arguments+=' -PackageDirectory "'+[IO.Path]::GetFullPath($PackageDirectory)+'"'}
$start=[Diagnostics.ProcessStartInfo]::new((Join-Path $PSHOME 'powershell.exe'),$arguments)
$start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
$mutex=[Threading.Mutex]::new($false,('Local\DocView.Forms50.'+[guid]::NewGuid().ToString('N')))
$held=$false
try{$held=$mutex.WaitOne(0);if(-not $held){throw 'OWN_MUTEX_UNAVAILABLE'};Invoke-DocViewOwnedProcess -StartInfo $start -ArtifactDirectory $artifact -AdmissionFile $admission -DeadlineSeconds ([Math]::Max(180,$Seconds+60))}
finally{if($held){$mutex.ReleaseMutex()};$mutex.Dispose();Write-DocViewScenarioJson (Join-Path $artifact 'invocation-release.json') ([pscustomobject]@{MutexReturned=$held;SharedAdmission=$false})}
