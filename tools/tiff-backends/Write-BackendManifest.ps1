#requires -Version 5.1
[CmdletBinding()]
param([Parameter(Mandatory)][string]$PackageDirectory,[Parameter(Mandatory)][ValidateSet('Managed','Native')][string]$RequestedBackend)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath($PackageDirectory).TrimEnd('\')
$target=$root+'.tiff-manifest.json'
if(Test-Path -LiteralPath $target){throw 'BACKEND_MANIFEST_REQUIRES_NEW_FILE'}
$receipt=Get-Content -LiteralPath (Join-Path $root 'publish-receipt.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$inventory=Get-Content -LiteralPath (Join-Path $root 'package-manifest.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$worker=Join-Path $root 'ImagingWorker/DocView.Imaging.Worker.exe'
$start=[Diagnostics.ProcessStartInfo]::new($worker,'--tiff-backend-v1-stdio')
$start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.RedirectStandardInput=$true;$start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
$process=[Diagnostics.Process]::Start($start);$identityTicks=$process.StartTime.ToUniversalTime().Ticks;$identityPid=$process.Id
$errors=$process.StandardError.ReadToEndAsync()
function Read-Exact([IO.Stream]$Stream,[byte[]]$Buffer){
 $offset=0
 while($offset -lt $Buffer.Length){
  $read=$Stream.ReadAsync($Buffer,$offset,$Buffer.Length-$offset)
  if(-not $read.Wait(15000)){throw 'BACKEND_IDENTITY_READ_TIMEOUT'}
  $count=$read.GetAwaiter().GetResult();if($count -le 0){throw 'BACKEND_IDENTITY_TRUNCATED'};$offset+=$count
 }
}
try{
 $process.StandardInput.Close()
 $prefix=New-Object byte[] 4;Read-Exact $process.StandardOutput.BaseStream $prefix
 $length=[BitConverter]::ToInt32($prefix,0);if($length -lt 1 -or $length -gt 8192){throw 'BACKEND_IDENTITY_FRAME_INVALID'}
 $bytes=New-Object byte[] $length;Read-Exact $process.StandardOutput.BaseStream $bytes
 $identity=[Text.Encoding]::UTF8.GetString($bytes) | ConvertFrom-Json
 if(-not $process.WaitForExit(15000)){throw 'BACKEND_IDENTITY_TIMEOUT'}
 if($process.ExitCode -ne 0 -or $identity.Backend -ne $RequestedBackend){throw 'COMPILED_BACKEND_MISMATCH'}
 $null=$errors.GetAwaiter().GetResult()
 if($RequestedBackend -eq 'Native' -and ($identity.NativeAbi -ne 1 -or $identity.LibraryVersion -notmatch '4\.7\.2')){throw 'NATIVE_IDENTITY_MISMATCH'}
}finally{
 if(-not $process.HasExited -and $process.StartTime.ToUniversalTime().Ticks -eq $identityTicks){$process.Kill();$null=$process.WaitForExit(10000)}
 $process.Dispose()
}
$files=@($inventory.Files)+@([pscustomobject]@{Path='package-manifest.json';Sha256=(Get-FileHash -LiteralPath (Join-Path $root 'package-manifest.json')).Hash})
$nativeAssets=@($files | Where-Object {$_.Path -match '(^|/)DocView\.Tiff\.Native\.dll$'})
if($RequestedBackend -eq 'Native'){
 if($nativeAssets.Count -ne 1 -or $nativeAssets[0].Path -ne 'ImagingWorker/DocView.Tiff.Native.dll'){throw 'NATIVE_ASSET_MUST_BE_WORKER_ONLY'}
}elseif($nativeAssets.Count){throw 'MANAGED_PACKAGE_CONTAINS_NATIVE_TIFF'}
$nativeBuild=$null
if($RequestedBackend -eq 'Native'){
 $buildReceipt=Join-Path $PSScriptRoot '../../native/docview-tiff/obj/Native/Release/win-x64/msvc2022/build-receipt.json'
 $nativeBuild=Get-Content -LiteralPath $buildReceipt -Raw -Encoding UTF8 | ConvertFrom-Json
 if($nativeBuild.NativeDllSha256 -ne (Get-FileHash -LiteralPath (Join-Path $root 'ImagingWorker/DocView.Tiff.Native.dll')).Hash){throw 'NATIVE_BUILD_RECEIPT_MISMATCH'}
}
$manifest=[ordered]@{
 SchemaVersion=1;SourceCommit=[string]$receipt.SourceBaselineCommit;SourceTree=[string]$receipt.SourceTree;Dirty=$false
 Configuration='Release';RuntimeIdentifier='win-x64';SdkVersion=[string]$receipt.SdkVersion;RuntimeVersion=[string]$receipt.RuntimeVersion
 PackageMode=$(if($receipt.SystemRuntime){'SystemRuntime'}elseif($receipt.PrivateSharedRuntime){'PrivateSharedRuntime'}else{'SelfContained'})
 RequestedTiffBackend=$RequestedBackend;CompiledTiffBackend=[string]$identity.Backend;NativeAbi=$identity.NativeAbi;LibraryVersion=[string]$identity.LibraryVersion
 NativeBuild=$nativeBuild
 CodecBuildOptions=[ordered]@{AvailableCodecs=@($identity.AvailableCodecs);NativeStaticDependencies=($RequestedBackend -eq 'Native');JpegSimd=$(if($RequestedBackend -eq 'Native'){$false}else{$null});NativeSingleAllocationBytes=$(if($RequestedBackend -eq 'Native'){67108864}else{$null});NativeCumulatedAllocationBytes=$(if($RequestedBackend -eq 'Native'){134217728}else{$null})}
 Files=$files
 Capabilities=[ordered]@{Read='Selected codec, classic TIFF';Inspect='Selected codec directory/tag API';Preview='Shared bounded transforms; selected RGBA strip/tile decoding';NativeSamples='Selected unsigned sample strip/tile decode, preserved precision';Encode='Selected codec, bounded tile writes/Deflate physical editing';Prepare='Shared sealed source/policy/container, selected codec operations';Reopen='Selected codec, independent BitMiracle oracle in tests';Convert='Existing TIFF/PDF/raster bridges';Annotations='Shared Wang parsing/policy; typed selected writer field';CommonRawCopy='Shared classic TIFF raw chunk/container and byte-exact whole-source passthrough; not native encode';BigTiff='Unsupported';ColorManagement='No capability expansion'}
 MeasurementSchemaVersion=1
 Measurements=[ordered]@{Stages=@('MetadataDirectory','ReadDecodeCombined','TransformResampleWithDecode','AnnotationComposition','Encode','WorkerTotal');Units='Stopwatch ticks/frequency';NestedDurationsAdditive=$false;Missing='Per-operation explicit stage names; no zero placeholder';Transport='Optional v1 typed length-prefixed JSON extension; binary stdout only';Correlation='Worker operation ID and PID/start-time; GUI render logger EventId 2104';IoDecode='Combined, not independently measured'}
 PackageArchiveSha256=(Get-FileHash -LiteralPath ($root+'.zip')).Hash
 PackageManifestSha256=(Get-FileHash -LiteralPath (Join-Path $root 'package-manifest.json')).Hash
 WorkerIdentityPid=$identityPid
 WorkerIdentityStartUtcTicks=$identityTicks
 Acceptance='Correctness evidence is separate; no production/performance acceptance inferred from this manifest'
}
[IO.File]::WriteAllText($target,($manifest | ConvertTo-Json -Depth 8),[Text.UTF8Encoding]::new($false))
[IO.File]::WriteAllText($target+'.sha256',(Get-FileHash -LiteralPath $target).Hash+'  '+[IO.Path]::GetFileName($target)+[Environment]::NewLine)
Write-Output $target
