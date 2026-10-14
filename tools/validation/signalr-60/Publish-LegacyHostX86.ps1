#requires -Version 5.1
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Destination,
    [ValidatePattern('^10\.0\.\d+$')][string]$RuntimeVersion='10.0.12'
)
$ErrorActionPreference='Stop'
$checkout=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$root=[IO.Path]::GetFullPath($Destination).TrimEnd('\')
if($root.StartsWith($checkout.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Use a destination outside the checkout.'}
foreach($path in @($root,($root+'.zip'),($root+'.zip.sha256'),($root+'.manifest.sha256'),($root+'.tiff-manifest.json'),($root+'.tiff-manifest.json.sha256'))){
    if(Test-Path -LiteralPath $path){throw 'Publication requires a new destination and adjacent artifacts.'}
}
$source=(& git -C $checkout rev-parse HEAD).Trim()
$tree=(& git -C $checkout rev-parse 'HEAD^{tree}').Trim()
if(@(& git -C $checkout status --porcelain --untracked-files=no).Count){throw 'Clean tracked source required.'}
# Keep the shared x64 publisher unchanged. Compose a new mixed-architecture
# package from its pinned output, excluding its x64 LegacyHost completely.
$base=Join-Path ([IO.Path]::GetTempPath()) ('docview-x64-base-'+[guid]::NewGuid().ToString('N'))
& (Join-Path $checkout 'tools/Publish-DocViewStand.ps1') -Destination $base -SharedRuntime -DocViewTiffBackend Native -RuntimeVersion $RuntimeVersion -ExpectedSourceCommit $source | Out-Host
$null=New-Item -ItemType Directory -Path $root
Get-ChildItem -LiteralPath $base -Force | Where-Object Name -notin @('LegacyBrowserHost','publish-receipt.json','package-manifest.json','sbom.cdx.json') | Copy-Item -Destination $root -Recurse
$hostOutput=Join-Path $root 'LegacyBrowserHost'
& dotnet publish (Join-Path $checkout 'src/DocView.Browser.LegacyHost/DocView.Browser.LegacyHost.csproj') -c Release -r win-x86 --self-contained true -o $hostOutput -m:1 -v minimal --disable-build-servers '-p:UseSharedCompilation=false' '-p:DocViewLegacyHostArchitecture=x86' '-p:DocViewTiffAssetsRid=win-x86' '-p:DocViewTiffBackend=Native' '-p:PublishSingleFile=false' '-p:PublishTrimmed=false' '-p:DebugType=embedded' '-p:DebugSymbols=false' '-p:GenerateDocumentationFile=false' "-p:RuntimeFrameworkVersion=$RuntimeVersion"
if($LASTEXITCODE -ne 0){throw 'LegacyHost x86 publication failed.'}
function Assert-X86([string]$Path){
    $stream=[IO.File]::OpenRead($Path);$reader=[IO.BinaryReader]::new($stream)
    try{
        if($reader.ReadUInt16() -ne 0x5a4d){throw 'Invalid PE.'}
        $stream.Position=0x3c;$offset=$reader.ReadInt32();$stream.Position=$offset
        if($reader.ReadUInt32() -ne 0x4550 -or $reader.ReadUInt16() -ne 0x14c){throw 'Expected I386 PE.'}
    }finally{$reader.Dispose();$stream.Dispose()}
}
. (Join-Path $checkout 'tools/deployment/PackageIntegrity.ps1')
Assert-DocViewAmd64 (Join-Path $root 'DocView.exe')
Assert-DocViewAmd64 (Join-Path $root 'ImagingWorker/DocView.Imaging.Worker.exe')
foreach($name in @('DocView.Browser.LegacyHost.exe','coreclr.dll','hostfxr.dll','hostpolicy.dll')){Assert-X86 (Join-Path $hostOutput $name)}
# Invalid argv exits before creating any browser window; exit 2 proves that the
# packaged x86 apphost/runtime reached managed Main on this machine.
$start=[Diagnostics.ProcessStartInfo]::new((Join-Path $hostOutput 'DocView.Browser.LegacyHost.exe'))
$start.UseShellExecute=$false;$start.CreateNoWindow=$true
$probe=[Diagnostics.Process]::Start($start)
try{
    if(-not $probe.WaitForExit(15000)){$probe.Kill();throw 'x86 startup probe timed out.'}
    if($probe.ExitCode -ne 2){throw 'x86 apphost/runtime startup failed.'}
}finally{$probe.Dispose()}
$receipt=Get-Content -LiteralPath (Join-Path $base 'publish-receipt.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$receipt.BuiltAtUtc=[DateTime]::UtcNow.ToString('o')
$receipt | Add-Member NoteProperty LegacyBrowserHostRuntimeIdentifier 'win-x86'
$receipt | Add-Member NoteProperty LegacyBrowserHostSelfContained $true
$receipt | Add-Member NoteProperty LegacyBrowserHostRuntimeRoot 'LegacyBrowserHost'
$receipt | Add-Member NoteProperty LegacyBrowserHostStartupProbe 'PASS: packaged x86 apphost reached Main; invalid argv exit 2'
$receipt | Add-Member NoteProperty SilverlightProductionAcceptance 'OPEN: requires target-machine reproduction with x86 Silverlight'
$receipt.RuntimeProvenance='DocView/ImagingWorker: private shared x64 Runtime; LegacyHost: pinned self-contained x86 runtime packs. Package hashes retained.'
$receipt.DistributionBytes=[long]((Get-ChildItem -LiteralPath $root -Recurse -File | Measure-Object Length -Sum).Sum)
$receipt.FileCount=@(Get-ChildItem -LiteralPath $root -Recurse -File).Count
$receipt | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $root 'publish-receipt.json') -Encoding UTF8
$sbom=Get-Content -LiteralPath (Join-Path $base 'sbom.cdx.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$assets=Get-Content -LiteralPath (Join-Path $checkout 'src/DocView.Browser.LegacyHost/obj/tiff/Native/Release/win-x86/project.assets.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$names=@($sbom.components | ForEach-Object { $_.name+'/'+$_.version })
foreach($library in $assets.libraries.PSObject.Properties | Where-Object {$_.Value.type -eq 'package' -and $_.Name -notin $names}){
    $parts=$library.Name.Split('/')
    $sbom.components+= [pscustomobject]@{type='library';name=$parts[0];version=$parts[1];purl=('pkg:nuget/'+$parts[0]+'@'+$parts[1]);properties=@(@{name='nuget:content-sha512';value=[string]$library.Value.sha512})}
}
$sbom.metadata.properties+= [pscustomobject]@{name='docview:runtime-architectures';value='DocView/ImagingWorker win-x64 private shared; LegacyHost win-x86 self-contained'}
$sbom | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $root 'sbom.cdx.json') -Encoding UTF8
Add-Content -LiteralPath (Join-Path $root 'README.txt') -Encoding UTF8 -Value @'

LegacyBrowserHost is x86. Its .NET 10 Desktop Runtime is included in
LegacyBrowserHost; DocView and ImagingWorker remain x64 and use Runtime.
Start DocView.exe. No .NET download/install is needed on the target machine.
Registered 32-bit Silverlight is required for Silver4JS pages.
The Silver4JS control remains enabled. Its production scenario is not yet verified.
'@
foreach($excluded in @('BrowserHost','DeploymentProbe','deployment')){if(Test-Path -LiteralPath (Join-Path $root $excluded)){throw 'Unexpected package component.'}}
if((& git -C $checkout rev-parse HEAD).Trim() -ne $source -or @(& git -C $checkout status --porcelain --untracked-files=no).Count){throw 'Source changed during publication.'}
$manifest=Write-DocViewPackageManifest -Directory $root -SourceCommit $source -SourceTree $tree
Test-DocViewPackageManifest -Directory $root | Out-Host
New-DocViewPackageZip -Directory $root -Zip ($root+'.zip')
$zipHash=(Get-FileHash -LiteralPath ($root+'.zip')).Hash
[IO.File]::WriteAllText($root+'.zip.sha256',$zipHash+'  '+[IO.Path]::GetFileName($root+'.zip')+[Environment]::NewLine)
[IO.File]::WriteAllText($root+'.manifest.sha256',(Get-FileHash -LiteralPath (Join-Path $root 'package-manifest.json')).Hash+'  package-manifest.json'+[Environment]::NewLine)
& (Join-Path $checkout 'tools/tiff-backends/Write-BackendManifest.ps1') -PackageDirectory $root -RequestedBackend Native | Out-Host
[pscustomobject]@{Directory=$root;Zip=$root+'.zip';ZipSha256=$zipHash;SourceCommit=$source;LegacyHostRid='win-x86';RuntimeVersion=$RuntimeVersion;Bytes=$manifest.DistributionBytes}
