[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$PinnedSource,[Parameter(Mandatory=$true)][string]$ExpectedCommit,[Parameter(Mandatory=$true)][string]$ArtifactDirectory)
$ErrorActionPreference='Stop'
$source=[IO.Path]::GetFullPath($PinnedSource)
$commit=git -C $source rev-parse HEAD
if($LASTEXITCODE -ne 0 -or $commit -ne $ExpectedCommit){throw 'Exact product source required'}
git -C $source diff --quiet HEAD -- src tests Directory.Build.props Directory.Build.targets
if($LASTEXITCODE -ne 0){throw 'Product/build source is modified'}
$tree=git -C $source rev-parse 'HEAD^{tree}'
$destination=Join-Path ([IO.Path]::GetFullPath($ArtifactDirectory)) ('DocView-NativeMenuGuard-'+[guid]::NewGuid().ToString('N'))
$null=[IO.Directory]::CreateDirectory($destination)
dotnet publish (Join-Path $PSScriptRoot 'NativeMenuGuardProof/NativeMenuGuardProof.csproj') -c Release -r win-x64 --self-contained true "-p:DocViewPinnedSource=$source" -p:DocViewTiffAssetsRid=win-x64 -p:DocViewSkipPublishedWorkers=true -p:DocViewTiffBackend=Managed -o $destination --nologo -v:q *> (Join-Path $destination 'build.log')
if($LASTEXITCODE -ne 0){throw ('Native menu source proof build failed: '+$destination)}
$files=@(Get-ChildItem -LiteralPath $destination -File | Where-Object {$_.Extension -in @('.exe','.dll','.json')} | ForEach-Object {[pscustomobject]@{Path=$_.Name;Sha256=(Get-FileHash -LiteralPath $_.FullName).Hash}})
[pscustomobject]@{Schema='DOCVIEW-EXACT-SOURCE-MENU-GUARD-v1';SourceCommit=$commit;SourceTree=$tree;HostSourceCommit=(git -C $PSScriptRoot rev-parse HEAD);Files=$files;SimulatedMetadataAuthorizationAndPixels=$true;NativeProductCommands=$true;DirectViewModelCommands=$false}|ConvertTo-Json -Depth 5|Set-Content (Join-Path $destination 'source-contract.json') -Encoding UTF8
[pscustomobject]@{Directory=$destination;Executable=(Join-Path $destination 'NativeMenuGuardProof.exe');ContractSha256=(Get-FileHash (Join-Path $destination 'source-contract.json')).Hash;SourceCommit=$commit;SourceTree=$tree}
