#requires -Version 5.1
#requires -RunAsAdministrator
[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
if(-not(Get-Command choco.exe -ErrorAction SilentlyContinue)){throw 'Chocolatey is not installed.'}
$restartNeeded=$false
function Install-ChocoPackage([string[]]$PackageArguments){
 & choco.exe install @PackageArguments -y --no-progress
 $code=$LASTEXITCODE
 if($code -notin @(0,1641,3010)){throw ('Chocolatey failed with exit code '+$code)}
 if($code -in @(1641,3010)){$script:restartNeeded=$true}
}
Install-ChocoPackage @('visualstudio2022buildtools')
Install-ChocoPackage @('visualstudio2022-workload-vctools','--package-parameters','--includeRecommended')
Install-ChocoPackage @('cmake.install','ninja')
Write-Host 'Installed MSVC C/C++ build workload (recommended Windows SDK components), CMake and Ninja.'
Write-Host 'Open a new PowerShell window to refresh PATH. cl.exe is available through the VS developer environment.'
if($restartNeeded){Write-Host 'An installer reported that a Windows restart is required. This script does not restart Windows.'}
