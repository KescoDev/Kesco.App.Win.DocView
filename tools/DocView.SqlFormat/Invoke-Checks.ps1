#requires -Version 5.1
[CmdletBinding()]
param([ValidateSet('Build','Tests','Source')][string]$Mode,
 [Parameter(Mandatory)][string]$ArtifactDirectory,[string]$AdmissionFile)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$artifact=[IO.Path]::GetFullPath($ArtifactDirectory)
if(-not $artifact.StartsWith([IO.Path]::GetTempPath().TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'PRIVATE_TEMP_REQUIRED'}
if($AdmissionFile){
 $watch=[Diagnostics.Stopwatch]::StartNew()
 while(-not [IO.File]::Exists($AdmissionFile)){if($watch.Elapsed.TotalSeconds -gt 30){exit 2};Start-Sleep -Milliseconds 20}
 Set-Location -LiteralPath $root
 $common=@('-c','Release','-m:1','--disable-build-servers','-p:UseSharedCompilation=false','-p:DocViewSkipPublishedWorkers=true','-p:GenerateDocumentationFile=false','-v:minimal')
 switch($Mode){
  'Build'{ & dotnet build src/DocView.Presentation.Wpf/DocView.Presentation.Wpf.csproj @common }
  'Tests'{ & dotnet test tests/DocView.Tests/DocView.Tests.csproj @common --filter 'SqlTextFormattingTests|SqlBudget53Tests|DatabaseActivityTests|DatabaseAwareDeadlineTests|ArchiveCopySqlContractTests|CapturedMessageSelectionTests|CatalogSettingsBoundaryTests|DocumentLinkPatternTests|DocumentReleaseContractsTests|DocumentReleasePersistenceTests|ExternalFolderNavigationTests|FaxDesktopRemediationTests|FaxPreferenceTests|FaxRecipientTests|Incident48DatabaseAddressTests|LegacyDatabaseConfigurationTests|LegacyHelpTests|LegacyLaunchChoiceTests|MailConversationSourceTests|ManagementDiagnosticsTests|ManagementFilterTests|MessageSettingsTests|NativeFaxSenderContractTests|OperatorLanguageTests|OperatorRoleRoutingTests|OriginalNonQueryLifetimeTests|OriginalScalarReadBoundaryTests|PersistenceTests|RawFilePolicyTests|ReportConfigurationSourceTests|RuntimeDatabaseRolesTests|SharedMembershipBoundaryTests|SqlBusinessAuditTests|SqlClientWorkstationTests|SqlFaxContractTests|SqlNativeArchiveMutationTests|SqlNativeDocumentSaveRepositoryTests|SqlNativeFaxAccessTests|SqlPrintAuditTests|SqlProducerDiagnosticTests|SqlReceiptBudget54Tests|StampCatalogSqlContractTests|ThumbnailSql56Tests|WorkflowPreferenceTests' --logger 'trx;LogFileName=sql-format.trx' --results-directory $artifact }
  'Source'{ & dotnet run --project tools/DocView.SqlFormat/DocView.SqlFormat.csproj -c Release -p:UseSharedCompilation=false -p:GenerateDocumentationFile=false -- $root }
 }
 exit $LASTEXITCODE
}
if(Test-Path -LiteralPath $artifact){throw 'NEW_PRIVATE_TEMP_REQUIRED'}
$null=New-Item -ItemType Directory -Path $artifact
. (Join-Path $root 'tools/validation/post-merge/OwnedProcessIdentity.ps1')
. (Join-Path $root 'tools/Write-DocViewUiScenarioState.ps1')
$admission=Join-Path $artifact 'admitted'
foreach($literal in @($PSCommandPath,$artifact,$admission)){if($literal.Contains('"')){throw 'LITERAL_ARGUMENT_REQUIRED'}}
$arguments='-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "'+$PSCommandPath+'" -Mode '+$Mode+' -ArtifactDirectory "'+$artifact+'" -AdmissionFile "'+$admission+'"'
$start=[Diagnostics.ProcessStartInfo]::new((Join-Path $PSHOME 'powershell.exe'),$arguments)
$start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
$mutex=[Threading.Mutex]::new($false,('Local\DocView.SqlFormat.'+[guid]::NewGuid().ToString('N')))
$held=$false
try{$held=$mutex.WaitOne(0);if(-not $held){throw 'OWN_MUTEX_UNAVAILABLE'};Invoke-DocViewOwnedProcess -StartInfo $start -ArtifactDirectory $artifact -AdmissionFile $admission -DeadlineSeconds 300}
finally{if($held){$mutex.ReleaseMutex()};$mutex.Dispose();Write-DocViewScenarioJson (Join-Path $artifact 'invocation-release.json') ([pscustomobject]@{MutexReturned=$held;SharedAdmission=$false;Mode=$Mode})}
