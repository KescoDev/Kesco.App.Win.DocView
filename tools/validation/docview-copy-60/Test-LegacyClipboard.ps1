#requires -Version 5.1
[CmdletBinding()]
param([Parameter(Mandatory)][string]$LegacyRoot, [Parameter(Mandatory)][string]$Output)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath($Output)
if(Test-Path -LiteralPath $root){throw 'Use a new evidence directory.'}
$null=New-Item -ItemType Directory -Path $root
$sources=@((Join-Path $PSScriptRoot 'Probe.cs'),
    (Join-Path $LegacyRoot 'Kesco.App.Win.DocView/Context.cs'),
    (Join-Path $LegacyRoot 'Kesco.App.Win.DocView/Misc/ContextMode.cs')) | ForEach-Object {(Resolve-Path -LiteralPath $_).Path}
$compiler=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$program=Join-Path $root 'DocView.exe'
& $compiler /nologo /target:exe /r:System.Windows.Forms.dll "/out:$program" @sources
if($LASTEXITCODE -ne 0){throw 'Framework fixture compilation failed.'}
Get-FileHash -LiteralPath $sources -Algorithm SHA256 | Select-Object Path,Hash | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $root 'source-hashes.json') -Encoding UTF8
$process=Start-Process -FilePath $program -ArgumentList @('write',('"'+$root+'"')) -PassThru -WindowStyle Hidden
try {
    if(-not $process.WaitForExit(15000)){$process.Kill();throw 'Legacy clipboard probe timed out.'}
    $process.Refresh(); if($process.ExitCode -ne 0){throw 'Legacy clipboard assertions failed.'}
} finally {$process.Dispose()}
Get-Content -LiteralPath (Join-Path $root 'writer.txt'),(Join-Path $root 'reader.txt')
