[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$GuiProfileBundleDirectory,[string]$ArtifactDirectory=(Join-Path $env:LOCALAPPDATA 'DocView\QualityArtifacts'))
$ErrorActionPreference='Stop'
$destination=Join-Path ([IO.Path]::GetFullPath($ArtifactDirectory)) ('DocView-QualityToolkit-'+[guid]::NewGuid().ToString('N'));$null=[IO.Directory]::CreateDirectory($destination)
dotnet publish (Join-Path $PSScriptRoot 'Oracle/Oracle.csproj') -c Release -r win-x64 --self-contained true -o (Join-Path $destination 'Oracle') --nologo
if($LASTEXITCODE -ne 0){throw 'Standalone oracle publish failed'}
$runner=Join-Path $GuiProfileBundleDirectory 'Runner/published';if(!(Test-Path (Join-Path $runner 'Runner.exe'))){throw 'Exact existing GUI profiler bundle required'}
Copy-Item -LiteralPath $runner -Destination (Join-Path $destination 'Runner') -Recurse
Copy-Item (Join-Path $PSScriptRoot 'Invoke-QualityValidation.ps1') $destination
Copy-Item (Join-Path $PSScriptRoot 'Invoke-CompatibilityValidation.ps1') $destination
& (Join-Path $destination 'Oracle/Oracle.exe') --self-test;if($LASTEXITCODE -ne 0){throw 'Independent oracle self-test failed'}
& (Join-Path $destination 'Oracle/Oracle.exe') --generate (Join-Path $destination 'fixtures');if($LASTEXITCODE -ne 0){throw 'Small fixture generation failed'}
& (Join-Path $destination 'Oracle/Oracle.exe') --generate-compatibility (Join-Path $destination 'compatibility-fixtures');if($LASTEXITCODE -ne 0){throw 'Small compatibility fixture generation failed'}
$dotnetInstallation=Split-Path (Get-Command dotnet -ErrorAction Stop).Source
foreach($name in @('LICENSE.txt','ThirdPartyNotices.txt')){$license=Join-Path $dotnetInstallation $name;if(!(Test-Path $license)){throw 'Installed .NET redistribution license missing'};Copy-Item $license (Join-Path $destination ('DotNet-'+$name))}
$files=Get-ChildItem $destination -File -Recurse|ForEach-Object {[pscustomobject]@{Path=$_.FullName.Substring($destination.Length+1);Sha256=(Get-FileHash $_.FullName).Hash;Bytes=$_.Length}}
[pscustomobject]@{Kind='INDEPENDENT_QUALITY_TOOLKIT';ProductIncluded=$false;SdkRequired=$false;PerformanceCorpusIncluded=$false;SmallSyntheticCorrectnessFixtures=$true;Files=@($files)}|ConvertTo-Json -Depth 5|Set-Content (Join-Path $destination 'toolkit-manifest.json') -Encoding UTF8
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip=$destination+'.zip';[IO.Compression.ZipFile]::CreateFromDirectory($destination,$zip,[IO.Compression.CompressionLevel]::Optimal,$false)
[pscustomobject]@{Directory=$destination;Zip=$zip;Sha256=(Get-FileHash $zip).Hash;SdkRequired=$false}
