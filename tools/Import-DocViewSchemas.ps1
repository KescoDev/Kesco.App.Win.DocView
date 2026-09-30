<#
.SYNOPSIS
Imports the approved, partial DocView schema into three initially absent local databases.
.DESCRIPTION
Development tooling only; this is not the application's persistence provider.
Checks the export manifest before any write, uses Windows authentication to localhost,
preserves supplied schema batches and session SET options, and retries dependency failures.
Each batch has its own transaction so a failed attempt can safely be retried. Original
exports are never modified. Security principals and CLR objects are explicitly deferred.
The caller owns the synchronous script invocation. Commands have a 30 second timeout;
dependency passes stop when no progress is made, with a hard limit of 20 passes.
No business procedures are executed. The report contains object labels and errors, not SQL bodies.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$SchemaDirectory,
    [Parameter(Mandatory = $true)][string]$ReportPath,
    [string]$ScriptDomPath = 'C:\Program Files\Microsoft SQL Server Management Studio 22\Release\Common7\IDE\Extensions\Application\Microsoft.SqlServer.TransactSql.ScriptDom.dll'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -Path $ScriptDomPath
$allowedNames = @('Документы', 'Справочники', 'Инвентаризация')
$manifest = Get-Content -LiteralPath (Join-Path $SchemaDirectory 'manifest.json') -Raw -Encoding UTF8 | ConvertFrom-Json
if (-not $manifest.schemaOnly -or $manifest.databases.Count -ne 3) { throw 'Expected the three schema-only exports.' }
if (@($manifest.databases.name | Sort-Object -Unique).Count -ne 3) { throw 'Duplicate database name.' }

function New-LocalConnection([string]$Database) {
    if ($Database -ne 'master' -and $Database -notin $allowedNames) { throw 'Database outside approved scope.' }
    $connection = New-Object System.Data.SqlClient.SqlConnection ('Server=localhost;Database=' + $Database + ';Integrated Security=true;Connect Timeout=5;Application Name=DocViewSchemaImport')
    $connection.Open()
    return $connection
}

function Invoke-OwnedCommand($Connection, [string]$Sql, $Transaction = $null) {
    $command = $Connection.CreateCommand()
    try {
        $command.CommandText = $Sql
        $command.CommandTimeout = 30
        if ($null -ne $Transaction) { $command.Transaction = $Transaction }
        $null = $command.ExecuteNonQuery()
    } finally { $command.Dispose() }
}

$parser = New-Object Microsoft.SqlServer.TransactSql.ScriptDom.TSql160Parser $true
$plan = New-Object 'System.Collections.Generic.List[object]'
$omissions = New-Object 'System.Collections.Generic.List[object]'
$sources = New-Object 'System.Collections.Generic.List[object]'
$schemaRoot = [IO.Path]::GetFullPath((Resolve-Path -LiteralPath $SchemaDirectory).Path).TrimEnd('\') + '\'

# Lexical GO tokens avoid splitting a SQL string or a module comment that contains "GO".
foreach ($database in $manifest.databases) {
    if ($database.name -notin $allowedNames) { throw 'Unexpected database name.' }
    if ($database.collation -ne 'Cyrillic_General_CI_AS' -or [int]$database.compatibilityLevel -notin @(100, 130)) { throw 'Unexpected database options.' }
    $file = [IO.Path]::GetFullPath((Join-Path $schemaRoot $database.file))
    if (-not $file.StartsWith($schemaRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Schema file outside input directory.' }
    $hash = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash
    if ($hash -ne $database.sha256) { throw ('Hash mismatch: ' + $database.file) }
    $sources.Add([pscustomobject]@{ Database = $database.name; File = $database.file; Sha256 = $hash; Compatibility = $database.compatibilityLevel; Collation = $database.collation })
    $text = [IO.File]::ReadAllText($file)
    $reader = New-Object IO.StringReader $text
    $lexErrors = $null
    try { $tokens = $parser.GetTokenStream($reader, [ref]$lexErrors) } finally { $reader.Dispose() }
    if ($lexErrors.Count -gt 0) { throw ('Lexical error in ' + $database.file) }
    $boundaries = @($tokens | Where-Object { $_.TokenType.ToString() -eq 'Go' })
    $offset = 0
    $line = 1
    $settings = [ordered]@{}
    foreach ($boundary in @($boundaries) + @([pscustomobject]@{ Offset = $text.Length; Text = ''; Line = 0 })) {
        $sql = $text.Substring($offset, $boundary.Offset - $offset)
        $batchLine = $line
        $offset = $boundary.Offset + $boundary.Text.Length
        $line = $boundary.Line
        $batchReader = New-Object IO.StringReader $sql
        $parseErrors = $null
        try { $fragment = $parser.Parse($batchReader, [ref]$parseErrors) } finally { $batchReader.Dispose() }
        $significant = @($fragment.ScriptTokenStream | Where-Object { $_.TokenType.ToString() -notin @('WhiteSpace', 'SingleLineComment', 'MultilineComment', 'EndOfFile') })
        if ($significant.Count -eq 0) { continue }
        $clean = $sql.Substring($significant[0].Offset).Trim()
        $sourceLine = $batchLine + $significant[0].Line - 1
        # Literal tokens (notably an assembly's entire hex image) are never report labels.
        $label = ($significant | Select-Object -First 5 | ForEach-Object {
            if ($_.TokenType.ToString() -match 'Literal|^Binary$|^Integer$|^Numeric$|^Real$') { '<literal>' }
            elseif ($_.Text.Length -gt 200) { '<long-token>' }
            else { $_.Text }
        }) -join ' '
        $record = [ordered]@{ Database = $database.name; File = $database.file; Line = $sourceLine; Object = $label }

        # The exported CREATE DATABASE header is syntactically broken. Equivalent, scoped
        # CREATE DATABASE/ALTER DATABASE commands below preserve its manifest options.
        if ($clean -match '(?is)^IF\s+DB_ID\(' -or $clean -match '(?is)^(USE\b|ALTER\s+DATABASE\b)') { continue }
        if ($clean -match '(?is)^SET\s+(\w+)\s+(ON|OFF)\s*;?\s*$') {
            $settings[$matches[1].ToUpperInvariant()] = $matches[2].ToUpperInvariant()
            continue
        }
        if ($clean -match '(?is)^CREATE\s+(USER|ROLE)\b') {
            $record.Reason = 'Security principal deferred by user-approved partial import'
            $omissions.Add([pscustomobject]$record)
            continue
        }
        if ($clean -match '(?is)^CREATE\s+ASSEMBLY\b' -or $clean -match '(?is)\bEXTERNAL\s+NAME\s+\[') {
            $record.Reason = 'CLR assembly or CLR module deferred by user-approved partial import'
            $record.ParseErrorCount = $parseErrors.Count
            $omissions.Add([pscustomobject]$record)
            continue
        }
        if ($parseErrors.Count -gt 0) { throw ('Unexpected SQL syntax error: ' + $database.file + ':' + $sourceLine) }
        $nodes = @($fragment.Batches | ForEach-Object { $_.Statements })
        foreach ($node in $nodes) {
            if ($node.GetType().Name -notin @('CreateTableStatement','CreateViewStatement','CreateProcedureStatement','CreateFunctionStatement','CreateTriggerStatement','CreateIndexStatement','AlterTableAddTableElementStatement','AlterTableConstraintModificationStatement','AlterTableTriggerModificationStatement','ExecuteStatement','PredicateSetStatement')) {
                throw ('Statement outside reviewed import scope: ' + $node.GetType().Name)
            }
            if ($node.GetType().Name -eq 'ExecuteStatement' -and $clean -notmatch '(?is)^EXEC(?:UTE)?\s+sys\.sp_addextendedproperty\b') { throw 'Unexpected top-level procedure execution.' }
        }
        $prefix = ($settings.GetEnumerator() | ForEach-Object { 'SET ' + $_.Key + ' ' + $_.Value + ';' }) -join ' '
        $plan.Add([pscustomobject]@{ Identity = [pscustomobject]$record; Sql = $sql; Settings = $prefix; ErrorNumbers = @(); ErrorMessage = ''; Attempts = 0 })
    }
}

$master = New-LocalConnection 'master'
try {
    # Refuse all existing target databases before creating even the first one.
    foreach ($name in $allowedNames) {
        $check = $master.CreateCommand()
        try {
            $check.CommandText = 'SELECT DB_ID(@name)'
            $check.CommandTimeout = 5
            $null = $check.Parameters.Add('@name', [Data.SqlDbType]::NVarChar, 128)
            $check.Parameters['@name'].Value = $name
            if ($check.ExecuteScalar() -isnot [DBNull]) { throw ('Target database already exists: ' + $name) }
        } finally { $check.Dispose() }
    }
    foreach ($database in $manifest.databases) {
        $quoted = '[' + $database.name.Replace(']', ']]') + ']'
        Invoke-OwnedCommand $master ('CREATE DATABASE ' + $quoted + ' COLLATE Cyrillic_General_CI_AS')
        Invoke-OwnedCommand $master ('ALTER DATABASE ' + $quoted + ' SET COMPATIBILITY_LEVEL = ' + [int]$database.compatibilityLevel)
        Write-Output ('INFO: Created ' + $database.name)
    }
} finally { $master.Dispose() }

$connections = @{}
$successful = 0
$pending = @($plan.ToArray())
$pass = 0
try {
    foreach ($name in $allowedNames) {
        $connections[$name] = New-LocalConnection $name
        Invoke-OwnedCommand $connections[$name] 'SET ANSI_NULLS ON; SET ANSI_PADDING ON; SET ANSI_WARNINGS ON; SET ARITHABORT ON; SET CONCAT_NULL_YIELDS_NULL ON; SET QUOTED_IDENTIFIER ON; SET NUMERIC_ROUNDABORT OFF;'
    }
    do {
        $pass++
        $progress = 0
        $failed = New-Object 'System.Collections.Generic.List[object]'
        foreach ($batch in $pending) {
            $connection = $connections[$batch.Identity.Database]
            if ($connection.State -ne [Data.ConnectionState]::Open) { throw 'SQL connection lost; inspect partial import before resuming.' }
            if ($batch.Settings) { Invoke-OwnedCommand $connection $batch.Settings }
            $transaction = $connection.BeginTransaction()
            $batch.Attempts++
            try {
                Invoke-OwnedCommand $connection $batch.Sql $transaction
                $transaction.Commit()
                $progress++
                $successful++
            } catch {
                $failure = $_.Exception.GetBaseException()
                try { $transaction.Rollback() } catch { }
                if ($failure -isnot [Data.SqlClient.SqlException]) { throw }
                $batch.ErrorNumbers = @($failure.Errors | ForEach-Object { $_.Number } | Sort-Object -Unique)
                $batch.ErrorMessage = $failure.Message
                $failed.Add($batch)
            } finally { $transaction.Dispose() }
        }
        $pending = @($failed.ToArray())
        Write-Output ('INFO: Pass {0}: applied={1}, pending={2}' -f $pass, $progress, $pending.Count)
    } while ($pending.Count -gt 0 -and $progress -gt 0 -and $pass -lt 20)

    $summaries = foreach ($name in $allowedNames) {
        $command = $connections[$name].CreateCommand()
        try {
            $command.CommandTimeout = 10
            $command.CommandText = "SELECT (SELECT COUNT(*) FROM sys.tables WHERE is_ms_shipped=0) AS Tables, (SELECT COUNT(*) FROM sys.views WHERE is_ms_shipped=0) AS Views, (SELECT COUNT(*) FROM sys.procedures WHERE is_ms_shipped=0) AS Procedures, (SELECT COUNT(*) FROM sys.objects WHERE type IN ('FN','IF','TF','FS','FT') AND is_ms_shipped=0) AS Functions, (SELECT COUNT(*) FROM sys.triggers WHERE is_ms_shipped=0) AS Triggers, (SELECT COUNT(*) FROM sys.foreign_keys) AS ForeignKeys, (SELECT SUM(rows) FROM sys.partitions p JOIN sys.tables t ON t.object_id=p.object_id WHERE p.index_id IN (0,1) AND t.is_ms_shipped=0) AS TableRows;"
            $reader = $command.ExecuteReader()
            try {
                $null = $reader.Read()
                $row = [ordered]@{ Database = $name }
                for ($i = 0; $i -lt $reader.FieldCount; $i++) { $row[$reader.GetName($i)] = $reader.GetValue($i) }
                [pscustomobject]$row
            } finally { $reader.Dispose() }
        } finally { $command.Dispose() }
    }
    $failures = foreach ($batch in $pending) {
        [pscustomobject]@{ Database = $batch.Identity.Database; File = $batch.Identity.File; Line = $batch.Identity.Line; Object = $batch.Identity.Object; Attempts = $batch.Attempts; ErrorNumbers = $batch.ErrorNumbers; ErrorMessage = $batch.ErrorMessage }
    }
    $report = [ordered]@{
        ImportedAtUtc = [DateTime]::UtcNow.ToString('o'); Server = 'localhost'; Authentication = 'Windows'; Complete = $false
        Mode = 'User-approved partial schema import'; Sources = @($sources.ToArray()); SuccessfulBatches = $successful; Passes = $pass
        Summaries = @($summaries); Deferred = @($omissions.ToArray()); Failed = @($failures)
    }
    $report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $ReportPath -Encoding UTF8
    $summaries | ConvertTo-Json -Compress
    Write-Output ('INFO: Deferred={0}, Failed={1}, Report={2}' -f $omissions.Count, $pending.Count, $ReportPath)
} finally {
    foreach ($connection in $connections.Values) { $connection.Dispose() }
}
