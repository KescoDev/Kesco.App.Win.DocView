#requires -Version 5.1
[CmdletBinding()]
param(
    [ValidateSet('Managed','Native')][string]$DocViewTiffBackend = 'Managed',
    [string]$PrinterHostExecutable,
    [string]$EvidenceRoot = (Join-Path $env:TEMP ('DocView-UserUi-' + [guid]::NewGuid().ToString('N')))
)
$ErrorActionPreference = 'Stop'
$checkout = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
$evidence = [IO.Path]::GetFullPath($EvidenceRoot)
New-Item -ItemType Directory -Path $evidence -Force | Out-Null
$project = Join-Path $PSScriptRoot 'TreeNavigationProof.csproj'
& dotnet build $project -c Release ('-p:DocViewTiffBackend=' + $DocViewTiffBackend) -p:DocViewSkipPublishedWorkers=true *> (Join-Path $evidence 'build.txt')
if ($LASTEXITCODE -ne 0) { throw ('Proof build failed; see ' + (Join-Path $evidence 'build.txt')) }
$executable = Join-Path $PSScriptRoot ('bin/tiff/' + $DocViewTiffBackend + '/Release/net10.0-windows/TreeNavigationProof.exe')
$arguments = @(('"{0}"' -f $evidence))
if ($PrinterHostExecutable) { $arguments += ('"{0}"' -f (Resolve-Path -LiteralPath $PrinterHostExecutable).Path) }
$owned = Start-Process -FilePath $executable -ArgumentList $arguments -WindowStyle Hidden -PassThru
$ownedStart = $owned.StartTime
$ownedSession = $owned.SessionId
try {
    if (-not $owned.WaitForExit(45000)) { throw 'Owned WPF proof exceeded its finite 45-second supervisor.' }
    $proofPath = Join-Path $evidence 'proof.json'
    $proof = Get-Content -LiteralPath $proofPath -Raw | ConvertFrom-Json
    if (-not $proof.Passed) { throw ('WPF proof failed; see ' + $proofPath) }
    Write-Output $proofPath
}
finally {
    $owned.Refresh()
    if (-not $owned.HasExited) {
        $current = Get-Process -Id $owned.Id -ErrorAction SilentlyContinue
        if ($current -and $current.StartTime -eq $ownedStart -and $current.SessionId -eq $ownedSession) {
            Stop-Process -Id $current.Id
            if (-not $owned.WaitForExit(5000)) { Write-Warning 'Owned proof process did not exit after termination.' }
        }
    }
    $owned.Dispose()
}
