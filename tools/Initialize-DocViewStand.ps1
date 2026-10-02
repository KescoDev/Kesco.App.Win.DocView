<#
.SYNOPSIS
Creates the explicitly authorized synthetic employees/documents in the dedicated localhost stand.
.DESCRIPTION
Keeps existing triggers/constraints enabled. One transaction spans the three databases;
any failure rolls back all inserts. Refuses populated non-fixture tables and active UDP
subscriptions. No schema/login/role changes. A repeat run inspects the known fixture
and fills missing search-name copies only on marked synthetic persons, using the
same existing normalization functions as legacy person procedures.
Writes a data manifest outside Git for later replacement by a real database restore.
#>
[CmdletBinding()]
param([string]$ManifestPath = (Join-Path $env:LOCALAPPDATA 'DocView\StandFixtures\workspace-v1.json'))
$ErrorActionPreference = 'Stop'
$connection = New-Object System.Data.SqlClient.SqlConnection 'Server=localhost;Database=Документы;Integrated Security=true;Connect Timeout=5;Application Name=DocView.TestData'
$transaction = $null
try {
    $connection.Open()
    $guard = $connection.CreateCommand()
    $guard.CommandText = "SELECT CASE WHEN CONVERT(nvarchar(128),SERVERPROPERTY('MachineName'))=@machine AND CONVERT(nvarchar(128),SERVERPROPERTY('Edition')) LIKE '%Developer%' THEN 1 ELSE 0 END"
    $null = $guard.Parameters.AddWithValue('@machine',$env:COMPUTERNAME)
    if ([int]$guard.ExecuteScalar() -ne 1) { throw 'This fixture is restricted to the local Developer Edition stand.' }
    $transaction = $connection.BeginTransaction()
    $command = $connection.CreateCommand()
    $command.Transaction = $transaction
    $command.CommandTimeout = 60
    $command.CommandText = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'fixtures\seed-workspace.sql'),[Text.Encoding]::UTF8)
    $null = $command.ExecuteNonQuery()
    $command.CommandText = @'
SELECT N'Employee' Kind,КодСотрудника Id,Сотрудник Label FROM Инвентаризация.dbo.Сотрудники WHERE Примечания=N'DOCVIEW-TEST-v1'
UNION ALL SELECT N'Document',КодДокумента,НомерДокумента FROM dbo.Документы WHERE Описание LIKE N'DOCVIEW-TEST-v1:%'
UNION ALL SELECT N'Folder',КодПапкиДокументов,ПапкаДокументов FROM dbo.ПапкиДокументов
UNION ALL SELECT N'DocumentType',КодТипаДокумента,ТипДокумента FROM dbo.ТипыДокументов
UNION ALL SELECT N'Person',КодЛица,Кличка FROM Справочники.dbo.Лица WHERE Примечание LIKE N'DOCVIEW-TEST-v1:%';
'@
    $reader=$command.ExecuteReader()
    $rows=[Collections.Generic.List[object]]::new()
    while($reader.Read()){ $rows.Add([pscustomobject]@{Kind=$reader.GetString(0);Id=$reader.GetInt32(1);Label=$reader.GetString(2)}) }
    $reader.Close()
    $transaction.Commit()
    $transaction.Dispose(); $transaction=$null
    $manifest=[pscustomobject]@{Fixture='DOCVIEW-TEST-v1';Server='localhost';CreatedUtc=[DateTime]::UtcNow.ToString('o');Source='Synthetic; no production data';SchemaChanged=$false;Rows=$rows.ToArray()}
    $fullPath=[IO.Path]::GetFullPath($ManifestPath)
    $null=[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($fullPath))
    [IO.File]::WriteAllText($fullPath,($manifest|ConvertTo-Json -Depth 5),[Text.UTF8Encoding]::new($true))
    [pscustomobject]@{Success=$true;Manifest=$fullPath;Counts=@($rows|Group-Object Kind|Select-Object Name,Count)}
}
catch {
    if($transaction){ try{$transaction.Rollback()}catch{} }
    throw
}
finally { if($transaction){$transaction.Dispose()}; $connection.Dispose() }
