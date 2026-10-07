<# .SYNOPSIS Creates a fresh private result directory sharing immutable synthetic fixtures through hard links. #>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$CorpusRoot,[Parameter(Mandatory)][string]$ResultDirectory)
$ErrorActionPreference='Stop'
$source=[IO.Path]::GetFullPath($CorpusRoot);$result=[IO.Path]::GetFullPath($ResultDirectory)
foreach($path in @($source,$result)){if(-not $path.StartsWith([IO.Path]::GetTempPath(),[StringComparison]::OrdinalIgnoreCase)){throw 'Private TEMP required'}}
if(Test-Path -LiteralPath $result){throw 'Fresh result directory required'}
$items=Get-Content -LiteralPath (Join-Path $source 'corpus.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$null=New-Item -ItemType Directory -Path (Join-Path $result 'corpus/small')
foreach($item in $items){
    if($item.Name -notmatch '^(small/)?[a-z0-9-]+\.(tif|pdf)$'){throw 'Closed fixture names required'}
    $original=Join-Path $source ('corpus/'+$item.Name)
    if((Get-FileHash -LiteralPath $original -Algorithm SHA256).Hash -ne $item.Sha256){throw 'Fixture hash mismatch'}
    $null=New-Item -ItemType HardLink -Path (Join-Path $result ('corpus/'+$item.Name)) -Target $original
}
Copy-Item -LiteralPath (Join-Path $source 'corpus.json') -Destination (Join-Path $result 'corpus.json')
