#requires -Version 5.1
<#
.SYNOPSIS
Creates a Windows x64 test distribution in a new, separate directory.
.DESCRIPTION
The main WPF executable is single-file. SystemRuntime uses the installed global
.NET Desktop Runtime; SharedRuntime supplies a private runtime. With neither
option each process has an independent self-contained runtime. Native CEF
resources and subprocesses remain physical files; no trimming or compatibility
mode extraction of all assemblies is used. This is a migration-stand publication,
not a production installer or a claim of complete functional parity.
The script refuses an existing non-empty destination and never removes files.
#>
[CmdletBinding()]
param(
    [string]$Destination = (Join-Path 'C:\docView_migration\publish' ('DocView-win-x64-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))),
    [switch]$UncompressedMain,
    [switch]$SharedRuntime,
    [switch]$SystemRuntime,
    [switch]$IncludeBrowserHost,
    [switch]$IncludeDeployment,
    [switch]$IncludeDeploymentProbe,
    [ValidateSet('Managed','Native')][string]$DocViewTiffBackend='Managed',
    [ValidatePattern('^10\.0\.\d+$')][string]$RuntimeVersion,
    [ValidatePattern('^[0-9a-f]{40}$')][string]$ExpectedSourceCommit
)
$ErrorActionPreference = 'Stop'
if($SystemRuntime -and $SharedRuntime){throw 'Choose either system or private shared runtime.'}
$checkout = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$sourceCommit = (& git -C $checkout rev-parse HEAD).Trim()
if($LASTEXITCODE -ne 0){throw 'Source provenance unavailable.'}
$sourceTree = (& git -C $checkout rev-parse 'HEAD^{tree}').Trim()
if($ExpectedSourceCommit -and $sourceCommit -ne $ExpectedSourceCommit){throw 'Source commit changed.'}
if(@(& git -C $checkout status --porcelain --untracked-files=no).Count){throw 'Release candidate requires clean tracked source.'}
$sdkVersion = (& dotnet --version).Trim()
if(-not $runtimeVersion){$runtimeVersion = (& dotnet --list-runtimes | ForEach-Object { if ($_ -match '^Microsoft.NETCore.App (10\.0\.\d+) ') { [version]$Matches[1] } } | Sort-Object -Descending | Select-Object -First 1).ToString()}
$destinationPath = [IO.Path]::GetFullPath($Destination)
$zipPath=$destinationPath.TrimEnd('\')+'.zip'
foreach($adjacent in @($zipPath,($zipPath+'.sha256'),($destinationPath.TrimEnd('\')+'.manifest.sha256'),($destinationPath.TrimEnd('\')+'.tiff-manifest.json'),($destinationPath.TrimEnd('\')+'.tiff-manifest.json.sha256'))){
    if(Test-Path -LiteralPath $adjacent){throw 'Adjacent publication artifact already exists.'}
}
if ($destinationPath.StartsWith($checkout.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Use a separate destination outside the source checkout.'
}
if (Test-Path -LiteralPath $destinationPath) {
    $item = Get-Item -LiteralPath $destinationPath
    if (-not $item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or @(Get-ChildItem -LiteralPath $destinationPath -Force).Count) {
        throw 'Publication destination must be a new or empty ordinary directory.'
    }
}
$null = New-Item -ItemType Directory -Path $destinationPath -Force
$publishStaging = Join-Path ([IO.Path]::GetTempPath()) ('docview-publish-staging-' + [guid]::NewGuid().ToString('N'))
function Publish-Project([string]$RelativeProject, [string]$Output, [bool]$SingleFile) {
    # Shared project build cleanup can remove a previous publish output. Keep
    # the delivered files outside MSBuild's tracked publish directories.
    $projectOutput = Join-Path $publishStaging ([IO.Path]::GetFileNameWithoutExtension($RelativeProject))
    $contained = if($SharedRuntime -or $SystemRuntime){'false'}else{'true'}
    $arguments = @('publish', (Join-Path $checkout $RelativeProject), '-c', 'Release', '-r', 'win-x64',
        '--self-contained', $contained, ('-p:SelfContained=' + $contained), '-o', $projectOutput, '-m:1', '-v', 'minimal',
        '-p:PublishTrimmed=false', '-p:DebugType=embedded', '-p:DebugSymbols=false',
        '-p:GenerateDocumentationFile=false', '-p:DocViewSkipPublishedWorkers=true', '-p:DocViewStandPublish=true',
        '--disable-build-servers', '-p:UseSharedCompilation=false', '-p:DocViewTiffAssetsRid=win-x64', ('-p:RuntimeFrameworkVersion=' + $runtimeVersion), ('-p:DocViewTiffBackend='+$DocViewTiffBackend))
    if ($SingleFile) {
        $compression = if($UncompressedMain -or $SharedRuntime -or $SystemRuntime){'false'}else{'true'}
        $extractNative=if($SharedRuntime -and $Output -ne $destinationPath){'false'}else{'true'}
        $arguments += @('-p:PublishSingleFile=true', ('-p:IncludeNativeLibrariesForSelfExtract='+$extractNative), ('-p:EnableCompressionInSingleFile=' + $compression))
    } else {
        $arguments += '-p:PublishSingleFile=false'
    }
    if ($SharedRuntime) {
        $relativeRuntime = if($SingleFile -and $Output -eq $destinationPath){'Runtime'}else{'../Runtime'}
        $arguments += @('-p:AppHostDotNetSearch=AppRelative', ('-p:AppHostRelativeDotNet=' + $relativeRuntime), ('-p:RuntimeFrameworkVersion=' + $runtimeVersion))
    }
    if ($SystemRuntime) { $arguments += '-p:AppHostDotNetSearch=Global' }
    & dotnet @arguments
    if ($LASTEXITCODE -ne 0) { throw ('Publication failed for ' + $RelativeProject) }
    $null = New-Item -ItemType Directory -Path $Output -Force
    Get-ChildItem -LiteralPath $projectOutput -Force | Copy-Item -Destination $Output -Recurse -Force
}
Publish-Project 'src\DocView.Presentation.Wpf\DocView.Presentation.Wpf.csproj' $destinationPath $true
Publish-Project 'src\DocView.Imaging.Worker\DocView.Imaging.Worker.csproj' (Join-Path $destinationPath 'ImagingWorker') ([bool]$SharedRuntime)
if($IncludeBrowserHost){Publish-Project 'src\DocView.Browser.Host\DocView.Browser.Host.csproj' (Join-Path $destinationPath 'BrowserHost') ([bool]$SharedRuntime)}
Publish-Project 'src\DocView.Browser.LegacyHost\DocView.Browser.LegacyHost.csproj' (Join-Path $destinationPath 'LegacyBrowserHost') ([bool]$SharedRuntime)
if($IncludeDeploymentProbe){Publish-Project 'tools\DocView.DeploymentProbe\DocView.DeploymentProbe.csproj' (Join-Path $destinationPath 'DeploymentProbe') ([bool]$SharedRuntime)}
if ($SharedRuntime) {
    # Copy only the exact runtime used by this SDK, not SDKs/ASP.NET/other versions.
    # Apphosts search this relative directory exclusively, without global/env fallback.
    $dotnetHome = Split-Path -Parent (Get-Command dotnet -CommandType Application).Source
    $runtimeRoot = Join-Path $destinationPath 'Runtime'
    foreach ($framework in @('Microsoft.NETCore.App', 'Microsoft.WindowsDesktop.App')) {
        $runtimeSource = Join-Path $dotnetHome ('shared\' + $framework + '\' + $runtimeVersion)
        if (-not (Test-Path -LiteralPath $runtimeSource -PathType Container)) { throw 'Matching .NET 10 desktop runtime is absent.' }
        $runtimeTarget = Join-Path $runtimeRoot ('shared\' + $framework + '\' + $runtimeVersion)
        $null = New-Item -ItemType Directory -Path $runtimeTarget -Force
        Get-ChildItem -LiteralPath $runtimeSource | Copy-Item -Destination $runtimeTarget -Recurse
    }
    $fxrTarget = Join-Path $runtimeRoot ('host\fxr\' + $runtimeVersion)
    $null = New-Item -ItemType Directory -Path $fxrTarget -Force
    Copy-Item -LiteralPath (Join-Path $dotnetHome ('host\fxr\' + $runtimeVersion + '\hostfxr.dll')) -Destination $fxrTarget
    foreach ($file in @('dotnet.exe', 'LICENSE.txt', 'ThirdPartyNotices.txt')) { Copy-Item -LiteralPath (Join-Path $dotnetHome $file) -Destination $runtimeRoot }
    @{ Contract = 'DOCVIEW-PRIVATE-RUNTIME-v1'; Version = $runtimeVersion; Rid = 'win-x64' } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $runtimeRoot 'docview-private-runtime.json') -Encoding UTF8
    foreach($runtimeFile in @('host/fxr/' + $runtimeVersion + '/hostfxr.dll', 'shared/Microsoft.NETCore.App/' + $runtimeVersion + '/coreclr.dll', 'shared/Microsoft.WindowsDesktop.App/' + $runtimeVersion + '/PresentationFramework.dll')) {
        if(-not (Test-Path -LiteralPath (Join-Path $runtimeRoot $runtimeFile) -PathType Leaf)){throw 'PRIVATE_RUNTIME_ARTIFACT_MISSING'}
    }
}
$main = Join-Path $destinationPath 'DocView.exe'
foreach ($required in @($main, (Join-Path $destinationPath 'ImagingWorker\DocView.Imaging.Worker.exe'),
    (Join-Path $destinationPath 'LegacyBrowserHost\DocView.Browser.LegacyHost.exe'))) {
    if (-not (Test-Path -LiteralPath $required -PathType Leaf)) { throw 'Required self-contained artifact is absent.' }
}
. (Join-Path $PSScriptRoot 'deployment/PackageIntegrity.ps1')
foreach($relative in @('DocView.exe','ImagingWorker/DocView.Imaging.Worker.exe',
    'LegacyBrowserHost/DocView.Browser.LegacyHost.exe')){Assert-DocViewAmd64 (Join-Path $destinationPath $relative)}
if($IncludeBrowserHost){foreach($relative in @('BrowserHost/DocView.Browser.Host.exe','BrowserHost/libcef.dll','BrowserHost/CefSharp.BrowserSubprocess.exe')){Assert-DocViewAmd64 (Join-Path $destinationPath $relative)}}
foreach($relative in @('ImagingWorker/pdfium.dll','ImagingWorker/libSkiaSharp.dll','ImagingWorker/libHarfBuzzSharp.dll')){
    Assert-DocViewAmd64 (Join-Path $destinationPath $relative)
}
if($IncludeBrowserHost){foreach($locale in @('ru','en-GB','et')){
    if(-not (Test-Path -LiteralPath (Join-Path $destinationPath ('BrowserHost/locales/'+$locale+'.pak')))){throw 'Required CEF locale absent.'}
}}
$settings=Get-Content -LiteralPath (Join-Path $destinationPath 'appsettings.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$null=New-Item -ItemType Directory -Path (Join-Path $destinationPath 'logs') -Force
if($settings.DocumentView.FullPageCacheEnabled -ne $false -or $settings.Logging.ErrorMail.Enabled -ne $false){throw 'Unsafe package defaults.'}
if($settings.Logging.RetentionDays -ne 3 -or $settings.Logging.DisableAnonymization -ne $true -or $settings.SqlErrors.ShowNotifications -ne $true){throw 'LOG_SQL_DEFAULTS_REQUIRED'}
$licensesTarget=Join-Path $destinationPath 'licenses';$null=New-Item -ItemType Directory -Path $licensesTarget -Force
Get-ChildItem -LiteralPath (Join-Path $checkout 'licenses') -File | Copy-Item -Destination $licensesTarget
if($IncludeDeployment){
$deploymentTarget=Join-Path $destinationPath 'deployment';$null=New-Item -ItemType Directory -Path $deploymentTarget -Force
Get-ChildItem -LiteralPath (Join-Path $checkout 'tools/deployment') -File | Copy-Item -Destination $deploymentTarget
foreach($document in @('test-domain-runbook.md','test-domain-inputs.md')){
    Copy-Item -LiteralPath (Join-Path $checkout ('docs/deployment/'+$document)) -Destination $deploymentTarget
}
Copy-Item -LiteralPath (Join-Path $checkout 'tools/validation/post-merge/OwnedProcessScope.cs') -Destination $deploymentTarget
}
Write-DocViewPackageSbom -Checkout $checkout -Destination $destinationPath -RuntimeVersion $runtimeVersion -IncludeDeploymentProbe:$IncludeDeploymentProbe -IncludeBrowserHost:$IncludeBrowserHost -SystemRuntime:$SystemRuntime -DocViewTiffBackend $DocViewTiffBackend
$files = @(Get-ChildItem -LiteralPath $destinationPath -File -Recurse)
$receipt = [ordered]@{
    BuiltAtUtc = [DateTime]::UtcNow.ToString('o'); RuntimeIdentifier = 'win-x64'
    SourceBaselineCommit = $sourceCommit; SourceTree = $sourceTree; WorkingTreeDirty = $false; SdkVersion=$sdkVersion
    RuntimeProvenance=$(if($SystemRuntime){'Installed system .NET Desktop Runtime x64; external prerequisite, not bundled'}elseif($SharedRuntime){'Installed Microsoft .NET runtime; package hashes retained, upstream verification not claimed'}else{'Pinned Microsoft runtime packs resolved by dotnet publish; NuGet content hashes and package file hashes retained, upstream verification not claimed'})
    MainExecutable = 'DocView.exe'; MainSelfContained = -not [bool]($SharedRuntime -or $SystemRuntime); MainSingleFile = $true
    SystemRuntime = [bool]$SystemRuntime; SystemRuntimeRoot = $(if($SystemRuntime){Join-Path $env:ProgramFiles 'dotnet'}else{$null})
    BrowserHostIncluded = [bool]$IncludeBrowserHost; LegacyBrowserHostIncluded = $true; DeploymentIncluded = [bool]$IncludeDeployment
    DeploymentProbeIncluded = [bool]$IncludeDeploymentProbe
    RequestedTiffBackend = $DocViewTiffBackend
    HelpersSelfContained = -not [bool]($SharedRuntime -or $SystemRuntime); WholeDistributionSingleFile = $false
    DistributionSelfContained = -not [bool]$SystemRuntime; PrivateSharedRuntime = [bool]$SharedRuntime; RuntimeVersion = $runtimeVersion
    ImagingWorkerSingleFile = [bool]$SharedRuntime; BrowserHostSingleFile = [bool]$SharedRuntime
    MainCompressed = -not [bool]($UncompressedMain -or $SharedRuntime -or $SystemRuntime); VendorSymbolsIncluded = $false
    MainBytes = (Get-Item -LiteralPath $main).Length; MainSha256 = (Get-FileHash -LiteralPath $main -Algorithm SHA256).Hash
    DistributionBytes = [long](($files | Measure-Object -Property Length -Sum).Sum)
    FileCount = $files.Count; ProductionParity = $false; SmokeTested = $false
}
$receipt | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $destinationPath 'publish-receipt.json') -Encoding UTF8
[IO.File]::WriteAllText((Join-Path $destinationPath 'README.txt'), @'
DocView migration stand — Windows x64, .NET 10
Start: DocView.exe
Synthetic mode: DocView.exe --demo
Native domain launch from Windows PowerShell in this folder:
  # Configure DS_user, DS_doc, DS_person, optional DS_buh independently.
  # Each exact key: HKCU SOFTWARE Kesco; only if absent, same process environment variable.
  # Configure registry/environment before starting; no deployment tools are bundled.
  & .\DocView.exe
No default server/catalog/authentication and no cross-role connection fallback.
Preflight reports key/source only. Auth/TLS/provider options remain independent.
Use the intended ordinary domain operator and verify actual legacy cross-database rights.
Logging: Logging.DisableAnonymization=true, Logging.RetentionDays=3 (hard limit 1-3),
SqlErrors.ShowNotifications=true. Local diagnostic values are unredacted by default.
Logs: logs/<date>/<run>/docview.jsonl. Set Logging.DisableAnonymization=false for protected logging.
Optional approved web origins: DOCVIEW_WEB_ALLOWED_ORIGINS (semicolon-separated).
First run: configure the database connection keys; read-only preflight is separate
from product startup and explicit writes. Keep the entire folder after extraction.
Logging override: --log-directory <absolute-local-path> --log-level Debug
Full-page cache remains OFF by default. Override: --full-page-cache true|false
Keep ImagingWorker, LegacyBrowserHost, appsettings.json and licenses beside the main EXE.
The main EXE is single-file; the entire distribution is intentionally not one file.
See publish-receipt.json for private shared runtime vs independent runtime mode.
System runtime mode requires .NET 10 Desktop Runtime x64 in C:\Program Files\dotnet. No runtime is bundled in that mode.
This is a test publication of the current migration, not a production release.
'@, [Text.UTF8Encoding]::new($false))
if((& git -C $checkout rev-parse HEAD).Trim() -ne $sourceCommit -or @(& git -C $checkout status --porcelain --untracked-files=no).Count){throw 'Source changed during publication.'}
$manifest=Write-DocViewPackageManifest -Directory $destinationPath -SourceCommit $sourceCommit -SourceTree $sourceTree
Test-DocViewPackageManifest -Directory $destinationPath | Out-Null
$manifestHash=(Get-FileHash -LiteralPath (Join-Path $destinationPath 'package-manifest.json') -Algorithm SHA256).Hash
[IO.File]::WriteAllText($destinationPath.TrimEnd('\')+'.manifest.sha256',$manifestHash+'  package-manifest.json'+[Environment]::NewLine)
Add-Type -AssemblyName System.IO.Compression.FileSystem
New-DocViewPackageZip -Directory $destinationPath -Zip $zipPath
$zipHash=(Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash
[IO.File]::WriteAllText($zipPath+'.sha256',$zipHash+'  '+[IO.Path]::GetFileName($zipPath)+[Environment]::NewLine)
& (Join-Path $PSScriptRoot 'tiff-backends/Write-BackendManifest.ps1') -PackageDirectory $destinationPath -RequestedBackend $DocViewTiffBackend
[pscustomobject]@{ Directory = $destinationPath; Executable = $main; MainMiB = [math]::Round($receipt.MainBytes / 1MB, 1);
    DistributionMiB = [math]::Round($manifest.DistributionBytes / 1MB, 1); Zip=$zipPath; ZipSha256=$zipHash; ManifestSha256=$manifestHash }
