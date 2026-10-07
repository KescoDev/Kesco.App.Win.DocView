<#
.SYNOPSIS
Adds an independent workspace for the explicitly authorized synthetic admin employee.
.DESCRIPTION
Requires the existing local Developer Edition fixture and both Windows SID bindings.
Copies only operator folder membership and document rights, not documents or files.
Keeps employee 1/Nick untouched. Existing triggers own audit fields and folder intervals.
One bounded transaction refuses partial or changed workspaces; repeat runs verify only.
No schema, SQL login, OS permission, production or fixture reset operations.
#>
[CmdletBinding()]
param([string]$ManifestPath=(Join-Path $env:LOCALAPPDATA 'DocView/StandFixtures/admin-workspace-v1.json'))
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Data
$connection=[Data.SqlClient.SqlConnection]::new('Server=localhost;Database=Документы;Integrated Security=true;Connect Timeout=5;Application Name=DocView.TestData')
$transaction=$null
try{
    $connection.Open();$transaction=$connection.BeginTransaction()
    $command=$connection.CreateCommand();$command.Transaction=$transaction;$command.CommandTimeout=30
    $command.CommandText=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'fixtures/add-admin-workspace.sql'),[Text.Encoding]::UTF8)
    $null=$command.Parameters.AddWithValue('@machine',$env:COMPUTERNAME)
    $reader=$command.ExecuteReader();$result=$null
    if($reader.Read()){
        $result=[ordered]@{Fixture='DOCVIEW-TEST-v1';SchemaChanged=$false;Utc=[DateTime]::UtcNow.ToString('o')}
        for($i=0;$i -lt $reader.FieldCount;$i++){$result[$reader.GetName($i)]=$reader.GetValue($i)}
    }
    $reader.Dispose();if(-not $result){throw 'Verified workspace result required'}
    $transaction.Commit();$transaction.Dispose();$transaction=$null
    $fullPath=[IO.Path]::GetFullPath($ManifestPath)
    $null=[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($fullPath))
    [IO.File]::WriteAllText($fullPath,([pscustomobject]$result|ConvertTo-Json),[Text.UTF8Encoding]::new($true))
    [pscustomobject]$result
}finally{
    if($transaction){try{$transaction.Rollback()}finally{$transaction.Dispose()}}
    $connection.Dispose()
}
