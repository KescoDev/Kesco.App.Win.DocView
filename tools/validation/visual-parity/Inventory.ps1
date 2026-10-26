[CmdletBinding()]
param([string]$OutputPath=(Join-Path $PSScriptRoot 'toolchain.json'))
$ErrorActionPreference='Stop'
$lock=Get-Content (Join-Path $PSScriptRoot 'Inspector/packages.lock.json') -Raw|ConvertFrom-Json
$framework=$lock.dependencies.PSObject.Properties.Value
$packages=@('FlaUI.Core','FlaUI.UIA2','FlaUI.UIA3')|ForEach-Object{
 $id=$_.ToLowerInvariant();$package=$framework.$_
 $file=Join-Path $env:USERPROFILE ('.nuget/packages/'+$id+'/5.0.0/'+$id+'.5.0.0.nupkg')
 [ordered]@{id=$_;version=$package.resolved;source=('https://www.nuget.org/packages/'+$_+'/5.0.0');nupkgSha512=[Convert]::ToBase64String([Security.Cryptography.SHA512]::HashData([IO.File]::ReadAllBytes($file)));nugetLockContentHash=$package.contentHash}
}
$fonts=@('segoeui.ttf','tahoma.ttf','arial.ttf','micross.ttf')|ForEach-Object{
 $file=Join-Path $env:WINDIR ('Fonts/'+$_)
 if(Test-Path -LiteralPath $file){[ordered]@{file=$_;version=(Get-Item -LiteralPath $file).VersionInfo.FileVersion;sha256=(Get-FileHash -LiteralPath $file).Hash}}
}
$theme=Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize'
$windows=Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
$vswhere=Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
$vs=@(& $vswhere -products Microsoft.VisualStudio.Product.Community Microsoft.VisualStudio.Product.Professional Microsoft.VisualStudio.Product.Enterprise -format json|ConvertFrom-Json)
$nodeRoot=Join-Path $env:LOCALAPPDATA 'DocViewDevTools/node-v24.22.1-win-x64';$node=Join-Path $nodeRoot 'node.exe';$npm=Join-Path $nodeRoot 'node_modules/npm/bin/npm-cli.js'
$npmLock=Get-Content (Join-Path $PSScriptRoot 'package-lock.json') -Raw|ConvertFrom-Json -AsHashtable
$manifest=[ordered]@{
 capturedUtc=[DateTime]::UtcNow.ToString('O')
 node=[ordered]@{version=(& $node --version);lts='Krypton';npm=(& $node $npm --version);source='https://nodejs.org/dist/v24.22.1/node-v24.22.1-win-x64.zip';checksumSource='https://nodejs.org/dist/v24.22.1/SHASUMS256.txt';archiveSha256=(Get-FileHash ($nodeRoot+'.zip')).Hash;authenticode=(Get-AuthenticodeSignature $node).Status.ToString();signer=(Get-AuthenticodeSignature $node).SignerCertificate.Subject;installRoot='%LOCALAPPDATA%/DocViewDevTools/node-v24.22.1-win-x64';globalPathChanged=$false}
 flaUi=$packages
 npmPackages=@('pixelmatch','pngjs')|ForEach-Object{$p=$npmLock.packages.('node_modules/'+$_);[ordered]@{id=$_;version=$p.version;source=$p.resolved;integrity=$p.integrity}}
 existingTools=[ordered]@{visualStudio=@($vs|ForEach-Object{[ordered]@{name=$_.displayName;version=$_.installationVersion;xamlDiagnosticsInstalled=(Test-Path (Join-Path $_.installationPath 'Common7/IDE/CommonExtensions/Microsoft/XamlDiagnostics'));uiExercised=$false}});inspect=[ordered]@{path='C:/Program Files (x86)/Windows Kits/10/bin/10.0.26100.0/x64/inspect.exe';installed=(Test-Path 'C:/Program Files (x86)/Windows Kits/10/bin/10.0.26100.0/x64/inspect.exe');version=(Get-Item 'C:/Program Files (x86)/Windows Kits/10/bin/10.0.26100.0/x64/inspect.exe').VersionInfo.FileVersion};snoop='Not needed; existing VS diagnostics reused';accessibilityInsights='Not needed; SDK Inspect reused'}
 environment=[ordered]@{registryProductName=$windows.ProductName;displayVersion=$windows.DisplayVersion;build=$windows.CurrentBuildNumber;revision=$windows.UBR;osVersion=[Environment]::OSVersion.Version.ToString();culture=(Get-Culture).Name;uiCulture=(Get-UICulture).Name;AppsUseLightTheme=$theme.AppsUseLightTheme;SystemUsesLightTheme=$theme.SystemUsesLightTheme;physicalDpi='Record only from actual target passport; desktop access and 100/150 percent matrix are separate gates'}
 fonts=$fonts
 sourceHead=(git -C $PSScriptRoot rev-parse HEAD)
 productDependenciesChanged=$false
}
$manifest|ConvertTo-Json -Depth 10|Set-Content -LiteralPath $OutputPath -Encoding utf8
