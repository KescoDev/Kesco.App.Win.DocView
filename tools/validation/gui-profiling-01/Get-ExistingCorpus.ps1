[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$OutputDirectory)
$ErrorActionPreference='Stop'
$output=[IO.Path]::GetFullPath($OutputDirectory)
if(-not $output.StartsWith([IO.Path]::GetTempPath(),[StringComparison]::OrdinalIgnoreCase)){throw 'Inventory must stay in private TEMP'}
New-Item -ItemType Directory -Path $output -Force|Out-Null
function Get-TiffPages([string]$Path){
    $stream=[IO.File]::Open($Path,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::ReadWrite)
    try{
        $reader=[IO.BinaryReader]::new($stream)
        $first=$reader.ReadByte();$second=$reader.ReadByte()
        if($first -ne 73 -or $second -ne 73){return $null} # Other byte orders remain explicitly unknown.
        if($reader.ReadUInt16() -ne 42){return $null}
        $offset=[long]$reader.ReadUInt32();$visited=[Collections.Generic.HashSet[long]]::new();$pages=0
        while($offset -ne 0){
            if($offset -lt 8 -or $offset+2 -gt $stream.Length -or -not $visited.Add($offset) -or $pages -ge 100000){return $null}
            $stream.Position=$offset;$count=$reader.ReadUInt16();$next=$offset+2+12L*$count
            if($next+4 -gt $stream.Length){return $null}
            $stream.Position=$next;$offset=[long]$reader.ReadUInt32();$pages++
        }
        return $pages
    }catch{return $null}finally{$stream.Dispose()}
}
$roots=@('C:\docView_migration\TestCorpus','C:\docView_migration\TestArchive\v1',"$env:TEMP",'C:\Users\Nick\AppData\Local\Temp')
$files=@();$search=@()
foreach($root in $roots){
    if(-not (Test-Path -LiteralPath $root)){$search+=[pscustomobject]@{Root=$root;Status='ABSENT'};continue}
    $found=@(Get-ChildItem -LiteralPath $root -Recurse -File -Filter '*.tif*' -ErrorAction SilentlyContinue)
    $search+=[pscustomobject]@{Root=$root;Status='SEARCHED';TiffFiles=$found.Count}
    foreach($file in $found){$files+=[pscustomobject]@{Path=$file.FullName;Bytes=$file.Length;Format='TIFF';ActualIfdPages=(Get-TiffPages $file.FullName);Sha256=(Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash}}
}
# Resolve the Documents database exactly as production: registry first, environment only when absent.
$key=[Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('SOFTWARE\Kesco')
try{
    $present=$key -and $key.GetValueNames() -contains 'DS_doc'
    $connectionString=if($present){$key.GetValue('DS_doc',$null,[Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)}else{[Environment]::GetEnvironmentVariable('DS_doc')}
}finally{if($key){$key.Dispose()}}
if($connectionString -isnot [string] -or [string]::IsNullOrWhiteSpace($connectionString)){throw 'DS_doc missing/invalid; no fallback database'}
$connection=[System.Data.SqlClient.SqlConnection]::new($connectionString)
try{
    $connection.Open();$command=$connection.CreateCommand();$command.CommandTimeout=20
    $command.CommandText=@'
SELECT d.КодДокумента,d.НомерДокумента,i.КодИзображенияДокумента,i.ТипИзображения,i.Страниц,i.Размер
FROM dbo.Документы d JOIN dbo.ИзображенияДокументов i ON i.КодДокумента=d.КодДокумента
WHERE d.Описание LIKE N'DOCVIEW-TEST-v1:%' ORDER BY d.КодДокумента,i.КодИзображенияДокумента
'@
    $reader=$command.ExecuteReader();$documents=@()
    try{while($reader.Read()){$documents+=[pscustomobject]@{DocumentId=$reader.GetInt32(0);FixtureNumber=$reader.GetString(1);ImageId=$reader.GetInt32(2);Format=[string]$reader.GetValue(3);MetadataPages=[int]$reader.GetValue(4);MetadataBytes=[long]$reader.GetValue(5)}}}finally{$reader.Dispose()}
}finally{$connection.Dispose();$connectionString=$null}
[pscustomobject]@{ExistingOnly=$true;Generated=$false;SqlReadOnly=$true;Search=$search;Files=$files;Documents=$documents;Actual1000PageFiles=@($files|Where-Object ActualIfdPages -eq 1000)}|ConvertTo-Json -Depth 8|Set-Content -LiteralPath (Join-Path $output 'corpus-private.json') -Encoding UTF8
[pscustomobject]@{Inventory=(Join-Path $output 'corpus-private.json');TiffFiles=$files.Count;Actual1000PageFiles=@($files|Where-Object ActualIfdPages -eq 1000).Count;Documents=$documents.Count}
