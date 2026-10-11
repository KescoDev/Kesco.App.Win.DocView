#requires -Version 5.1
[CmdletBinding()]
param([Parameter(Mandatory)][ValidateSet('BuildRunner','Console','Filters','Route')][string]$Case,
 [Parameter(Mandatory)][string]$ArtifactDirectory,[string]$Route,[string]$NativePrinter,[ValidateRange(30,900)][int]$DeadlineSeconds=180)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$artifact=[IO.Path]::GetFullPath($ArtifactDirectory)
if(!$artifact.StartsWith([IO.Path]::GetTempPath().TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $artifact)){throw 'NEW_PRIVATE_TEMP_REQUIRED'}
$null=[IO.Directory]::CreateDirectory($artifact)
. (Join-Path $root 'tools/validation/post-merge/OwnedProcessIdentity.ps1')
. (Join-Path $root 'tools/Write-DocViewUiScenarioState.ps1')
$package=Join-Path $root 'src/DocView.Presentation.Wpf/bin/tiff/Managed/Release/net10.0-windows'
$admission=Join-Path $artifact 'admitted'
if($Case -eq 'BuildRunner'){
 $start=[Diagnostics.ProcessStartInfo]::new('dotnet','build tools/validation/gui-profiling-01/Runner/Runner.csproj -c Release -m:1 --disable-build-servers -p:UseSharedCompilation=false -v:minimal')
}elseif($Case -in @('Console','Filters')){
 $exe=Join-Path $root 'tools/validation/console-integration-02/Proof/bin/tiff/Managed/Release/net10.0-windows/DocView.Console02.Proof.exe'
 $worker=Join-Path $package 'ImagingWorker/DocView.Imaging.Worker.exe'
 $start=[Diagnostics.ProcessStartInfo]::new($exe,($Case+' "'+$artifact+'" "'+$worker+'" '+(Get-FileHash -LiteralPath $worker).Hash))
}else{
 $exe=Join-Path $root 'tools/validation/gui-profiling-01/Runner/bin/tiff/Managed/Release/net10.0-windows/Runner.exe'
 if(!$Route -or $Route.Contains('"')){throw 'EXACT_ROUTE_REQUIRED'}
 $start=[Diagnostics.ProcessStartInfo]::new($exe,('"'+$package+'" "'+$artifact+'" --none-- 1 "'+[IO.Path]::GetFullPath($Route)+'"'))
}
$start.WorkingDirectory=$root;$start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
if($NativePrinter){$start.EnvironmentVariables['DOCVIEW_NATIVE_PRINTER']=$NativePrinter}
$mutex=[Threading.Mutex]::new($false,('Local\DocView.R46.'+[guid]::NewGuid().ToString('N')));$held=$false;$success=$false
try{$held=$mutex.WaitOne(0);if(!$held){throw 'OWN_MUTEX_UNAVAILABLE'};$result=Invoke-DocViewOwnedProcess -StartInfo $start -ArtifactDirectory $artifact -AdmissionFile $admission -DeadlineSeconds $DeadlineSeconds;$success=$result.Success;$result}
finally{if($held){$mutex.ReleaseMutex()};$mutex.Dispose();Write-DocViewScenarioJson (Join-Path $artifact 'invocation-release.json') ([pscustomobject]@{MutexReturned=$held;Success=$success;SharedAdmission=$false})}
