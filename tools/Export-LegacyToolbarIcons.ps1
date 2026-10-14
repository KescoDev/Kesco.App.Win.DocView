# Extracts a fixed palette/mask atlas without deserializing ImageListStreamer or any RESX object.
[CmdletBinding()]
param([string]$LegacyRoot='C:\docView_migration\docView_old')
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$source=Join-Path $LegacyRoot 'Kesco.App.Win.DocView\Forms\MainFormDialog.resx'
$destination=Join-Path $PSScriptRoot '..\src\DocView.Presentation.Wpf\Assets\Icons'
if((Get-Item -LiteralPath $source).Length -gt 4MB){throw 'RESX exceeds bounds'}
[xml]$xml=Get-Content -LiteralPath $source -Raw
$data=[Convert]::FromBase64String(($xml.root.data | Where-Object {$_.name -eq 'toolbarImageList.ImageStream'}).value)
$positions=@(for($i=5;$i -lt $data.Length-4;$i++){if($data[$i] -eq 77 -and $data[$i+1] -eq 83 -and $data[$i+2] -eq 70 -and $data[$i+3] -eq 116){$i}})
if($positions.Count -ne 1){throw 'Unexpected literal atlas record'}
$start=$positions[0];$length=[BitConverter]::ToInt32($data,$start-5)
if($data[$start-1] -ne 2 -or $length -lt 4 -or $start+$length -ne $data.Length-1 -or $data[-1] -ne 11){throw 'Unexpected byte array bounds'}
$decoded=[Collections.Generic.List[byte]]::new()
for($i=$start+4;$i -lt $start+$length;$i+=2){
 if($i+1 -ge $start+$length -or $decoded.Count+$data[$i] -gt 65536){throw 'Invalid bounded RLE'}
 for($j=0;$j -lt $data[$i];$j++){$decoded.Add($data[$i+1])}
}
$atlas=$decoded.ToArray()
function I32([int]$offset){[BitConverter]::ToInt32($atlas,$offset)}
if($atlas.Length -ne 16144 -or [BitConverter]::ToUInt16($atlas,0) -ne 0x4c49 -or [BitConverter]::ToUInt16($atlas,4) -ne 48){throw 'Unexpected atlas header'}
$color=28;$mask=14418
foreach($offset in @($color,$mask)){
 if($atlas[$offset] -ne 66 -or $atlas[$offset+1] -ne 77 -or (I32 ($offset+14)) -ne 40 -or (I32 ($offset+18)) -ne 64 -or (I32 ($offset+22)) -ne 208 -or (I32 ($offset+30)) -ne 0){throw 'Unsupported BMP atlas'}
}
if([BitConverter]::ToUInt16($atlas,$color+28) -ne 8 -or [BitConverter]::ToUInt16($atlas,$mask+28) -ne 1){throw 'Unexpected palette/mask bit depth'}
$pixels=$color+(I32 ($color+10));$maskPixels=$mask+(I32 ($mask+10))
$records=@()
# 01 is a decode regression against the already packaged source resource.
foreach($index in @(1,0,23,27,28,29,30,32,40,41)){
 $bitmap=[Drawing.Bitmap]::new(16,16,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
 try{
  for($y=0;$y -lt 16;$y++){for($x=0;$x -lt 16;$x++){
   $ax=($index%4)*16+$x;$ay=[int][math]::Floor($index/4)*16+$y;$row=207-$ay
   $palette=$color+54+4*$atlas[$pixels+$row*64+$ax]
   $transparent=($atlas[$maskPixels+$row*8+[int][math]::Floor($ax/8)] -band (128 -shr ($ax%8))) -ne 0
   $alpha=if($transparent){0}else{255}
   $bitmap.SetPixel($x,$y,[Drawing.Color]::FromArgb($alpha,$atlas[$palette+2],$atlas[$palette+1],$atlas[$palette]))
  }}
  $file='toolbar-{0:00}.png' -f $index
  if($index -eq 1){
   $existing=[Drawing.Bitmap]::new((Join-Path $destination $file))
   try{for($y=0;$y -lt 16;$y++){for($x=0;$x -lt 16;$x++){if($bitmap.GetPixel($x,$y).ToArgb() -ne $existing.GetPixel($x,$y).ToArgb()){throw 'Existing resource pixel mismatch'}}}}finally{$existing.Dispose()}
   continue
  }
  $path=Join-Path $destination $file;$bitmap.Save($path,[Drawing.Imaging.ImageFormat]::Png)
  $records+= [pscustomobject]@{File=$file;Source='Kesco.App.Win.DocView/Forms/MainFormDialog.resx';Resource='toolbarImageList.ImageStream';Index=$index;Sha256=(Get-FileHash -LiteralPath $path).Hash}
 }finally{$bitmap.Dispose()}
}
$columnsSource=Join-Path $LegacyRoot 'Kesco.App.Win.DocView\Settings\SettingsColumnsDialog.resx'
[xml]$sub=Get-Content -LiteralPath (Join-Path $LegacyRoot 'Kesco.App.Win.DocView\Forms\SubFormDialog.resx') -Raw
$subData=[Convert]::FromBase64String(($sub.root.data | Where-Object {$_.name -eq 'toolStripImageList.ImageStream'}).value)
$positions=@(for($i=5;$i -lt $subData.Length-4;$i++){if($subData[$i] -eq 77 -and $subData[$i+1] -eq 83 -and $subData[$i+2] -eq 70 -and $subData[$i+3] -eq 116){$i}})
if($positions.Count -ne 1){throw 'Unexpected SubForm literal record'}
$start=$positions[0];$length=[BitConverter]::ToInt32($subData,$start-5)
if($subData[$start-1] -ne 2 -or $start+$length -ne $subData.Length-1 -or $subData[-1] -ne 11){throw 'Unexpected SubForm array bounds'}
$decoded=[Collections.Generic.List[byte]]::new()
for($i=$start+4;$i -lt $start+$length;$i+=2){
 if($i+1 -ge $start+$length -or $decoded.Count+$subData[$i] -gt 65536){throw 'Invalid SubForm RLE'}
 for($j=0;$j -lt $subData[$i];$j++){$decoded.Add($subData[$i+1])}
}
$subAtlas=$decoded.ToArray()
if($subAtlas.Length -ne 9232 -or [BitConverter]::ToUInt16($subAtlas,0) -ne 0x4c49 -or [BitConverter]::ToUInt16($subAtlas,4) -ne 26){throw 'Unexpected SubForm atlas header'}
$color=28;$mask=8274
foreach($offset in @($color,$mask)){
 if($subAtlas[$offset] -ne 66 -or $subAtlas[$offset+1] -ne 77 -or [BitConverter]::ToInt32($subAtlas,$offset+18) -ne 64 -or [BitConverter]::ToInt32($subAtlas,$offset+22) -ne 112 -or [BitConverter]::ToInt32($subAtlas,$offset+30) -ne 0){throw 'Unsupported SubForm BMP'}
}
if([BitConverter]::ToUInt16($subAtlas,$color+28) -ne 8 -or [BitConverter]::ToUInt16($subAtlas,$mask+28) -ne 1){throw 'Unexpected SubForm bit depth'}
$pixels=$color+[BitConverter]::ToInt32($subAtlas,$color+10);$maskPixels=$mask+[BitConverter]::ToInt32($subAtlas,$mask+10)
$bitmap=[Drawing.Bitmap]::new(16,16,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
try{
 for($y=0;$y -lt 16;$y++){for($x=0;$x -lt 16;$x++){
  $row=111-(16+$y);$palette=$color+54+4*$subAtlas[$pixels+$row*64+$x]
  $transparent=($subAtlas[$maskPixels+$row*8+[int][math]::Floor($x/8)] -band (128 -shr ($x%8))) -ne 0
  $alpha=if($transparent){0}else{255}
  $bitmap.SetPixel($x,$y,[Drawing.Color]::FromArgb($alpha,$subAtlas[$palette+2],$subAtlas[$palette+1],$subAtlas[$palette]))
 }}
 $file='viewer-return.png';$path=Join-Path $destination $file;$bitmap.Save($path,[Drawing.Imaging.ImageFormat]::Png)
 $records+=[pscustomobject]@{File=$file;Source='Kesco.App.Win.DocView/Forms/SubFormDialog.resx';Resource='toolStripImageList.ImageStream';Index=4;Sha256=(Get-FileHash -LiteralPath $path).Hash}
}finally{$bitmap.Dispose()}
[xml]$columns=Get-Content -LiteralPath $columnsSource -Raw
foreach($direction in @('Up','Down')){
 $name='button'+$direction+'.Image'
 $png=[Convert]::FromBase64String(($columns.root.data | Where-Object {$_.name -eq $name}).value)
 if($png.Length -gt 65536 -or [BitConverter]::ToString($png,0,8) -ne '89-50-4E-47-0D-0A-1A-0A'){throw 'Expected literal PNG'}
 $file='columns-'+$direction.ToLowerInvariant()+'.png';$path=Join-Path $destination $file
 [IO.File]::WriteAllBytes($path,$png)
 $records+=[pscustomobject]@{File=$file;Source='Kesco.App.Win.DocView/Settings/SettingsColumnsDialog.resx';Resource=$name;Sha256=(Get-FileHash -LiteralPath $path).Hash}
}
foreach($style in @('Bold','Italic','Underline')){
 $relative='Kesco.Lib.Win.HtmlEditorControl/Resources/Toolbar'+$style+'.bmp'
 $inputPath=Join-Path $LegacyRoot $relative
 if((Get-Item -LiteralPath $inputPath).Length -gt 65536){throw 'HTML icon exceeds bounds'}
 $image=[Drawing.Image]::FromFile($inputPath)
 try{
  if($image.Width -ne 16 -or $image.Height -ne 16){throw 'Unexpected HTML icon size'}
  $file='html-'+$style.ToLowerInvariant()+'.png';$path=Join-Path $destination $file
  $image.Save($path,[Drawing.Imaging.ImageFormat]::Png)
  $records+=[pscustomobject]@{File=$file;Source=$relative;Resource='Toolbar'+$style;Sha256=(Get-FileHash -LiteralPath $path).Hash}
 }finally{$image.Dispose()}
}
foreach($kind in @('Email','Download')){
 $relative='Kesco.Lib.Win.Document/Controls/Create'+$kind+'Control.resx'
 [xml]$xml=Get-Content -LiteralPath (Join-Path $LegacyRoot $relative) -Raw
 $name=if($kind -eq 'Email'){'buttonSendImage'}else{'buttonDownloadImage'}
 $bytes=[Convert]::FromBase64String(($xml.root.data | Where-Object {$_.name -eq $name}).value)
 if($bytes.Length -gt 65536){throw 'Literal action image exceeds bounds'}
 $signature=[BitConverter]::ToString($bytes,0,8)
 if($signature -ne '89-50-4E-47-0D-0A-1A-0A' -and -not $signature.StartsWith('00-00-01-00-')){throw 'Expected literal PNG/ICO'}
 $stream=[IO.MemoryStream]::new($bytes,$false)
 $image=$null;$scaled=$null
 try{
  $image=[Drawing.Image]::FromStream($stream)
  if($image.Width -gt 256 -or $image.Height -gt 256){throw 'Action image dimensions exceed bounds'}
  $scaled=[Drawing.Bitmap]::new($image,[Drawing.Size]::new(16,16))
  $file='action-'+$kind.ToLowerInvariant()+'.png';$path=Join-Path $destination $file
  $scaled.Save($path,[Drawing.Imaging.ImageFormat]::Png)
  $records+=[pscustomobject]@{File=$file;Source=$relative;Resource=$name;Method='Same legacy new Bitmap(image,16x16)';Sha256=(Get-FileHash -LiteralPath $path).Hash}
 }finally{if($scaled){$scaled.Dispose()};if($image){$image.Dispose()};$stream.Dispose()}
}
[pscustomobject]@{Method='Bounded literal byte-array RLE, fixed 8-bit palette atlas and 1-bit transparency mask, or literal PNG/ICO/BMP; no object deserialization';Width=16;Height=16;SourceSha256=(Get-FileHash -LiteralPath $source).Hash;Icons=$records}|ConvertTo-Json -Depth 5|Set-Content -Encoding UTF8 (Join-Path $destination 'toolbar-parity-manifest.json')
