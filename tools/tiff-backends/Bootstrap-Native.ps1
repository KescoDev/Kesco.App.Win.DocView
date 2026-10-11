#requires -Version 5.1
[CmdletBinding()]
param([switch]$PortableToolchain)
$ErrorActionPreference='Stop'
$cache=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../native/docview-tiff/obj/downloads'))
$null=New-Item -ItemType Directory -Path $cache -Force
$items=@(
 @{Name='llvm-mingw-20260908-ucrt-x86_64.zip';Url='https://github.com/mstorsjo/llvm-mingw/releases/download/20260908/llvm-mingw-20260908-ucrt-x86_64.zip';Sha256='1bcf74d06b724aeecaa6412ca85f5b26fb1da770e7cdcefa9263c9c5c3ad34b6'},
 @{Name='cmake-4.1.2-windows-x86_64.zip';Url='https://github.com/Kitware/CMake/releases/download/v4.1.2/cmake-4.1.2-windows-x86_64.zip';Sha256='82730741149681597510a4bc7095da1460b472dac24eaf9c23ad7440f47753ab'},
 @{Name='tiff-4.7.2.tar.gz';Url='https://download.osgeo.org/libtiff/tiff-4.7.2.tar.gz';Sha256='672bd7d10aee4606171afb864f3570b83340f6a33e2c186dc0512f7145ffdf6a'},
 @{Name='zlib-1.3.1.tar.gz';Url='https://zlib.net/fossils/zlib-1.3.1.tar.gz';Sha256='9a93b2b7dfdac77ceba5a558a580e74667dd6fede4585b91eefb60f03b72df23'},
 @{Name='libjpeg-turbo-3.1.1.tar.gz';Url='https://github.com/libjpeg-turbo/libjpeg-turbo/releases/download/3.1.1/libjpeg-turbo-3.1.1.tar.gz';Sha256='aadc97ea91f6ef078b0ae3a62bba69e008d9a7db19b34e4ac973b19b71b4217c'}
)
foreach($item in $items){
 if($item.Name.StartsWith('llvm-mingw-') -and -not $PortableToolchain){continue}
 $path=Join-Path $cache $item.Name
 if(-not(Test-Path -LiteralPath $path)){Invoke-WebRequest -UseBasicParsing -Uri $item.Url -OutFile $path -TimeoutSec 120}
 $hash=(Get-FileHash -LiteralPath $path).Hash.ToLowerInvariant()
 if($item.Sha256 -and $hash -ne $item.Sha256){throw ('SOURCE_HASH_MISMATCH: '+$item.Name)}
 [pscustomobject]@{Name=$item.Name;Sha256=$hash;Url=$item.Url}|ConvertTo-Json -Compress
 $extracted=Join-Path $cache ($item.Name -replace '\.zip$|\.tar\.gz$','')
 if(-not(Test-Path -LiteralPath $extracted)){& tar -xf $path -C $cache;if($LASTEXITCODE -ne 0){throw ('EXTRACTION_FAILED: '+$item.Name)}}
}
