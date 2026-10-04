#requires -Version 5.1
<#
.SYNOPSIS
Creates a Windows x64 test distribution in a new, separate directory.
.DESCRIPTION
The main WPF executable is single-file. SharedRuntime publishes all three apphosts
as single-file framework-dependent executables with one private .NET runtime;
without it each process has an independent self-contained runtime. Native CEF
resources and subprocesses remain physical files; no trimming or compatibility
mode extraction of all assemblies is used. This is a migration-stand publication,
not a production installer or a claim of complete functional parity.
The script refuses an existing non-empty destination and never removes files.
#>
[CmdletBinding()]
param(
    [string]$Destination = (Join-Path 'C:\docView_migration\publish' ('DocView-win-x64-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))),
    [switch]$UncompressedMain,
    [switch]$SharedRuntime
)
$ErrorActionPreference = 'Stop'
$checkout = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$destinationPath = [IO.Path]::GetFullPath($Destination)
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
if ($SharedRuntime) {
    # Copy only the exact runtime used by this SDK, not SDKs/ASP.NET/other versions.
    # Apphosts search this relative directory exclusively, without global/env fallback.
    $dotnetHome = Split-Path -Parent (Get-Command dotnet -CommandType Application).Source
    $runtimeVersion = (& dotnet --list-runtimes | ForEach-Object { if ($_ -match '^Microsoft.NETCore.App (10\.0\.\d+) ') { [version]$Matches[1] } } | Sort-Object -Descending | Select-Object -First 1).ToString()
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
}
function Publish-Project([string]$RelativeProject, [string]$Output, [bool]$SingleFile) {
    $contained = if($SharedRuntime){'false'}else{'true'}
    $arguments = @('publish', (Join-Path $checkout $RelativeProject), '-c', 'Release', '-r', 'win-x64',
        '--self-contained', $contained, ('-p:SelfContained=' + $contained), '-o', $Output, '-m:1', '-v', 'minimal',
        '-p:PublishTrimmed=false', '-p:DebugType=embedded', '-p:DebugSymbols=false',
        '-p:GenerateDocumentationFile=false', '-p:DocViewSkipPublishedWorkers=true', '-p:DocViewStandPublish=true')
    if ($SingleFile) {
        $compression = if($UncompressedMain -or $SharedRuntime){'false'}else{'true'}
        $arguments += @('-p:PublishSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true', ('-p:EnableCompressionInSingleFile=' + $compression))
    } else {
        $arguments += '-p:PublishSingleFile=false'
    }
    if ($SharedRuntime) {
        $relativeRuntime = if($SingleFile -and $Output -eq $destinationPath){'Runtime'}else{'../Runtime'}
        $arguments += @('-p:AppHostDotNetSearch=AppRelative', ('-p:AppHostRelativeDotNet=' + $relativeRuntime), ('-p:RuntimeFrameworkVersion=' + $runtimeVersion))
    }
    & dotnet @arguments
    if ($LASTEXITCODE -ne 0) { throw ('Publication failed for ' + $RelativeProject) }
}
Publish-Project 'src\DocView.Presentation.Wpf\DocView.Presentation.Wpf.csproj' $destinationPath $true
Publish-Project 'src\DocView.Imaging.Worker\DocView.Imaging.Worker.csproj' (Join-Path $destinationPath 'ImagingWorker') ([bool]$SharedRuntime)
Publish-Project 'src\DocView.Browser.Host\DocView.Browser.Host.csproj' (Join-Path $destinationPath 'BrowserHost') ([bool]$SharedRuntime)
$main = Join-Path $destinationPath 'DocView.Presentation.Wpf.exe'
foreach ($required in @($main, (Join-Path $destinationPath 'ImagingWorker\DocView.Imaging.Worker.exe'),
    (Join-Path $destinationPath 'BrowserHost\DocView.Browser.Host.exe'),
    $(if($SharedRuntime){Join-Path $destinationPath ('Runtime\shared\Microsoft.NETCore.App\' + $runtimeVersion + '\coreclr.dll')}else{Join-Path $destinationPath 'ImagingWorker\coreclr.dll'}),
    $(if($SharedRuntime){Join-Path $destinationPath ('Runtime\shared\Microsoft.WindowsDesktop.App\' + $runtimeVersion + '\PresentationFramework.dll')}else{Join-Path $destinationPath 'BrowserHost\coreclr.dll'}))) {
    if (-not (Test-Path -LiteralPath $required -PathType Leaf)) { throw 'Required self-contained artifact is absent.' }
}
$files = @(Get-ChildItem -LiteralPath $destinationPath -File -Recurse)
$receipt = [ordered]@{
    BuiltAtUtc = [DateTime]::UtcNow.ToString('o'); RuntimeIdentifier = 'win-x64'
    SourceBaselineCommit = (& git -C $checkout rev-parse HEAD); WorkingTreeDirty = @(& git -C $checkout status --porcelain).Count -gt 0
    MainExecutable = 'DocView.Presentation.Wpf.exe'; MainSelfContained = -not [bool]$SharedRuntime; MainSingleFile = $true
    HelpersSelfContained = -not [bool]$SharedRuntime; WholeDistributionSingleFile = $false
    DistributionSelfContained = $true; PrivateSharedRuntime = [bool]$SharedRuntime; RuntimeVersion = $runtimeVersion
    ImagingWorkerSingleFile = [bool]$SharedRuntime; BrowserHostSingleFile = [bool]$SharedRuntime
    MainCompressed = -not [bool]($UncompressedMain -or $SharedRuntime); VendorSymbolsIncluded = $false
    MainBytes = (Get-Item -LiteralPath $main).Length; MainSha256 = (Get-FileHash -LiteralPath $main -Algorithm SHA256).Hash
    DistributionBytes = [long](($files | Measure-Object -Property Length -Sum).Sum)
    FileCount = $files.Count; ProductionParity = $false; SmokeTested = $false
}
$receipt | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $destinationPath 'publish-receipt.json') -Encoding UTF8
[IO.File]::WriteAllText((Join-Path $destinationPath 'README.txt'), @'
DocView migration stand — Windows x64, .NET 10
Start: DocView.Presentation.Wpf.exe
Synthetic mode: DocView.Presentation.Wpf.exe --demo
Logging override: --log-directory <absolute-local-path> --log-level Debug
Full-page cache remains OFF by default. Override: --full-page-cache true|false
Keep ImagingWorker, BrowserHost, appsettings.json and licenses beside the main EXE.
The main EXE is single-file; the entire distribution is intentionally not one file.
See publish-receipt.json for private shared runtime vs independent runtime mode.
Keep Runtime if supplied. No system .NET install is required; CEF remains physical.
This is a test publication of the current migration, not a production release.
'@, [Text.UTF8Encoding]::new($false))
[pscustomobject]@{ Directory = $destinationPath; Executable = $main; MainMiB = [math]::Round($receipt.MainBytes / 1MB, 1); DistributionMiB = [math]::Round($receipt.DistributionBytes / 1MB, 1) }
