#requires -Version 5.1
[CmdletBinding()]
param([ValidateSet('Debug','Release')][string]$Configuration='Release', [ValidateSet('win-x64')][string]$RuntimeIdentifier='win-x64')
$ErrorActionPreference='Stop'
$env:MSBUILDDISABLENODEREUSE='1'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../native/docview-tiff'))
$cache=Join-Path $root 'obj/downloads'
& (Join-Path $PSScriptRoot 'Bootstrap-Native.ps1')
$cmake=Join-Path $cache 'cmake-4.1.2-windows-x86_64/bin/cmake.exe'
$vswhere=Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
$vs=(& $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath)
if(-not $vs){throw 'MSVC_X64_NOT_INSTALLED: run Install-NativePrerequisites.ps1'}
$base=Join-Path $root ('obj/Native/'+$Configuration+'/'+$RuntimeIdentifier+'/msvc2022')
$prefix=Join-Path $base 'deps'
$crt=if($Configuration -eq 'Debug'){'MultiThreadedDebug'}else{'MultiThreaded'}
function Invoke-CMake([string[]]$Arguments){
 $Arguments=@($Arguments | ForEach-Object {$_.Replace('\','/')})
 $previous=$ErrorActionPreference
 try{$ErrorActionPreference='Continue';& $cmake @Arguments;$code=$LASTEXITCODE}finally{$ErrorActionPreference=$previous}
 if($code -ne 0){throw ('CMAKE_FAILED: '+($Arguments -join ' '))}
}
function Configure([string]$Source,[string]$Build,[string[]]$Options){
 Invoke-CMake (@('-S',$Source,'-B',$Build,'-G','Visual Studio 17 2022','-A','x64',('-DCMAKE_GENERATOR_INSTANCE='+$vs),('-DCMAKE_MSVC_RUNTIME_LIBRARY='+$crt),('-DCMAKE_INSTALL_PREFIX='+$prefix),'-DCMAKE_POLICY_DEFAULT_CMP0091=NEW')+$Options)
}
Configure (Join-Path $cache 'zlib-1.3.1') (Join-Path $base 'zlib') @('-DZLIB_BUILD_EXAMPLES=OFF')
Invoke-CMake @('--build',(Join-Path $base 'zlib'),'--config',$Configuration,'--target','zlibstatic','--parallel','2')
Configure (Join-Path $cache 'libjpeg-turbo-3.1.1') (Join-Path $base 'jpeg') @('-DENABLE_SHARED=OFF','-DENABLE_STATIC=ON','-DWITH_TURBOJPEG=OFF','-DWITH_SIMD=OFF')
Invoke-CMake @('--build',(Join-Path $base 'jpeg'),'--config',$Configuration,'--target','jpeg-static','--parallel','2')
$zlib=Join-Path $base ('zlib/'+$Configuration+'/zlibstatic.lib')
$jpeg=Join-Path $base ('jpeg/'+$Configuration+'/jpeg-static.lib')
Configure $root (Join-Path $base 'shim') @(
 ('-DDOCVIEW_SOURCE_CACHE='+$cache),('-DZLIB_LIBRARY='+$zlib),('-DZLIB_INCLUDE_DIR='+ (Join-Path $cache 'zlib-1.3.1')),
 ('-DJPEG_LIBRARY='+$jpeg),('-DJPEG_INCLUDE_DIR='+ (Join-Path $cache 'libjpeg-turbo-3.1.1/src')),
 ('-DCMAKE_C_FLAGS=/I"'+(Join-Path $base 'zlib')+'" /I"'+(Join-Path $base 'jpeg')+'"'))
Invoke-CMake @('--build',(Join-Path $base 'shim'),'--config',$Configuration,'--target','DocViewTiffNative','--parallel','2')
$dll=Join-Path $base ('shim/'+$Configuration+'/DocView.Tiff.Native.dll')
if(-not(Test-Path -LiteralPath $dll)){throw 'NATIVE_SHIM_MISSING'}
$toolset=Get-ChildItem -LiteralPath (Join-Path $vs 'VC/Tools/MSVC') -Directory | Sort-Object Name -Descending | Select-Object -First 1
$compiler=Join-Path $toolset.FullName 'bin/Hostx64/x64/cl.exe'
$sdk=Select-String -LiteralPath (Join-Path $base 'shim/DocViewTiffNative.vcxproj') -Pattern '<WindowsTargetPlatformVersion>([^<]+)</WindowsTargetPlatformVersion>' | ForEach-Object {$_.Matches[0].Groups[1].Value}
$sources=@('tiff-4.7.2.tar.gz','zlib-1.3.1.tar.gz','libjpeg-turbo-3.1.1.tar.gz','cmake-4.1.2-windows-x86_64.zip') | ForEach-Object {
 [pscustomobject]@{Archive=$_;Sha256=(Get-FileHash -LiteralPath (Join-Path $cache $_)).Hash}
}
$buildReceipt=[ordered]@{SchemaVersion=1;Generator='Visual Studio 17 2022';Architecture='x64';Configuration=$Configuration;RuntimeIdentifier=$RuntimeIdentifier;CompilerFileVersion=[string](Get-Item -LiteralPath $compiler).VersionInfo.FileVersion;MsvcToolset=[string]$toolset.Name;WindowsSdkVersion=[string]$sdk;CMakeVersion='4.1.2';Crt=$crt;JpegSimd=$false;Sources=@($sources);NativeDllSha256=(Get-FileHash -LiteralPath $dll).Hash}
[IO.File]::WriteAllText((Join-Path $base 'build-receipt.json'),($buildReceipt | ConvertTo-Json -Depth 5),[Text.UTF8Encoding]::new($false))
Write-Output $dll
