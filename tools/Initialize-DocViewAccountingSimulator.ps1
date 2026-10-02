<#
.SYNOPSIS
Creates the user-authorized isolated accounting directory on the local default SQL Server instance.
.DESCRIPTION
Windows authentication only; refuses remote/named instances and pre-existing databases without our marker.
Creates no logins, grants, linked servers or objects in the three imported databases. Fixtures are fictional.
Reruns insert missing fixture IDs without overwriting edited rows. Explicitly sets separate accounting
environment configuration for the current process and current Windows user after successful initialization.
Owns and disposes each SQL connection/command; finite connect and command deadlines, no credentials output.
#>
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$databaseName = 'DocView_Accounting_Sim'
$connection = New-Object System.Data.SqlClient.SqlConnection 'Server=localhost;Initial Catalog=master;Integrated Security=true;Connect Timeout=5;Application Name=DocView.AccountingSimulator.Setup;Encrypt=true;TrustServerCertificate=true'
function Invoke-SimulatorScalar([string]$query) {
    $command = $connection.CreateCommand()
    try { $command.CommandText = $query; $command.CommandTimeout = 30; return $command.ExecuteScalar() }
    finally { $command.Dispose() }
}
try {
    $connection.Open()
    $machine = [string](Invoke-SimulatorScalar "SELECT CONVERT(nvarchar(128),SERVERPROPERTY('MachineName'))")
    $instance = Invoke-SimulatorScalar "SELECT SERVERPROPERTY('InstanceName')"
    if ($machine -ine $env:COMPUTERNAME -or ($null -ne $instance -and $instance -isnot [DBNull])) {
        throw 'Refusing setup outside the local default MSSQLSERVER instance.'
    }
    $exists = Invoke-SimulatorScalar "SELECT DB_ID(N'DocView_Accounting_Sim')"
    if ($null -eq $exists -or $exists -is [DBNull]) {
        $null = Invoke-SimulatorScalar 'CREATE DATABASE [DocView_Accounting_Sim]'
        $connection.ChangeDatabase($databaseName)
        $null = Invoke-SimulatorScalar "EXEC sys.sp_addextendedproperty @name=N'DocViewSimulator',@value=N'AccountingDirectory-v1'"
    } else {
        $connection.ChangeDatabase($databaseName)
        $marker = Invoke-SimulatorScalar "SELECT CONVERT(nvarchar(100),value) FROM sys.extended_properties WHERE class=0 AND name=N'DocViewSimulator'"
        if ($marker -ne 'AccountingDirectory-v1') { throw 'Existing database is not marked as the DocView accounting simulator.' }
    }
    $fixturePath = Join-Path $PSScriptRoot 'fixtures/seed-accounting-simulator.sql'
    $count = Invoke-SimulatorScalar ([IO.File]::ReadAllText($fixturePath,[Text.Encoding]::UTF8))
    [Environment]::SetEnvironmentVariable('DOCVIEW_ACCOUNTING_SQL_SERVER','localhost','User')
    [Environment]::SetEnvironmentVariable('DOCVIEW_ACCOUNTING_SQL_DATABASE',$databaseName,'User')
    $env:DOCVIEW_ACCOUNTING_SQL_SERVER = 'localhost'
    $env:DOCVIEW_ACCOUNTING_SQL_DATABASE = $databaseName
    Write-Output "Accounting simulator ready: localhost / $databaseName; eligible directory entries: $count."
} finally { $connection.Dispose() }
