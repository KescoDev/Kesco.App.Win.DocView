[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$ExistingCorpusDirectory,
    [Parameter(Mandatory=$true)][string]$ExistingCorpusManifest,
    [Parameter(Mandatory=$true)][string]$OutputDirectory
)
# Explicit user request: bind the EXISTING stress corpus to synthetic test documents.
# This is a local stand preparation script, never part of a real-domain profiling run.
$ErrorActionPreference='Stop'
$corpus=[IO.Path]::GetFullPath($ExistingCorpusDirectory).TrimEnd('\')+'\'
$archive=[IO.Path]::GetFullPath('C:\docView_migration\TestArchive\v1').TrimEnd('\')
$entries=Get-Content -LiteralPath $ExistingCorpusManifest -Raw -Encoding UTF8|ConvertFrom-Json
$names=@('scan-200.tif','scan-1000.tif','mega-8.tif','vector-1000.pdf','mega-8.pdf')
foreach($name in $names){
    $matches=@($entries|Where-Object Name -eq $name)
    if($matches.Count -ne 1){throw 'Existing stress manifest incomplete'}
    $entry=$matches[0];$file=[IO.Path]::GetFullPath((Join-Path $corpus $entry.Name))
    if(-not $file.StartsWith($corpus,[StringComparison]::OrdinalIgnoreCase)){throw 'Source path escapes corpus'}
    if((Get-Item -LiteralPath $file).Length -ne $entry.Bytes -or (Get-FileHash -LiteralPath $file).Hash -ne $entry.Sha256){throw ('Source integrity mismatch: '+$name)}
}
$registry=[Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('SOFTWARE\Kesco')
try{$exists=$registry -and $registry.GetValueNames() -contains 'DS_doc';$cs=if($exists){$registry.GetValue('DS_doc')}else{[Environment]::GetEnvironmentVariable('DS_doc')}}finally{if($registry){$registry.Dispose()}}
$builder=New-Object Data.SqlClient.SqlConnectionStringBuilder $cs
if($builder.DataSource -notin @('localhost','.',$env:COMPUTERNAME)){throw 'Stress registration allowed only against this local synthetic stand'}
$connection=New-Object Data.SqlClient.SqlConnection $cs
$transaction=$null;$created=New-Object 'Collections.Generic.List[string]';$rows=@();$newDocuments=0
function Command([string]$sql){$c=$connection.CreateCommand();$c.CommandText=$sql;$c.CommandTimeout=120;if($transaction){$c.Transaction=$transaction};return $c}
try{
    $connection.Open()
    $guard=Command @'
SELECT COUNT(*) FROM dbo.АрхивыИзображений
WHERE КодАрхиваИзображений=1 AND АрхивИзображений='DOCVIEW-TEST-v1'
AND (ЛокальныйПуть=@root OR ЛокальныйПуть=@root+'\');
'@
    $null=$guard.Parameters.AddWithValue('@root',$archive)
    if([int]$guard.ExecuteScalar() -ne 1){throw 'Existing synthetic archive binding differs; no changes'}
    $transaction=$connection.BeginTransaction()
    foreach($name in $names){
        $entry=@($entries|Where-Object Name -eq $name)[0]
        if($name -eq 'scan-200.tif'){
            $cmd=Command @'
SELECT d.КодДокумента,i.КодИзображенияДокумента,d.НазваниеДокумента,CONVERT(bit,0)
FROM dbo.Документы d JOIN dbo.ИзображенияДокументов i ON i.КодИзображенияДокумента=d.КодИзображенияДокументаОсновного
WHERE d.НомерДокумента='DV-TEST-119' AND d.Описание LIKE N'DOCVIEW-TEST-v1:%'
AND i.ТипИзображения='TIF' AND i.Страниц=200 AND i.Размер=@bytes;
'@
        }else{
            $cmd=Command @'
DECLARE @employee int,@store int,@doc int,@image int,@type int,@created bit; SET @created=0;
SELECT @employee=КодСотрудника FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID() AND Примечания=N'DOCVIEW-TEST-v1';
SELECT @store=КодХранилища FROM dbo.Хранилища WHERE Хранилище='DOCVIEW-TEST-v1';
SELECT @type=КодТипаДокумента FROM dbo.Документы WHERE НомерДокумента='DV-TEST-119' AND Описание LIKE N'DOCVIEW-TEST-v1:%';
IF @employee IS NULL OR @store IS NULL OR @type IS NULL BEGIN RAISERROR('Synthetic test prerequisites missing',16,1); RETURN; END;
IF EXISTS(SELECT 1 FROM dbo.Документы WHERE НомерДокумента=@number AND Описание<>@description)
BEGIN RAISERROR('Number collision outside owned stress corpus',16,1); RETURN; END;
SELECT @doc=КодДокумента,@image=КодИзображенияДокументаОсновного FROM dbo.Документы WHERE НомерДокумента=@number AND Описание=@description;
IF @doc IS NULL BEGIN
 SET @created=1;
 INSERT dbo.Документы(КодТипаДокумента,НазваниеДокумента,НомерДокумента,ДатаДокумента,Описание)
 VALUES(@type,@caption,@number,GETUTCDATE(),@description);
 SET @doc=CONVERT(int,SCOPE_IDENTITY());
 INSERT dbo.ИзображенияДокументов(КодДокумента,Сохранил,КодХранилища,ТипИзображения,Страниц,Размер,Изменил,Изменено)
 VALUES(@doc,@employee,@store,@format,@pages,@bytes,@employee,GETUTCDATE());
 SET @image=CONVERT(int,SCOPE_IDENTITY());
 INSERT dbo.АрхивыИзображений_ИзображенияДокументов(КодАрхиваИзображений,КодИзображенияДокумента) VALUES(1,@image);
 UPDATE dbo.Документы SET КодИзображенияДокументаОсновного=@image WHERE КодДокумента=@doc;
 INSERT dbo.ДокументыВРаботе(КодДокумента,КодСотрудника,КодПапкиДокументов) VALUES(@doc,@employee,NULL);
END;
IF NOT EXISTS(SELECT 1 FROM dbo.ИзображенияДокументов i JOIN dbo.АрхивыИзображений_ИзображенияДокументов c ON c.КодИзображенияДокумента=i.КодИзображенияДокумента
 WHERE i.КодИзображенияДокумента=@image AND i.КодДокумента=@doc AND i.ТипИзображения=@format AND i.Страниц=@pages AND i.Размер=@bytes AND c.КодАрхиваИзображений=1)
BEGIN RAISERROR('Existing stress image metadata differs',16,1); RETURN; END;
SELECT @doc,@image,@caption,@created;
'@
            $null=$cmd.Parameters.AddWithValue('@number',('DV-STRESS-'+$entry.Name))
            $null=$cmd.Parameters.AddWithValue('@description',('DOCVIEW-TEST-v1:GUI-PROFILING-01 existing corpus '+$entry.Sha256))
            $null=$cmd.Parameters.AddWithValue('@caption',('DocView stress '+$entry.Name))
            $null=$cmd.Parameters.AddWithValue('@format',[string]$entry.Format)
            $null=$cmd.Parameters.AddWithValue('@pages',[int]$entry.Pages)
        }
        $null=$cmd.Parameters.AddWithValue('@bytes',[int]$entry.Bytes)
        $reader=$cmd.ExecuteReader()
        try{if(-not $reader.Read()){throw 'Expected existing/create receipt absent'};$doc=$reader.GetInt32(0);$image=$reader.GetInt32(1);$caption=$reader.GetString(2);if($reader.GetBoolean(3)){$newDocuments++};if($reader.Read()){throw 'Ambiguous document receipt'}}finally{$reader.Dispose()}
        $relative=('{0:D4}\{1:D8}.{2}' -f [int][Math]::Floor($image/10000),$image,([string]$entry.Format).ToLowerInvariant())
        $target=[IO.Path]::GetFullPath((Join-Path $archive $relative))
        if(-not $target.StartsWith($archive+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Target path escapes archive'}
        $null=[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
        if(-not [IO.File]::Exists($target)){$created.Add($target);[IO.File]::Copy((Join-Path $corpus $entry.Name),$target,$false)}
        if((Get-FileHash -LiteralPath $target).Hash -ne $entry.Sha256){throw 'Archive hash mismatch; refuse overwrite'}
        $rows+=[pscustomobject]@{Id=$doc;ImageId=$image;Pages=$entry.Pages;Format=$entry.Format;CaptionContains=$caption;Sha256=$entry.Sha256;Bytes=$entry.Bytes;Fixture=$entry.Name;ArchivePath=$target}
    }
    $transaction.Commit();$transaction.Dispose();$transaction=$null;$created.Clear()
    $null=[IO.Directory]::CreateDirectory([IO.Path]::GetFullPath($OutputDirectory))
    $rows|ConvertTo-Json -Depth 5|Set-Content (Join-Path $OutputDirectory 'stress-bindings-private.json') -Encoding UTF8
    [pscustomobject]@{Documents=@($rows|Select-Object Id,Pages,Format,CaptionContains)}|ConvertTo-Json -Depth 5|Set-Content (Join-Path $OutputDirectory 'stress-route-private.json') -Encoding UTF8
    [pscustomobject]@{BoundExistingFiles=$rows.Count;NewDocuments=$newDocuments;Existing200Reused=$true;SchemaChanged=$false;Output=$OutputDirectory}
}catch{
    if($transaction){try{$transaction.Rollback()}catch{}}
    foreach($path in $created){if([IO.Path]::GetFullPath($path).StartsWith($archive+'\',[StringComparison]::OrdinalIgnoreCase)){Remove-Item -LiteralPath $path -ErrorAction SilentlyContinue}}
    throw
}finally{if($transaction){$transaction.Dispose()};$connection.Dispose();$cs=$null}
