[CmdletBinding()]
param([string]$ArtifactDirectory=$env:TEMP,[string]$NativeMenuGuardDirectory,[string]$DisplayedPdfProofDirectory,[string]$FrozenExecutableBundle,[string]$DisplayedWangProofDirectory)
$ErrorActionPreference='Stop'
$destination=Join-Path ([IO.Path]::GetFullPath($ArtifactDirectory)) ('DocView-GuiProfile-Automation-'+[guid]::NewGuid().ToString('N'))
$null=[IO.Directory]::CreateDirectory($destination)
if($DisplayedWangProofDirectory){
    if(!(Test-Path -LiteralPath (Join-Path $DisplayedWangProofDirectory 'source-contract.json'))){throw 'Exact-source displayed Wang contract required'}
    Copy-Item -LiteralPath $DisplayedWangProofDirectory -Destination (Join-Path $destination 'DisplayedWangProof') -Recurse
}
if($DisplayedPdfProofDirectory){
    if(!(Test-Path -LiteralPath (Join-Path $DisplayedPdfProofDirectory 'source-contract.json'))){throw 'Exact-source displayed PDF contract required'}
    Copy-Item -LiteralPath $DisplayedPdfProofDirectory -Destination (Join-Path $destination 'DisplayedPdfProof') -Recurse
}
if($NativeMenuGuardDirectory){
    if(!(Test-Path -LiteralPath (Join-Path $NativeMenuGuardDirectory 'source-contract.json'))){throw 'Exact-source native menu guard contract required'}
    Copy-Item -LiteralPath $NativeMenuGuardDirectory -Destination (Join-Path $destination 'NativeMenuGuard') -Recurse
}
foreach($name in @('Invoke-DocViewGuiProfile.ps1','Resolve-ProfileRunner.ps1','Export-TextProfile.ps1','Export-TiffRequestTimings.ps1','Export-BackendIdentity.ps1','Export-EditorLibraryShare.ps1','Export-ActionResponse.ps1','Export-SeriesMeans.ps1','Export-CorrectionReport.ps1','Export-RouteWall.ps1','Confirm-OwnedCleanup.ps1','README.md','route.local.example.json','route.output.example.json')){Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $destination}
$executableBaseManifest=$null
if($FrozenExecutableBundle){
    # Postprocessing-only updates retain the exact measured runner/oracle bytes.
    $frozen=[IO.Path]::GetFullPath($FrozenExecutableBundle).TrimEnd('\')
    if($destination.StartsWith($frozen+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'New bundle must be outside frozen executable bundle'}
    $baseManifest=Join-Path $frozen 'automation-manifest.json'
    $inventory=Get-Content -LiteralPath $baseManifest -Raw -Encoding UTF8|ConvertFrom-Json
    $verified=@{}
    foreach($file in $inventory.Files){
        $path=[IO.Path]::GetFullPath((Join-Path $frozen $file.Path))
        if(!$path.StartsWith($frozen+'\',[StringComparison]::OrdinalIgnoreCase) -or !(Test-Path -LiteralPath $path) -or (Get-FileHash -LiteralPath $path).Hash -ne $file.Sha256){throw 'Frozen executable bundle inventory mismatch'}
        $verified[$path]=$true
    }
    foreach($required in @('Runner\published\Runner.exe','Runner\published\Runner.dll','ConversionOracle\ConversionOracle.exe','ConversionOracle\ConversionOracle.dll')){if(!$verified.ContainsKey((Join-Path $frozen $required))){throw 'Frozen executable omitted from inventory'}}
    foreach($folder in @('Runner','ConversionOracle')){
        foreach($file in Get-ChildItem -LiteralPath (Join-Path $frozen $folder) -Recurse -File){if(!$verified.ContainsKey($file.FullName)){throw 'Unlisted file in frozen executable directory'}}
        Copy-Item -LiteralPath (Join-Path $frozen $folder) -Destination (Join-Path $destination $folder) -Recurse
    }
    $executableBaseManifest=(Get-FileHash -LiteralPath $baseManifest).Hash
}else{
dotnet publish (Join-Path $PSScriptRoot 'Runner/Runner.csproj') -c Release -r win-x64 --self-contained true -p:DocViewTiffBackend=Managed -o (Join-Path $destination 'Runner/published') --nologo
if($LASTEXITCODE -ne 0){throw 'Self-contained profiling runner publish failed'}
dotnet publish (Join-Path $PSScriptRoot 'ConversionOracle/ConversionOracle.csproj') -c Release -r win-x64 --self-contained true -o (Join-Path $destination 'ConversionOracle') --nologo
if($LASTEXITCODE -ne 0){throw 'Self-contained independent conversion oracle publish failed'}
}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'ConversionOracle/REFERENCE-CONTRACT.md') -Destination (Join-Path $destination 'ConversionOracle')
$files=Get-ChildItem -LiteralPath $destination -Recurse -File|ForEach-Object {[pscustomobject]@{Path=$_.FullName.Substring($destination.Length+1);Bytes=$_.Length;Sha256=(Get-FileHash -LiteralPath $_.FullName).Hash}}
[pscustomobject]@{Kind='GUI_PROFILE_AUTOMATION_ONLY';Utc=[DateTime]::UtcNow.ToString('o');ExecutableBaseManifestSha256=$executableBaseManifest;Files=@($files)}|ConvertTo-Json -Depth 5|Set-Content (Join-Path $destination 'automation-manifest.json') -Encoding UTF8
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip=$destination+'.zip'
[IO.Compression.ZipFile]::CreateFromDirectory($destination,$zip,[IO.Compression.CompressionLevel]::Optimal,$false)
[pscustomobject]@{Directory=$destination;Zip=$zip;Sha256=(Get-FileHash -LiteralPath $zip).Hash;ExecutableBaseManifestSha256=$executableBaseManifest;DomainRequiresSdk=$false;IncludesDocView=$false;IncludesIndependentConversionOracle=$true;IncludesExactSourceMenuTestHost=[bool]$NativeMenuGuardDirectory;IncludesExactSourceDisplayedProof=[bool]$DisplayedPdfProofDirectory;IncludesExactSourceWangProof=[bool]$DisplayedWangProofDirectory;IncludesDocumentsOrCredentials=$false}
