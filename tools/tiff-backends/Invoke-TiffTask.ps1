#requires -Version 5.1
[CmdletBinding()]
param([Parameter(Mandatory)][ValidateSet('Bootstrap','NativeShim','Build','Test','Publish','BuildGui','Gui','InvalidSelection','CorpusSmoke')][string]$Case,
 [ValidateSet('Managed','Native')][string]$Backend='Managed',
 [Parameter(Mandatory)][string]$ArtifactDirectory,
 [string]$Destination,[string]$Filter='FullyQualifiedName~ImagingTests',[string]$WorkerExecutable,[string]$ExistingFixture,[string]$CorpusDirectory,
 [ValidateRange(30,1800)][int]$DeadlineSeconds=600,[string]$AdmissionFile,[switch]$Persistent)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$artifact=[IO.Path]::GetFullPath($ArtifactDirectory)
$privateArtifacts=[IO.Path]::GetFullPath((Join-Path $root '../artifacts')).TrimEnd('\')+'\'
$ownedArtifacts=$artifact.StartsWith($privateArtifacts,[StringComparison]::OrdinalIgnoreCase) -and $artifact.Substring($privateArtifacts.Length) -match '^DocView-A-NativeTiff-[a-f0-9]{32}\\'
if(-not $ownedArtifacts -and -not $artifact.StartsWith([IO.Path]::GetTempPath().TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'PRIVATE_OWNED_EVIDENCE_REQUIRED'}
if($AdmissionFile){
 $timer=[Diagnostics.Stopwatch]::StartNew()
 while(-not [IO.File]::Exists($AdmissionFile)){if($timer.Elapsed.TotalSeconds -gt 30){exit 2};Start-Sleep -Milliseconds 20}
 Set-Location -LiteralPath $root
 switch($Case){
  CorpusSmoke { & (Join-Path $PSScriptRoot 'Invoke-CorpusSmoke.ps1') -WorkerExecutable $WorkerExecutable -ArtifactDirectory $artifact -CorpusDirectory $CorpusDirectory -Backend $Backend -Persistent:$Persistent; $global:LASTEXITCODE=0 }
  InvalidSelection {
   $buildOutput=& dotnet build src/DocView.Imaging.Contracts/DocView.Imaging.Contracts.csproj -c Release -m:1 --disable-build-servers -p:UseSharedCompilation=false -p:DocViewTiffBackend=Invalid -v:minimal 2>&1
   if($LASTEXITCODE -eq 0 -or ($buildOutput -join [Environment]::NewLine) -notmatch 'DocViewTiffBackend must be Managed or Native'){throw 'INVALID_BACKEND_WAS_NOT_REJECTED'}
   [IO.File]::WriteAllText((Join-Path $artifact 'invalid-selection-build.txt'),($buildOutput -join [Environment]::NewLine))
   $global:LASTEXITCODE=0
  }
  Bootstrap { & (Join-Path $PSScriptRoot 'Bootstrap-Native.ps1') }
  NativeShim { & (Join-Path $PSScriptRoot 'Build-NativeShim.ps1') }
  Build { & dotnet build src/DocView.Presentation.Wpf/DocView.Presentation.Wpf.csproj -c Release -m:1 --disable-build-servers -p:UseSharedCompilation=false ('-p:DocViewTiffBackend='+$Backend) -v:minimal }
  BuildGui { & dotnet build tools/tiff-backends/GuiProof/DocView.Tiff.GuiProof.csproj -c Release -m:1 --disable-build-servers -p:UseSharedCompilation=false ('-p:DocViewTiffBackend='+$Backend) -v:minimal }
  Gui {
   $proof=Join-Path $PSScriptRoot ('GuiProof/bin/tiff/'+$Backend+'/Release/net10.0-windows/DocView.Tiff.GuiProof.exe')
   $worker=if($WorkerExecutable){[IO.Path]::GetFullPath($WorkerExecutable)}else{Join-Path $root ('src/DocView.Imaging.Worker/bin/tiff/'+$Backend+'/Release/net10.0/win-x64/DocView.Imaging.Worker.exe')}
   if($ExistingFixture){ & $proof $artifact $worker (Get-FileHash -LiteralPath $worker).Hash $Backend $ExistingFixture }
   else { & $proof $artifact $worker (Get-FileHash -LiteralPath $worker).Hash $Backend }
  }
  Test { & dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release -m:1 --disable-build-servers -p:UseSharedCompilation=false ('-p:DocViewTiffBackend='+$Backend) --filter $Filter --logger 'trx;LogFileName=targeted.trx' --results-directory $artifact -v:minimal }
  Publish { & (Join-Path $root 'tools/Publish-DocViewStand.ps1') -Destination $Destination -SharedRuntime -DocViewTiffBackend $Backend }
 }
 $taskExitCode=$LASTEXITCODE
 # MSVC's telemetry uploader can survive cl/link. It owns no build output.
 # Only the supervisor's retained invocation descendants are eligible for cleanup.
 $identityFile=Join-Path $artifact 'owned-runtime-identities.json'
 $cleanup=@()
 if(Test-Path -LiteralPath $identityFile){
  $identities=Get-Content -LiteralPath $identityFile -Raw | ConvertFrom-Json
  $session=(Get-Process -Id $PID).SessionId
  foreach($identity in $identities){
   if($identity.Kind -ne 'Descendant' -or [IO.Path]::GetFileName($identity.Executable) -ine 'vctip.exe'){continue}
   $candidate=Get-Process -Id $identity.Id -ErrorAction SilentlyContinue
   if($candidate -and $candidate.StartTime.ToUniversalTime().Ticks -eq $identity.StartTimeUtcTicks -and $candidate.SessionId -eq $session -and $candidate.Path -eq $identity.Executable){
    $cleanup+=[pscustomobject]@{Id=$identity.Id;StartTimeUtcTicks=$identity.StartTimeUtcTicks;Reason='Owned MSVC telemetry uploader after completed build/test/publish';ExplicitTermination=$true}
    Stop-Process -InputObject $candidate -Force
   }
  }
 }
 [IO.File]::WriteAllText((Join-Path $artifact 'owned-compiler-telemetry-cleanup.json'),(ConvertTo-Json -InputObject @($cleanup) -Depth 3),[Text.UTF8Encoding]::new($false))
 if($taskExitCode -ne 0){exit 1};exit 0
}
if(Test-Path -LiteralPath $artifact){throw 'NEW_PRIVATE_TEMP_REQUIRED'}
$null=New-Item -ItemType Directory -Path $artifact
. (Join-Path $root 'tools/validation/post-merge/OwnedProcessIdentity.ps1')
. (Join-Path $root 'tools/Write-DocViewUiScenarioState.ps1')
$admission=Join-Path $artifact 'admitted'
foreach($value in @($PSCommandPath,$artifact,$admission,$Destination,$Filter,$WorkerExecutable,$ExistingFixture,$CorpusDirectory)){if($value -and $value.Contains('"')){throw 'LITERAL_ARGUMENTS_REQUIRED'}}
$arguments='-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "'+$PSCommandPath+'" -Case '+$Case+' -Backend '+$Backend+' -ArtifactDirectory "'+$artifact+'" -AdmissionFile "'+$admission+'" -Filter "'+$Filter+'"'
if($Destination){$arguments+=' -Destination "'+$Destination+'"'}
if($WorkerExecutable){$arguments+=' -WorkerExecutable "'+$WorkerExecutable+'"'}
if($ExistingFixture){$arguments+=' -ExistingFixture "'+$ExistingFixture+'"'}
if($CorpusDirectory){$arguments+=' -CorpusDirectory "'+$CorpusDirectory+'"'}
if($Persistent){$arguments+=' -Persistent'}
$start=[Diagnostics.ProcessStartInfo]::new((Join-Path $PSHOME 'powershell.exe'),$arguments)
$start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
$mutex=[Threading.Mutex]::new($false,('Local\DocView.Tiff.'+[guid]::NewGuid().ToString('N')))
$held=$false;$success=$false
try{$held=$mutex.WaitOne(0);if(-not $held){throw 'OWN_MUTEX_UNAVAILABLE'};$result=Invoke-DocViewOwnedProcess -StartInfo $start -ArtifactDirectory $artifact -AdmissionFile $admission -DeadlineSeconds $DeadlineSeconds;$success=$result.Success;$result}
finally{if($held){$mutex.ReleaseMutex()};$mutex.Dispose();Write-DocViewScenarioJson (Join-Path $artifact 'invocation-release.json') ([pscustomobject]@{MutexReturned=$held;Success=$success;SharedAdmission=$false})}
