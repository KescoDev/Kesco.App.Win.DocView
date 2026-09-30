<#
.SYNOPSIS
Checks checksum refusal and refusal to overwrite the already imported stand.
.DESCRIPTION
Requires all three approved local databases to exist before invoking the importer.
Test inputs are tiny temporary manifests; source exports and live schemas are not changed.
#>
[CmdletBinding()]
param([Parameter(Mandatory = $true)][string]$SchemaDirectory)
$ErrorActionPreference = 'Stop'
$connection = [Data.SqlClient.SqlConnection]::new('Server=localhost;Database=master;Integrated Security=true;Connect Timeout=5')
try {
    $connection.Open()
    $command = $connection.CreateCommand()
    try {
        $command.CommandTimeout = 5
        $command.CommandText = "SELECT COUNT(*) FROM sys.databases WHERE name IN (N'Документы',N'Справочники',N'Инвентаризация')"
        if ([int]$command.ExecuteScalar() -ne 3) { throw 'Guard test requires the three already imported databases.' }
    } finally { $command.Dispose() }
} finally { $connection.Dispose() }

$temporary = Join-Path ([IO.Path]::GetTempPath()) ('docview-import-guards-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $temporary
try {
    $manifest = Get-Content -LiteralPath (Join-Path $SchemaDirectory 'manifest.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $manifest.databases[0].file = 'invalid.sql'
    $manifest.databases[0].sha256 = '0' * 64
    [IO.File]::WriteAllText((Join-Path $temporary 'invalid.sql'), '-- harmless deliberately mismatched content')
    $manifest | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $temporary 'manifest.json') -Encoding UTF8
    $rejected = $false
    try { & "$PSScriptRoot\Import-DocViewSchemas.ps1" -SchemaDirectory $temporary -ReportPath (Join-Path $temporary 'unexpected.json') }
    catch { if ($_.Exception.Message -like 'Hash mismatch:*') { $rejected = $true } else { throw } }
    if (-not $rejected) { throw 'Mismatched checksum was accepted.' }
    $rejected = $false
    try { & "$PSScriptRoot\Import-DocViewSchemas.ps1" -SchemaDirectory $SchemaDirectory -ReportPath (Join-Path $temporary 'unexpected.json') }
    catch { if ($_.Exception.Message -like 'Target database already exists:*') { $rejected = $true } else { throw } }
    if (-not $rejected) { throw 'Existing database was accepted.' }
    if (Test-Path -LiteralPath (Join-Path $temporary 'unexpected.json')) { throw 'Refused import unexpectedly wrote a report.' }
    [pscustomobject]@{ Scenario = 'Schema import guards'; Success = $true; Checks = @('hash-mismatch-before-write','existing-database-before-write') }
} finally {
    foreach ($file in @('invalid.sql','manifest.json','unexpected.json')) {
        $path = Join-Path $temporary $file
        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path }
    }
    Remove-Item -LiteralPath $temporary
}
