#requires -Version 5.1
<# Read-only package inventory and integrity primitives. No process, network, registry or database writes. #>
function Get-DocViewPackageFiles([string]$Directory) {
    $root=[IO.Path]::GetFullPath($Directory).TrimEnd('\')
    if(-not (Test-Path -LiteralPath $root -PathType Container)){throw 'PACKAGE_DIRECTORY_MISSING'}
    $stack=[Collections.Generic.Stack[string]]::new();$stack.Push($root)
    $files=[Collections.Generic.List[object]]::new()
    while($stack.Count){
        $folder=$stack.Pop()
        if((Get-Item -LiteralPath $folder -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'PACKAGE_REPARSE_POINT'}
        foreach($item in Get-ChildItem -LiteralPath $folder -Force){
            if($item.Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'PACKAGE_REPARSE_POINT'}
            if($item.PSIsContainer){$stack.Push($item.FullName)}else{$files.Add($item)}
        }
    }
    return $files.ToArray() | Sort-Object FullName
}
function Assert-DocViewAmd64([string]$Path) {
    $stream=[IO.File]::OpenRead($Path);$reader=[IO.BinaryReader]::new($stream)
    try{
        if($reader.ReadUInt16() -ne 0x5A4D){throw 'PACKAGE_PE_HEADER_INVALID'}
        $stream.Position=0x3c;$offset=$reader.ReadInt32()
        if($offset -lt 64 -or $offset -gt $stream.Length-6){throw 'PACKAGE_PE_HEADER_INVALID'}
        $stream.Position=$offset
        if($reader.ReadUInt32() -ne 0x4550 -or $reader.ReadUInt16() -ne 0x8664){throw 'PACKAGE_ARCHITECTURE_NOT_AMD64'}
    }finally{$reader.Dispose();$stream.Dispose()}
}
function Resolve-DocViewManifestPath([string]$Root,[string]$Relative) {
    if([string]::IsNullOrWhiteSpace($Relative) -or $Relative.Length -gt 1024 -or $Relative -match '(^/|\\|:|\x00)' -or
        @($Relative.Split('/') | Where-Object {$_ -in @('','.','..') -or $_ -match '[ .]$|[<>"|?*\x00-\x1f]' -or
            $_ -match '^(?i:CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(?:\.|$)'}).Count){throw 'PACKAGE_MANIFEST_PATH_INVALID'}
    $path=[IO.Path]::GetFullPath((Join-Path $Root $Relative))
    if(-not $path.StartsWith($Root.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'PACKAGE_MANIFEST_PATH_INVALID'}
    return $path
}
function Write-DocViewPackageManifest([string]$Directory,[string]$SourceCommit,[string]$SourceTree) {
    $root=[IO.Path]::GetFullPath($Directory).TrimEnd('\')
    $files=@(Get-DocViewPackageFiles $root | Where-Object FullName -ne (Join-Path $root 'package-manifest.json') | ForEach-Object {
        [pscustomobject][ordered]@{Path=$_.FullName.Substring($root.Length+1).Replace('\','/');Bytes=$_.Length;Sha256=(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash}
    })
    $manifest=[ordered]@{Contract='DOCVIEW-PACKAGE-v1';SourceCommit=$SourceCommit;SourceTree=$SourceTree;
        DistributionBytes=[long](($files | Measure-Object Bytes -Sum).Sum);Files=$files}
    [IO.File]::WriteAllText((Join-Path $root 'package-manifest.json'),($manifest | ConvertTo-Json -Depth 6),[Text.UTF8Encoding]::new($false))
    return [pscustomobject]$manifest
}
function Test-DocViewPackageManifest {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Directory,[switch]$AllowConfigurationOverride)
    $root=[IO.Path]::GetFullPath($Directory).TrimEnd('\')
    $actual=@(Get-DocViewPackageFiles $root)
    $path=Join-Path $root 'package-manifest.json'
    if(-not (Test-Path -LiteralPath $path -PathType Leaf) -or (Get-Item -LiteralPath $path).Length -gt 2MB){throw 'PACKAGE_MANIFEST_MISSING_OR_OVERSIZED'}
    try{$manifest=Get-Content -LiteralPath $path -Raw -Encoding UTF8 | ConvertFrom-Json}catch{throw 'PACKAGE_MANIFEST_INVALID'}
    if($manifest.Contract -ne 'DOCVIEW-PACKAGE-v1' -or $manifest.SourceCommit -notmatch '^[0-9a-f]{40}$' -or
        $manifest.SourceTree -notmatch '^[0-9a-f]{40}$' -or @($manifest.Files).Count -lt 1 -or @($manifest.Files).Count -gt 10000){throw 'PACKAGE_MANIFEST_INVALID'}
    $seen=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach($file in $manifest.Files){
        $resolved=Resolve-DocViewManifestPath $root $file.Path
        if(-not $seen.Add($file.Path) -or $file.Path -eq 'package-manifest.json' -or $file.Sha256 -notmatch '^[0-9A-Fa-f]{64}$' -or $file.Bytes -lt 0){throw 'PACKAGE_MANIFEST_INVALID'}
        if(-not (Test-Path -LiteralPath $resolved -PathType Leaf)){throw 'PACKAGE_FILE_MISSING'}
        if($AllowConfigurationOverride -and $file.Path -eq 'appsettings.json'){continue}
        if((Get-Item -LiteralPath $resolved).Length -ne $file.Bytes -or (Get-FileHash -LiteralPath $resolved -Algorithm SHA256).Hash -ne $file.Sha256){throw 'PACKAGE_FILE_HASH_MISMATCH'}
    }
    foreach($file in $actual){
        $relative=$file.FullName.Substring($root.Length+1).Replace('\','/')
        if($relative -ne 'package-manifest.json' -and -not $seen.Contains($relative)){throw 'PACKAGE_UNLISTED_FILE'}
    }
    [pscustomobject]@{Success=$true;SourceCommit=$manifest.SourceCommit;SourceTree=$manifest.SourceTree;Files=@($manifest.Files).Count;
        ConfigurationOverride=[bool]$AllowConfigurationOverride;ManifestSha256=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash}
}
function Write-DocViewPackageSbom([string]$Checkout,[string]$Destination,[string]$RuntimeVersion,[switch]$IncludeDeploymentProbe,[bool]$IncludeBrowserHost=$true,[switch]$SystemRuntime,[ValidateSet('Managed','Native')][string]$DocViewTiffBackend='Managed') {
    $components=[Collections.Generic.List[object]]::new()
    $seen=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $projects=@('src/DocView.Presentation.Wpf','src/DocView.Imaging.Worker','src/DocView.Browser.LegacyHost')
    if($IncludeBrowserHost){$projects+='src/DocView.Browser.Host'}
    if($IncludeDeploymentProbe){$projects+='tools/DocView.DeploymentProbe'}
    foreach($project in $projects){
        $assets=Get-Content -LiteralPath (Join-Path $Checkout ($project+'/obj/tiff/'+$DocViewTiffBackend+'/Release/win-x64/project.assets.json')) -Raw -Encoding UTF8 | ConvertFrom-Json
        foreach($library in $assets.libraries.PSObject.Properties | Where-Object {$_.Value.type -eq 'package'}){
            if(-not $seen.Add($library.Name)){continue}
            $parts=$library.Name.Split('/');$id=$parts[0];$version=$parts[1];$license='UNVERIFIED'
            $licenseUrl=$null
            foreach($folder in $assets.packageFolders.PSObject.Properties.Name){
                $package=Join-Path $folder $library.Value.path
                $nuspec=Join-Path $package ($id.ToLowerInvariant()+'.nuspec')
                if(Test-Path -LiteralPath $nuspec){
                    [xml]$metadata=Get-Content -LiteralPath $nuspec -Raw -Encoding UTF8
                    $node=$metadata.SelectSingleNode("/*[local-name()='package']/*[local-name()='metadata']/*[local-name()='license']")
                    if($node){$license=$node.InnerText}
                    $urlNode=$metadata.SelectSingleNode("/*[local-name()='package']/*[local-name()='metadata']/*[local-name()='licenseUrl']")
                    if($urlNode){$licenseUrl=$urlNode.InnerText}
                    break
                }
            }
            $properties=@([ordered]@{name='nuget:content-sha512';value=[string]$library.Value.sha512},
                [ordered]@{name='docview:license-metadata';value=$license})
            if($licenseUrl){$properties+= [ordered]@{name='docview:license-reference';value=$licenseUrl}}
            $components.Add([ordered]@{type='library';name=$id;version=$version;purl=('pkg:nuget/'+$id+'@'+$version);properties=$properties})
        }
    }
    if($DocViewTiffBackend -eq 'Native'){
        foreach($dependency in @(
            @{Name='libtiff';Version='4.7.2';Hash='672bd7d10aee4606171afb864f3570b83340f6a33e2c186dc0512f7145ffdf6a';Url='https://download.osgeo.org/libtiff/tiff-4.7.2.tar.gz'},
            @{Name='zlib';Version='1.3.1';Hash='9a93b2b7dfdac77ceba5a558a580e74667dd6fede4585b91eefb60f03b72df23';Url='https://zlib.net/fossils/zlib-1.3.1.tar.gz'},
            @{Name='libjpeg-turbo';Version='3.1.1';Hash='aadc97ea91f6ef078b0ae3a62bba69e008d9a7db19b34e4ac973b19b71b4217c';Url='https://github.com/libjpeg-turbo/libjpeg-turbo/releases/download/3.1.1/libjpeg-turbo-3.1.1.tar.gz'})){
            $components.Add([ordered]@{type='library';name=$dependency.Name;version=$dependency.Version;
                hashes=@([ordered]@{alg='SHA-256';content=$dependency.Hash});
                properties=@([ordered]@{name='docview:source-archive';value=$dependency.Url},[ordered]@{name='docview:linkage';value='Static inside worker-only DocView.Tiff.Native.dll; bundled license notice retained'})})
        }
    }
    if($RuntimeVersion){$components.Add([ordered]@{type='framework';name='Microsoft.NETCore.App + Microsoft.WindowsDesktop.App';version=$RuntimeVersion;
        properties=@([ordered]@{name='docview:provenance';value=$(if($SystemRuntime){'External prerequisite: system .NET Desktop Runtime x64, not distributed'}else{'Pinned Microsoft .NET runtime; installed private runtime or NuGet runtime packs, physical artifacts hashed by package manifest'})})})}
    $sbom=[ordered]@{bomFormat='CycloneDX';specVersion='1.5';version=1;components=@($components.ToArray());
        metadata=[ordered]@{properties=@([ordered]@{name='docview:license-review';value='NuGet metadata and bundled notices retained; downstream redistribution review is required'})}}
    [IO.File]::WriteAllText((Join-Path $Destination 'sbom.cdx.json'),($sbom | ConvertTo-Json -Depth 10),[Text.UTF8Encoding]::new($false))
}

function New-DocViewPackageZip([string]$Directory,[string]$Zip) {
    if(Test-Path -LiteralPath $Zip){throw 'ZIP_REQUIRES_NEW_FILE'}
    Add-Type -AssemblyName System.IO.Compression,System.IO.Compression.FileSystem
    $root=[IO.Path]::GetFullPath($Directory).TrimEnd('\')
    $manifestPath=Join-Path $root 'package-manifest.json'
    $files=@(Get-DocViewPackageFiles $root)
    if(Test-Path -LiteralPath $manifestPath -PathType Leaf){
        # Archive the verified publication snapshot. A GUI opened after manifest
        # creation can write runtime logs; these are neither release assets nor exports.
        if((Get-Item -LiteralPath $manifestPath).Length -gt 2MB){throw 'PACKAGE_MANIFEST_MISSING_OR_OVERSIZED'}
        $manifest=Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
        if($manifest.Contract -ne 'DOCVIEW-PACKAGE-v1'){throw 'PACKAGE_MANIFEST_INVALID'}
        $files=@(foreach($entry in $manifest.Files){
            $path=Resolve-DocViewManifestPath $root $entry.Path
            $item=Get-Item -LiteralPath $path
            if($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                $item.Length -ne $entry.Bytes -or (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $entry.Sha256){throw 'PACKAGE_FILE_HASH_MISMATCH'}
            $item
        }) + @(Get-Item -LiteralPath $manifestPath)
    }
    $archive=[IO.Compression.ZipFile]::Open($Zip,[IO.Compression.ZipArchiveMode]::Create)
    try{
        foreach($file in $files){
            $relative=$file.FullName.Substring($root.Length+1).Replace('\','/')
            $null=Resolve-DocViewManifestPath $root $relative
            $null=[IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,$file.FullName,$relative,[IO.Compression.CompressionLevel]::Optimal)
        }
    }finally{$archive.Dispose()}
}
