[CmdletBinding()]
param([switch]$Build)
$ErrorActionPreference='Stop'
$nodeVersion='24.22.1'
$archiveName="node-v$nodeVersion-win-x64.zip"
$expected='d2046d28c2c3dcd211ac5145c0bf30e2047ef9dfb306693c8c6e2eccd8b95fa5'
$devRoot=Join-Path $env:LOCALAPPDATA 'DocViewDevTools'
$nodeRoot=Join-Path $devRoot "node-v$nodeVersion-win-x64"
$archive=Join-Path $devRoot $archiveName
New-Item -ItemType Directory -Path $devRoot -Force|Out-Null
if(-not(Test-Path -LiteralPath $archive)){Invoke-WebRequest "https://nodejs.org/dist/v$nodeVersion/$archiveName" -OutFile $archive}
if((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant() -ne $expected){throw 'Official Node checksum mismatch'}
if(-not(Test-Path -LiteralPath $nodeRoot)){Expand-Archive -LiteralPath $archive -DestinationPath $devRoot}
$node=Join-Path $nodeRoot 'node.exe'
$signature=Get-AuthenticodeSignature -FilePath $node
if($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch 'OpenJS Foundation'){throw 'Node Authenticode verification failed'}
if((& $node --version) -ne "v$nodeVersion"){throw 'Node version mismatch'}
$npm=Join-Path $nodeRoot 'node_modules\npm\bin\npm-cli.js'
Push-Location $PSScriptRoot
try{
    & $node $npm ci --ignore-scripts --no-audit --no-fund
    if($LASTEXITCODE){throw 'npm ci failed'}
    dotnet restore Inspector/Inspector.csproj -p:Configuration=Release -p:DocViewTiffBackend=Native --locked-mode -v:q
    if($LASTEXITCODE){throw 'FlaUI locked restore failed'}
    if($Build){
        dotnet build Inspector/Inspector.csproj -c Release -p:DocViewTiffBackend=Native --no-restore -v:q
        if($LASTEXITCODE){throw 'Inspector build failed'}
        dotnet build FixtureHost/FixtureHost.csproj -c Release -p:DocViewTiffBackend=Native -p:DocViewSkipPublishedWorkers=true -p:BuildProjectReferences=false -v:q
        if($LASTEXITCODE){throw 'Fixture host build failed'}
    }
}finally{Pop-Location}
[pscustomobject]@{Node=$node;Version=$nodeVersion;Npm=(& $node $npm --version);Sha256=$expected;Signature=$signature.Status.ToString()}|ConvertTo-Json
