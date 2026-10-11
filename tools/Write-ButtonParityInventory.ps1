[CmdletBinding()]
param([Parameter(Mandatory)][string]$Destination)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$files=@(git -C $root ls-files 'src/DocView.Presentation.Wpf/*.cs' 'src/DocView.Presentation.Wpf/**/*.cs' |
 Where-Object {[IO.Path]::GetFileName($_) -ne 'DocumentEditingHostService.cs'})
if($LASTEXITCODE -ne 0){throw 'Cannot enumerate tracked presentation sources'}
$rows=foreach($file in $files){
 $number=0
 foreach($line in [IO.File]::ReadLines((Join-Path $root $file))){
  $number++
  if($line -match 'new\s+(Button|ToggleButton)\b|\bButton\b.*\bnew\('){
   [pscustomobject]@{File=$file;Line=$number;Construction=$line.Trim()}
  }
 }
}
$rows | Export-Csv -LiteralPath $Destination -NoTypeInformation -Encoding UTF8
[pscustomobject]@{SourceFiles=$files.Count;DirectConstructionSites=@($rows).Count;FilesWithConstruction=@($rows.File|Select-Object -Unique).Count;Meaning='Source construction sites; factories can create multiple runtime buttons. Protected host excluded.'}
