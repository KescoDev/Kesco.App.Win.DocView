#requires -Version 5.1
[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$LogPath,
      [Parameter(Mandatory=$true)][string]$OutputCsv)
$ErrorActionPreference='Stop'
$source=Get-Item -LiteralPath $LogPath
if($source.Length -gt 268435456){throw 'LOG_TOO_LARGE: split the log into files below 256 MiB'}
# Export only selected technical fields, never MessageTemplate, exception text, paths or arbitrary properties.
$keys=@('OperationId','CommandId','DocumentId','ImageId','PageIndex','CopyId','WorkerId',
 'DiagnosticFingerprint','Backend','HResult','Stage','Reason','Feature','Expected','Actual',
 'ItemId','Count','MarkOrdinal','MarkKind','CodePage','Orientation','BitsPerSample','Compression','ExpectedFormat','ActualFormat',
 'Bytes','Pages','ExceptionType','InnerExceptionType')
$malformed=0; $lines=0; $selected=0
$rows=foreach($line in [IO.File]::ReadLines($source.FullName)){
 $lines++
 if($line.Length -gt 65536){$malformed++;continue}
 try{$event=$line | ConvertFrom-Json}catch{$malformed++;continue}
 $properties=$event.Properties
 if($null -eq $properties){continue}
 $category=[string]$properties.SourceContext
 if($category -notmatch '^DocView\.(Infrastructure\.ProcessPageRenderer|Application\.DocumentStampOverlayService)$'){continue}
 if($null -eq $properties.Reason -and $null -eq $properties.Backend -and $null -eq $properties.HResult){continue}
 $row=[ordered]@{Timestamp=$event.Timestamp;Category=$category}
 foreach($key in $keys){
  $value=$properties.$key
  if($value -is [string] -and $value -notmatch '^[A-Za-z0-9_.:{}-]{0,160}$'){$value='[REDACTED]'}
  if($value -is [System.Collections.IEnumerable] -and $value -isnot [string]){$value='[OMITTED]'}
  $row[$key]=$value
 }
 $selected++; [pscustomobject]$row
}
$target=[IO.Path]::GetFullPath($OutputCsv)
if($target -eq $source.FullName){throw 'OUTPUT_MUST_DIFFER_FROM_INPUT'}
$parent=Split-Path -Parent $target
if(-not(Test-Path -LiteralPath $parent)){[IO.Directory]::CreateDirectory($parent)|Out-Null}
if($selected -gt 0){$rows | Export-Csv -LiteralPath $target -Encoding UTF8 -NoTypeInformation}
[pscustomobject]@{Lines=$lines;Malformed=$malformed;Selected=$selected;LogSha256=(Get-FileHash -LiteralPath $source.FullName -Algorithm SHA256).Hash}
