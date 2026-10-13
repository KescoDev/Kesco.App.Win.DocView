#requires -Version 5.1
[CmdletBinding()]
param([ValidateSet('Build','Tests','Worker','A59')][string]$Mode='Tests',
 [ValidateSet('Managed','Native')][string]$Backend='Managed',
 [Parameter(Mandatory)][string]$ArtifactDirectory,[string]$AdmissionFile)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$artifact=[IO.Path]::GetFullPath($ArtifactDirectory)
if(-not $artifact.StartsWith([IO.Path]::GetTempPath().TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'PRIVATE_TEMP_REQUIRED'}
if($AdmissionFile){
 $watch=[Diagnostics.Stopwatch]::StartNew()
 while(-not [IO.File]::Exists($AdmissionFile)){if($watch.Elapsed.TotalSeconds -gt 30){exit 2};Start-Sleep -Milliseconds 20}
 Set-Location -LiteralPath $root
 $common=@('-c','Release','-m:1','--disable-build-servers','-p:UseSharedCompilation=false','-p:DocViewSkipPublishedWorkers=true','-p:GenerateDocumentationFile=false',('-p:DocViewTiffBackend='+$Backend),'-v:minimal')
 switch($Mode){
  'Build'{ & dotnet build src/DocView.Presentation.Wpf/DocView.Presentation.Wpf.csproj @common }
  'Worker'{ & dotnet build src/DocView.Imaging.Worker/DocView.Imaging.Worker.csproj @common -r win-x64 }
  'A59'{ & dotnet test tests/DocView.Tests/DocView.Tests.csproj @common --filter 'ImageDisplay59Tests|Ui59NavigationTests|PreviewNavigation57Tests|DocumentFullPageCacheTests|DocumentSessionBudgetTests|SignatureOverlayRefresh57Tests' --logger 'trx;LogFileName=a59.trx' --results-directory $artifact }
  'Tests'{ & dotnet test tests/DocView.Tests/DocView.Tests.csproj @common --filter 'ImageDisplay59Tests|Ui59NavigationTests|PreviewTests|PreviewNavigation57Tests|ThumbnailSql56Tests|DocumentFullPageCacheTests|DocumentViewerContentTests|PageReadEfficiencyTests|SignatureOverlayRefresh57Tests|DocumentSessionBudgetTests|DocumentEditingSessionTests|PreviewDetailTests' --logger 'trx;LogFileName=a59.trx' --results-directory $artifact }
 }
 exit $LASTEXITCODE
}
if(Test-Path -LiteralPath $artifact){throw 'NEW_PRIVATE_TEMP_REQUIRED'}
$null=New-Item -ItemType Directory -Path $artifact
. (Join-Path $root 'tools/validation/post-merge/OwnedProcessIdentity.ps1')
. (Join-Path $root 'tools/Write-DocViewUiScenarioState.ps1')
$admission=Join-Path $artifact 'admitted'
foreach($literal in @($PSCommandPath,$artifact,$admission)){if($literal.Contains('"')){throw 'LITERAL_ARGUMENT_REQUIRED'}}
$arguments='-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "'+$PSCommandPath+'" -Mode '+$Mode+' -Backend '+$Backend+' -ArtifactDirectory "'+$artifact+'" -AdmissionFile "'+$admission+'"'
$start=[Diagnostics.ProcessStartInfo]::new((Join-Path $PSHOME 'powershell.exe'),$arguments)
$start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
$mutex=[Threading.Mutex]::new($false,('Local\DocView.A59.'+[guid]::NewGuid().ToString('N')))
$held=$false
try{$held=$mutex.WaitOne(0);if(-not $held){throw 'OWN_MUTEX_UNAVAILABLE'};Invoke-DocViewOwnedProcess -StartInfo $start -ArtifactDirectory $artifact -AdmissionFile $admission -DeadlineSeconds 300}
finally{if($held){$mutex.ReleaseMutex()};$mutex.Dispose();Write-DocViewScenarioJson (Join-Path $artifact 'invocation-release.json') ([pscustomobject]@{MutexReturned=$held;SharedAdmission=$false;Mode=$Mode;Backend=$Backend})}
