[CmdletBinding()]
param([string]$ArtifactDirectory=$env:TEMP,[string]$NativeMenuGuardDirectory,[string]$DisplayedPdfProofDirectory)
$ErrorActionPreference='Stop'
$destination=Join-Path ([IO.Path]::GetFullPath($ArtifactDirectory)) ('DocView-GuiProfile-Automation-'+[guid]::NewGuid().ToString('N'))
$null=[IO.Directory]::CreateDirectory($destination)
if($DisplayedPdfProofDirectory){
    if(!(Test-Path -LiteralPath (Join-Path $DisplayedPdfProofDirectory 'source-contract.json'))){throw 'Exact-source displayed PDF contract required'}
    Copy-Item -LiteralPath $DisplayedPdfProofDirectory -Destination (Join-Path $destination 'DisplayedPdfProof') -Recurse
}
if($NativeMenuGuardDirectory){
    if(!(Test-Path -LiteralPath (Join-Path $NativeMenuGuardDirectory 'source-contract.json'))){throw 'Exact-source native menu guard contract required'}
    Copy-Item -LiteralPath $NativeMenuGuardDirectory -Destination (Join-Path $destination 'NativeMenuGuard') -Recurse
}
foreach($name in @('Invoke-DocViewGuiProfile.ps1','Resolve-ProfileRunner.ps1','Export-TextProfile.ps1','Export-BackendIdentity.ps1','Export-EditorLibraryShare.ps1','Export-ActionResponse.ps1','Export-SeriesMeans.ps1','Export-CorrectionReport.ps1','Export-RouteWall.ps1','Confirm-OwnedCleanup.ps1','README.md','route.local.example.json','route.output.example.json')){Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $destination}
dotnet publish (Join-Path $PSScriptRoot 'Runner/Runner.csproj') -c Release -r win-x64 --self-contained true -p:DocViewTiffBackend=Managed -o (Join-Path $destination 'Runner/published') --nologo
if($LASTEXITCODE -ne 0){throw 'Self-contained profiling runner publish failed'}
dotnet publish (Join-Path $PSScriptRoot 'ConversionOracle/ConversionOracle.csproj') -c Release -r win-x64 --self-contained true -o (Join-Path $destination 'ConversionOracle') --nologo
if($LASTEXITCODE -ne 0){throw 'Self-contained independent conversion oracle publish failed'}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'ConversionOracle/REFERENCE-CONTRACT.md') -Destination (Join-Path $destination 'ConversionOracle')
$files=Get-ChildItem -LiteralPath $destination -Recurse -File|ForEach-Object {[pscustomobject]@{Path=$_.FullName.Substring($destination.Length+1);Bytes=$_.Length;Sha256=(Get-FileHash -LiteralPath $_.FullName).Hash}}
[pscustomobject]@{Kind='GUI_PROFILE_AUTOMATION_ONLY';Utc=[DateTime]::UtcNow.ToString('o');Files=@($files)}|ConvertTo-Json -Depth 5|Set-Content (Join-Path $destination 'automation-manifest.json') -Encoding UTF8
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip=$destination+'.zip'
[IO.Compression.ZipFile]::CreateFromDirectory($destination,$zip,[IO.Compression.CompressionLevel]::Optimal,$false)
[pscustomobject]@{Directory=$destination;Zip=$zip;Sha256=(Get-FileHash -LiteralPath $zip).Hash;DomainRequiresSdk=$false;IncludesDocView=$false;IncludesIndependentConversionOracle=$true;IncludesExactSourceMenuTestHost=[bool]$NativeMenuGuardDirectory;IncludesExactSourceDisplayedProof=[bool]$DisplayedPdfProofDirectory;IncludesDocumentsOrCredentials=$false}
